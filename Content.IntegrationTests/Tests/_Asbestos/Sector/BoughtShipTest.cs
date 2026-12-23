using System.Linq;
using Content.Server._Asbestos.Economy;
using Content.Server._Asbestos.Sector;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

[TestFixture]
/// <summary>
/// buys a ship at the outpost like a player: its stock lockers open for anyone (as on Frontier), and after a trip to another map it can be stored
/// </summary>
public sealed class BoughtShipTest
{
    [Test]
    public async Task LockersOpenAndShipStores()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = false, Connected = true, InLobby = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var ticker = entMan.System<GameTicker>();
        var sector = entMan.System<SectorSystem>();
        var shipyard = entMan.System<ShipyardSystem>();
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
            await pair.RunTicksSync(5);

        Entity<ShipyardConsoleComponent> console = default;
        EntityUid card = default;
        await server.WaitPost(() =>
        {
            var q = entMan.AllEntityQueryEnumerator<ShipyardConsoleComponent, TransformComponent>();
            while (q.MoveNext(out var uid, out var comp, out var xform))
                if (xform.MapID == sector.SectorMap && shipyard.GetAvailableShuttles(uid, ShipyardConsoleUiKey.Shipyard).available.Contains("Baroness"))
                    console = (uid, comp);
            xforms.SetCoordinates(player, entMan.GetComponent<TransformComponent>(console).Coordinates);
            card = entMan.SpawnAttachedTo("PassengerIDCard", entMan.GetComponent<TransformComponent>(console).Coordinates);
            entMan.System<ItemSlotsSystem>().TryInsert(console, console.Comp.TargetIdSlot, card, null);
            entMan.System<SharedUserInterfaceSystem>().OpenUi(console.Owner, ShipyardConsoleUiKey.Shipyard, player);
        });
        await server.WaitPost(() => entMan.EventBus.RaiseLocalEvent(console,
            new ShipyardConsolePurchaseMessage("Baroness", null) { Actor = player, UiKey = ShipyardConsoleUiKey.Shipyard }));
        await pair.RunTicksSync(60);

        // Frontier took the Bar access off the wooden locker, on a ship anyone opens it
        await server.WaitAssertion(() =>
        {
            var ship = entMan.GetComponent<ShuttleDeedComponent>(card).ShuttleUid!.Value;
            var lockers = entMan.AllEntities<Content.Shared.Access.Components.AccessReaderComponent>()
                .Where(e => entMan.GetComponent<TransformComponent>(e).GridUid == ship
                            && entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "LockerWoodenGeneric")
                .ToList();
            Assert.That(lockers, Is.Not.Empty, "the Baroness has a wooden locker");
            var stranger = entMan.SpawnAttachedTo("MobHuman", entMan.GetComponent<TransformComponent>(lockers[0]).Coordinates);
            Assert.That(entMan.System<Content.Shared.Access.Systems.AccessReaderSystem>().IsAllowed(stranger, lockers[0]),
                "the wooden locker opens for anyone");
            entMan.DeleteEntity(stranger);
        });

        // fly off to another map and come back, then store right away while the drive is still cooling down
        var shuttles = entMan.System<ShuttleSystem>();
        var docking = entMan.System<DockingSystem>();
        EntityUid ship = default;
        await server.WaitPost(() =>
        {
            ship = entMan.GetComponent<ShuttleDeedComponent>(card).ShuttleUid!.Value;
            var away = entMan.System<SharedMapSystem>().CreateMap(out _);
            shuttles.FTLToCoordinates(ship, entMan.GetComponent<ShuttleComponent>(ship), new EntityCoordinates(away, 500, 500), Angle.Zero, 1f, 1f);
        });
        await WaitLanded();
        await server.WaitPost(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(ship).MapID, Is.Not.EqualTo(sector.SectorMap), "the ship left the sector");
            entMan.RemoveComponent<FTLComponent>(ship); // skip the wait between jumps
            shuttles.FTLToDock(ship, entMan.GetComponent<ShuttleComponent>(ship), entMan.GetComponent<TransformComponent>(console).GridUid!.Value, 1f, 1f);
        });
        await WaitLanded();
        await server.WaitAssertion(() =>
        {
            var outpost = entMan.GetComponent<TransformComponent>(console).GridUid;
            Assert.That(docking.GetDocks(ship).Any(d => d.Comp.DockedWith is { } o && entMan.GetComponent<TransformComponent>(o).GridUid == outpost),
                "the ship docked at the outpost again");
        });

        async Task WaitLanded()
        {
            for (var i = 0; i < 300; i++)
            {
                await pair.RunTicksSync(5);
                var flying = true;
                await server.WaitPost(() => flying = entMan.TryGetComponent<FTLComponent>(ship, out var ftl) && ftl.State != FTLState.Cooldown);
                if (!flying)
                    return;
            }
        }

        Task<(bool Success, string Message)> task = default!;
        await server.WaitPost(() => task = shipyard.StoreShip(console, player));
        for (var i = 0; i < 200 && !task.IsCompleted; i++)
            await pair.RunTicksSync(2);
        var result = await task;
        Assert.That(result.Success, result.Message);
        await pair.CleanReturnAsync();
    }
}
