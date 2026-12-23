using System.Linq;
using Content.Server._Asbestos.Economy;
using Content.Server._Asbestos.Sector;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Server.VendingMachines;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Sector;
using Content.Shared.Access.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.VendingMachines;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// hallway machines on the station charge marks into the station's pool, supply and department machines stay free,
/// and cargo pays the pool into its budget 1:1
/// </summary>
[TestFixture]
public sealed class CommercialVendingTest
{
    [Test]
    public async Task StationSalesGoToCargo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = false, Connected = true, InLobby = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var ticker = entMan.System<GameTicker>();
        var merc = entMan.System<MercAccountSystem>();
        var vending = entMan.System<SectorVendingSystem>();

        await server.WaitPost(() =>
        {
            cfg.SetCVar(AsbestosCVars.MercStartingBalance, 100000);
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await pair.RunTicksSync(30);
        var player = pair.Player!.AttachedEntity!.Value;
        for (var i = 0; i < 100 && !merc.TryGetProfileId(player, out _); i++)
            await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            // the round's station, not centcomm
            var stations = entMan.System<StationSystem>();
            var station = stations.GetOwningStation(player) ?? stations.GetStations().First(s => entMan.HasComponent<StationBankAccountComponent>(s));
            StationBankAccountComponent? bank;
            var at = entMan.GetComponent<TransformComponent>(player).Coordinates;

            var cola = entMan.SpawnEntity("VendingMachineCola", at);
            Assert.That(stations.GetOwningStation(cola), Is.Not.Null, "the machine is on the station");
            station = stations.GetOwningStation(cola)!.Value;
            Assert.That(entMan.TryGetComponent(station, out bank), $"{entMan.ToPrettyString(station)} has a cargo budget");
            Assert.That(vending.ChargesMoney(cola), "a soda machine sells for marks");
            Assert.That(vending.ChargesMoney(entMan.SpawnEntity("VendingMachineYouTool", at)), Is.False, "tools are supplies");
            Assert.That(vending.ChargesMoney(entMan.SpawnEntity("VendingMachineEngivend", at)), Is.False, "department machines stay free");

            // buy whatever the machine has
            var item = entMan.System<VendingMachineSystem>().GetAvailableInventory(cola).First().ID;
            var price = vending.GetPrice(cola, item);
            Assert.That(merc.TryGetBalance(player, out var before));
            var ev = new VendingPurchaseAttemptEvent(player, InventoryType.Regular, item);
            entMan.EventBus.RaiseLocalEvent(cola, ref ev);
            Assert.That(ev.Cancelled, Is.False);
            Assert.That(merc.TryGetBalance(player, out var after));
            Assert.That(after, Is.EqualTo(before - price), "the buyer pays in marks");
            Assert.That(entMan.GetComponent<StationMarksPoolComponent>(station).Marks, Is.EqualTo(price), "the station keeps the takings");

            // cargo pays it out
            var console = entMan.SpawnEntity("ComputerCargoOrders", at);
            entMan.RemoveComponent<AccessReaderComponent>(console);
            var budget = bank!.Accounts[bank.PrimaryAccount];
            entMan.EventBus.RaiseLocalEvent(console, new CargoConsoleMarksPayoutMessage { Actor = player });
            Assert.That(bank.Accounts[bank.PrimaryAccount], Is.EqualTo(budget + price), "1:1 into the cargo budget");
            Assert.That(entMan.GetComponent<StationMarksPoolComponent>(station).Marks, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }
}
