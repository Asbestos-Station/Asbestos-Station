using System.Collections.Generic;
using System.Linq;
using Content.Server._Asbestos.Economy;
using Content.Server._Asbestos.Sector;
using Content.Server._NF.BountyContracts;
using Content.Server._NF.Cargo.Components;
using Content.Server._NF.Market.Components;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Smuggling.Components;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Economy;
using Content.Shared._NF.Cargo.Components;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Stacks;
using Content.Shared.VendingMachines;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// uses the sector's money-handling machines in a real round: they must deal in merc credits and never in spesos
/// </summary>
[TestFixture]
public sealed class SectorConsolesTest
{
    [Test]
    public async Task ConsolesUseMercCredits()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            Connected = true,
            InLobby = true,
        });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var ticker = entMan.System<GameTicker>();
        var sector = entMan.System<SectorSystem>();
        var merc = entMan.System<MercAccountSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        await server.WaitPost(() =>
        {
            cfg.SetCVar(AsbestosCVars.SectorEnabled, true);
            cfg.SetCVar(AsbestosCVars.SectorDebris, false);
            cfg.SetCVar(AsbestosCVars.MercStartingBalance, 1000000);
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await pair.RunTicksSync(30);

        var player = pair.Player!.AttachedEntity!.Value;
        for (var i = 0; i < 100 && !merc.TryGetProfileId(player, out _); i++)
        {
            await pair.RunTicksSync(5);
        }

        int Balance()
        {
            Assert.That(merc.TryGetBalance(player, out var balance));
            return balance;
        }

        int Money(ProtoId<StackPrototype> type)
        {
            var total = 0;
            var query = entMan.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out _, out var stack, out var xform))
            {
                if (xform.MapID == sector.SectorMap && stack.StackTypeId == type)
                    total += stack.Count;
            }

            return total;
        }

        // selling at a cargo pallet pays merc cash and stocks the market
        await server.WaitAssertion(() =>
        {
            var pallets = new List<EntityUid>();
            Entity<NFCargoPalletConsoleComponent> console = default;
            var consoles = entMan.AllEntityQueryEnumerator<NFCargoPalletConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out var comp, out var xform))
            {
                if (xform.MapID != sector.SectorMap || comp.CashType != MercCurrency.Stack
                    || !entMan.HasComponent<CargoMarketDataComponent>(entMan.System<Content.Server.Station.Systems.StationSystem>().GetOwningStation(uid)))
                    continue;

                var spots = entMan.AllEntityQueryEnumerator<CargoPalletComponent, TransformComponent>();
                while (spots.MoveNext(out var pallet, out var cargo, out var palletXform))
                {
                    if (palletXform.ParentUid == xform.GridUid && palletXform.Anchored && (cargo.PalletType & BuySellType.Sell) != 0
                        && (palletXform.LocalPosition - xform.LocalPosition).Length() < comp.PalletDistance)
                        pallets.Add(pallet);
                }

                if (pallets.Count > 0)
                {
                    console = (uid, comp);
                    break;
                }
            }
            Assert.That(pallets, Is.Not.Empty, "the sector has a sale console with pallets");

            // payment goes to the seller's hands
            xforms.SetCoordinates(player, entMan.GetComponent<TransformComponent>(console).Coordinates);
            var goods = entMan.SpawnAttachedTo("SheetPlasteel", xforms.GetMoverCoordinates(pallets[0]));
            var (mercBefore, spesosBefore) = (Money(MercCurrency.Stack), Money(MercCurrency.SpesoStack));
            entMan.EventBus.RaiseLocalEvent(console, new CargoPalletSellMessage { Actor = player, UiKey = CargoPalletConsoleUiKey.Sale });

            Assert.That(entMan.IsQueuedForDeletion(goods) || entMan.Deleted(goods), "the goods were sold");
            Assert.That(Money(MercCurrency.Stack), Is.GreaterThan(mercBefore));
            Assert.That(Money(MercCurrency.SpesoStack), Is.EqualTo(spesosBefore), "the sector never pays spesos");
        });

        // ordering cargo is paid from the account
        await server.WaitAssertion(() =>
        {
            var tried = 0;
            var consoles = entMan.AllEntityQueryEnumerator<NFCargoOrderConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out var comp, out var xform))
            {
                if (xform.MapID != sector.SectorMap)
                    continue;

                var groups = comp.AllowedGroups;
                var product = proto.EnumeratePrototypes<CargoProductPrototype>()
                    .Where(p => groups.Any(g => g == p.Group) && p.Cost > 0).MinBy(p => p.Cost);
                if (product == null)
                    continue;

                tried++;
                var before = Balance();
                entMan.EventBus.RaiseLocalEvent(uid, new CargoConsoleAddOrderMessage("test", "test", product.ID, 1)
                    { Actor = player, UiKey = Content.Shared._NF.Cargo.NFCargoConsoleUiKey.Orders });
                if (Balance() < before)
                    return;
            }

            Assert.Fail($"none of {tried} order consoles took an order");
        });

        // commercial machines charge wherever they are, supply machines stay free
        await server.WaitAssertion(() =>
        {
            var checkedPaid = false;
            var checkedFree = false;
            var vending = entMan.System<Content.Server._Asbestos.Sector.SectorVendingSystem>();
            var machines = entMan.AllEntityQueryEnumerator<VendingMachineComponent, TransformComponent>();
            while (machines.MoveNext(out var uid, out var vend, out var xform))
            {
                var here = vending.ChargesMoney(uid);
                if (here ? checkedPaid : checkedFree)
                    continue;

                var entry = vend.Inventory.Values.FirstOrDefault(e => e.Amount > 0);
                if (entry == null || vend.Broken || vend.Ejecting)
                    continue;

                var before = Balance();
                var stock = entry.Amount;
                entMan.System<SharedVendingMachineSystem>().AuthorizedVend(uid, player, entry.Type, entry.ID, vend);
                if (entry.Amount == stock)
                {
                    Assert.That(Balance(), Is.EqualTo(before), $"{entMan.ToPrettyString(uid)} charged without vending");
                    continue; // unpowered
                }

                Assert.That(Balance(), here ? Is.LessThan(before) : Is.EqualTo(before), $"{entMan.ToPrettyString(uid)}");
                if (here)
                    checkedPaid = true;
                else
                    checkedFree = true;
            }

            // the test map's hallway machines may be unpowered, CommercialVendingTest covers paying
            Assert.That(checkedPaid || checkedFree, "found a working vending machine");
        });

        // the market, bounty board and smuggling exist and are running
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityQuery<CargoMarketDataComponent>(true).Any(m => m.MarketDataList.Count > 0), "sold goods show up on the market");
            Assert.That(entMan.EntityQuery<MarketConsoleComponent>(true).Any(), "there is a market console");

            var service = entMan.System<SectorServiceSystem>().GetServiceEntity();
            Assert.That(entMan.TryGetComponent<BountyContractDataComponent>(service, out var bounties));
            Assert.That(bounties.Contracts, Is.Not.Empty, "the bounty board has its collections");
            // dead drops hide at the points of interest, which are off by default, SectorTest checks them
        });

        await pair.CleanReturnAsync();
    }
}
