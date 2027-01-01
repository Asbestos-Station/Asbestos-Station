using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server._Asbestos.Economy;
using Content.Server._Asbestos.Sector;
using Content.Server._Asbestos.ShipSave;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Cargo.Systems;
using Content.Server.Cloning.Components;
using Content.Server.Database;
using Content.Server.DeviceLinking.Systems;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Station.Systems;
using Content.Server.Wires;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Economy;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Xenoarchaeology.Equipment.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// buys a ship in a real round, stores it with cargo, and takes it out again
/// </summary>
[TestFixture]
public sealed class ShipSaveTest
{
    [Test]
    public async Task StoreAndRetrieve()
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
        var db = server.ResolveDependency<IServerDbManager>();
        var ticker = entMan.System<GameTicker>();
        var sector = entMan.System<SectorSystem>();
        var stations = entMan.System<StationSystem>();
        var shipyard = entMan.System<ShipyardSystem>();
        var merc = entMan.System<MercAccountSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        await server.WaitPost(() =>
        {
            cfg.SetCVar(AsbestosCVars.SectorEnabled, true);
            cfg.SetCVar(AsbestosCVars.SectorDebris, false);
            cfg.SetCVar(AsbestosCVars.ShipSaveCooldown, 0f);
            cfg.SetCVar(AsbestosCVars.MercStartingBalance, 1000000);
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await pair.RunTicksSync(30);

        var player = pair.Player!.AttachedEntity!.Value;
        var profile = 0;
        for (var i = 0; i < 100 && !merc.TryGetProfileId(player, out profile); i++)
        {
            await pair.RunTicksSync(5);
        }
        Assert.That(profile, Is.Not.Zero, "the character has a merc account");

        // find a civilian console at the outpost and put a card in it
        Entity<ShipyardConsoleComponent> console = default;
        EntityUid card = default;
        await server.WaitAssertion(() =>
        {
            var query = entMan.AllEntityQueryEnumerator<ShipyardConsoleComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var comp, out var xform))
            {
                if (xform.MapID == sector.SectorMap
                    && shipyard.GetAvailableShuttles(uid, ShipyardConsoleUiKey.Shipyard).available.Count > 0)
                    console = (uid, comp);
            }
            Assert.That(console.Owner.IsValid(), "the outpost has a shipyard console");

            xforms.SetCoordinates(player, entMan.GetComponent<TransformComponent>(console).Coordinates);
            card = entMan.SpawnAttachedTo("PassengerIDCard", entMan.GetComponent<TransformComponent>(console).Coordinates);
            Assert.That(entMan.System<ItemSlotsSystem>().TryInsert(console, console.Comp.TargetIdSlot, card, null));
        });

        EntityUid Ship()
        {
            return entMan.TryGetComponent<ShuttleDeedComponent>(card, out var deed) ? deed.ShuttleUid!.Value : default;
        }

        // buy through the real purchase path
        var vessel = proto.EnumeratePrototypes<VesselPrototype>().Where(v => v.Group == ShipyardConsoleUiKey.Shipyard && string.IsNullOrEmpty(v.Access))
            .OrderBy(v => v.Price).First();
        // which ships are on sale depends on the open console
        await server.WaitPost(() => entMan.System<SharedUserInterfaceSystem>().OpenUi(console.Owner, ShipyardConsoleUiKey.Shipyard, player));
        await server.WaitPost(() => entMan.EventBus.RaiseLocalEvent(console,
            new ShipyardConsolePurchaseMessage(vessel.ID, null) { Actor = player, UiKey = ShipyardConsoleUiKey.Shipyard }));
        await pair.RunTicksSync(5);
        Assert.That(Ship().IsValid(), $"bought {vessel.ID}");

        // cargo that may be kept, and money that may not
        var before = 0;
        EntityUid cash = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ShipOwnerComponent>(Ship()).ProfileId, Is.EqualTo(profile));
            var spot = entMan.AllEntities<Content.Server.Shuttles.Components.ShuttleConsoleComponent>()
                .Select(e => entMan.GetComponent<TransformComponent>(e)).First(x => x.GridUid == Ship()).Coordinates;
            entMan.SpawnAttachedTo("Crowbar", spot);
            cash = entMan.SpawnAttachedTo(MercCurrency.Cash, spot);
            before = Count(entMan, Ship());
        });
        await pair.RunTicksSync(30);

        // someone who doesn't own it can't store it
        await server.WaitPost(() => entMan.GetComponent<ShipOwnerComponent>(Ship()).ProfileId = -1);
        Assert.That((await Run(pair, () => shipyard.StoreShip(console, player))).Success, Is.False);
        await server.WaitPost(() => entMan.GetComponent<ShipOwnerComponent>(Ship()).ProfileId = profile);

        var old = Ship();
        var name = entMan.GetComponent<MetaDataComponent>(old).EntityName;
        var stored = await Run(pair, () => shipyard.StoreShip(console, player));
        Assert.That(stored.Success, stored.Message);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(old), Is.False, "the stored ship left the round");
            Assert.That(entMan.HasComponent<ShuttleDeedComponent>(card), Is.False);
            Assert.That(entMan.EntityExists(cash), "money stays behind");
        });
        var rows = await db.GetStoredShipsAsync(profile);
        Assert.That(rows, Has.Count.EqualTo(1));
        Assert.That(rows[0].Name, Is.EqualTo(name));
        Assert.That(rows[0].CheckedOut, Is.False);

        // someone else's id doesn't work, the owner's does, and only once
        Assert.That(await db.CheckOutShipAsync(rows[0].Id, profile + 1, 1), Is.Null);
        var retrieved = await Run(pair, () => shipyard.RetrieveShip(console, player, rows[0].Id));
        Assert.That(retrieved.Success, retrieved.Message);
        Assert.That(await db.CheckOutShipAsync(rows[0].Id, profile, 1), Is.Null, "a save can only be loaded once");
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var ship = Ship();
            Assert.That(entMan.GetComponent<TransformComponent>(ship).MapID, Is.EqualTo(sector.SectorMap));
            Assert.That(entMan.GetComponent<MetaDataComponent>(ship).EntityName, Is.EqualTo(name));
            Assert.That(stations.GetOwningStation(ship), Is.Not.Null);
            Assert.That(Count(entMan, ship), Is.EqualTo(before - 1).Within(2), "everything but the money came back");
            Assert.That(Contains(entMan, ship, "Crowbar"), "cargo came back");
            Assert.That(Contains(entMan, ship, MercCurrency.Cash), Is.False);
        });

        // it can be stored again, replacing its old row, a duplicate of an old row is refused
        stored = await Run(pair, () => shipyard.StoreShip(console, player));
        Assert.That(stored.Success, stored.Message);
        var again = await db.GetStoredShipsAsync(profile);
        Assert.That(again, Has.Count.EqualTo(1));
        Assert.That(again[0].Id, Is.Not.EqualTo(rows[0].Id));
        Assert.That(await db.StoreShipAsync(new AsbestosSavedShip { ProfileId = profile, SavedAt = DateTime.UtcNow }, rows[0].Id), Is.False);

        // ships still out when the round ends aren't lost: with one hangar slot, one of two is stored and the other is
        // paid out. The owner standing aboard doesn't stop it
        retrieved = await Run(pair, () => shipyard.RetrieveShip(console, player, again[0].Id));
        Assert.That(retrieved.Success, retrieved.Message);
        await pair.RunTicksSync(30);
        EntityUid secondCard = default;
        await server.WaitPost(() =>
        {
            var slots = entMan.System<ItemSlotsSystem>();
            slots.TryEject(console, console.Comp.TargetIdSlot, null, out _);
            secondCard = entMan.SpawnAttachedTo("PassengerIDCard", entMan.GetComponent<TransformComponent>(console).Coordinates);
            slots.TryInsert(console, console.Comp.TargetIdSlot, secondCard, null);
            entMan.EventBus.RaiseLocalEvent(console,
                new ShipyardConsolePurchaseMessage(vessel.ID, null) { Actor = player, UiKey = ShipyardConsoleUiKey.Shipyard });
        });
        await pair.RunTicksSync(30);
        Assert.That(entMan.HasComponent<ShuttleDeedComponent>(secondCard), "bought a second ship");

        var balanceBefore = 0;
        await server.WaitPost(() =>
        {
            merc.TryGetBalance(profile, out balanceBefore);
            xforms.SetCoordinates(player, new EntityCoordinates(Ship(), 0, 0));
            cfg.SetCVar(AsbestosCVars.ShipSaveSlots, 1);
            ticker.RestartRound();
        });

        int? balanceAfter = null;
        List<AsbestosSavedShip> afterRound = new();
        for (var i = 0; i < 100; i++)
        {
            await pair.RunTicksSync(5);
            balanceAfter = await db.GetMercBalanceAsync(profile);
            afterRound = (await db.GetStoredShipsAsync(profile)).Where(s => !s.CheckedOut).ToList();
            if (afterRound.Count == 1 && balanceAfter > balanceBefore)
                break;
        }
        Assert.That(afterRound, Has.Count.EqualTo(1), "one ship was stored at round end");
        Assert.That(balanceAfter, Is.GreaterThan(balanceBefore), "the other was paid out");

        await server.WaitPost(() => cfg.SetCVar(AsbestosCVars.ShipSaveSlots, AsbestosCVars.ShipSaveSlots.DefaultValue));
        await pair.CleanReturnAsync();
    }

    /// <summary>A ship's doors open for the holder of its owner's ID and nobody else</summary>
    [Test]
    public async Task DoorsOpenForOwnerOnly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var shipyard = entMan.System<ShipyardSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var loader = entMan.System<Robust.Shared.EntitySerialization.Systems.MapLoaderSystem>();
        var access = entMan.System<Content.Shared.Access.Systems.AccessReaderSystem>();
        var hands = entMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();

        await server.WaitAssertion(() =>
        {
            var vessel = proto.EnumeratePrototypes<VesselPrototype>().OrderBy(v => v.Price).First();
            maps.CreateMap(out var map);
            Assert.That(loader.TryLoadGrid(map, vessel.ShuttlePath, out var grid));

            var spot = new EntityCoordinates(grid!.Value, 0, 0);
            var card = entMan.SpawnAttachedTo("PassengerIDCard", spot);
            var owner = entMan.SpawnAttachedTo("MobHuman", spot);
            var stranger = entMan.SpawnAttachedTo("MobHuman", spot);
            Assert.That(hands.TryPickupAnyHand(owner, card));

            // without a record on the card there is nothing to key to, and nothing changes
            Assert.That(shipyard.LockShipToOwner(grid.Value, card), Is.Zero);

            entMan.EnsureComponent<Content.Shared.StationRecords.StationRecordKeyStorageComponent>(card).Key =
                new Content.Shared.StationRecords.StationRecordKey(7, grid.Value);
            Assert.That(shipyard.LockShipToOwner(grid.Value, card), Is.GreaterThan(0), $"{vessel.ID} has doors to lock");

            var doors = entMan.AllEntities<Content.Shared.Doors.Components.DoorComponent>()
                .Where(d => entMan.GetComponent<TransformComponent>(d).GridUid == grid.Value
                            && entMan.HasComponent<Content.Shared.Access.Components.AccessReaderComponent>(d))
                .ToList();
            Assert.That(doors, Is.Not.Empty);
            foreach (var door in doors)
            {
                Assert.That(access.IsAllowed(owner, door), $"the owner opens {entMan.ToPrettyString(door)}");
                Assert.That(access.IsAllowed(stranger, door), Is.False, $"a stranger can't open {entMan.ToPrettyString(door)}");
            }

            // the crew screen on the ship's console: only the owner can give access, and it works door by door
            var console = entMan.AllEntities<Content.Server.Shuttles.Components.ShuttleConsoleComponent>()
                .First(c => entMan.GetComponent<TransformComponent>(c).GridUid == grid.Value);
            var strangerCard = entMan.SpawnAttachedTo("PassengerIDCard", spot);
            entMan.EnsureComponent<Content.Shared.StationRecords.StationRecordKeyStorageComponent>(strangerCard).Key =
                new Content.Shared.StationRecords.StationRecordKey(8, grid.Value);
            Assert.That(hands.TryPickupAnyHand(stranger, strangerCard));
            var bystander = entMan.SpawnAttachedTo("MobHuman", spot);
            var door0 = doors[0];

            void Send(EntityUid actor, Robust.Shared.GameObjects.BoundUserInterfaceMessage message)
            {
                message.Actor = actor;
                message.UiKey = Content.Shared._Asbestos.ShipSave.ShipCrewUiKey.Key;
                entMan.EventBus.RaiseLocalEvent(console, (object) message);
            }

            Send(stranger, new Content.Shared._Asbestos.ShipSave.ShipCrewGrantMessage(entMan.GetNetEntity(stranger)));
            Assert.That(access.IsAllowed(stranger, door0), Is.False, "nobody but the owner gives access");

            Send(owner, new Content.Shared._Asbestos.ShipSave.ShipCrewGrantMessage(entMan.GetNetEntity(stranger)));
            Assert.That(doors.All(d => access.IsAllowed(stranger, d)), "crew open every door");
            Assert.That(access.IsAllowed(bystander, door0), Is.False);

            var crew = entMan.GetComponent<ShipOwnerComponent>(grid.Value).Crew;
            Assert.That(crew, Has.Count.EqualTo(1));
            Send(owner, new Content.Shared._Asbestos.ShipSave.ShipCrewRevokeMessage(crew.Keys.First()));
            Assert.That(access.IsAllowed(stranger, door0), Is.False, "access can be taken away");

            Send(owner, new Content.Shared._Asbestos.ShipSave.ShipCrewSetLockedMessage(false));
            Assert.That(doors.All(d => access.IsAllowed(bystander, d)), "open doors let anyone in");
            Send(owner, new Content.Shared._Asbestos.ShipSave.ShipCrewSetLockedMessage(true));
            Assert.That(access.IsAllowed(bystander, door0), Is.False);
            Assert.That(access.IsAllowed(owner, door0));

            maps.DeleteMap(map);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>buttons, doors, cloners etc. that were linked before storing a ship still work together afterwards</summary>
    [Test]
    public async Task LinksSurviveStorage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var shipyard = entMan.System<ShipyardSystem>();
        var links = entMan.System<DeviceLinkSystem>();
        var doors = entMan.System<SharedDoorSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var map = await pair.CreateTestMap(true, "Plating");

        EntityUid Find(EntityUid ship, string id)
        {
            return entMan.AllEntities<MetaDataComponent>().Select(x => x.Owner).Single(x =>
                entMan.GetComponent<MetaDataComponent>(x).EntityPrototype?.ID == id
                && entMan.GetComponent<TransformComponent>(x).ParentUid == ship);
        }

        EntityUid ship = default;
        await server.WaitAssertion(() =>
        {
            ship = map.Grid.Owner;
            entMan.EnsureComponent<Content.Server.Shuttles.Components.ShuttleComponent>(ship);
            for (var x = 0; x < 7; x++)
            {
                maps.SetTile(map.Grid, new Vector2i(x, 0), map.Tile.Tile);
            }

            EntityUid Spawn(string id, int x)
            {
                return entMan.SpawnAtPosition(id, new EntityCoordinates(ship, x + 0.5f, 0.5f));
            }

            var button = Spawn("SignalButton", 0);
            links.SaveLinks(null, button, Spawn("ShuttersNormal", 1), [("Pressed", "Toggle")]);
            links.LinkDefaults(null, Spawn("ComputerCloningConsole", 2), Spawn("CloningPod", 3));
            links.LinkDefaults(null, Spawn("ComputerAnalysisConsole", 4), Spawn("MachineArtifactAnalyzer", 5));

            Spawn("Airlock", 6);

            // two doors somewhere else. They can't come along, but they must not break the save either
            for (var i = 0; i < 2; i++)
            {
                var outside = entMan.SpawnAtPosition("ShuttersNormal", new EntityCoordinates(map.MapUid, -10 - i, 0));
                links.SaveLinks(null, button, outside, [("Pressed", "Toggle")]);
            }
            Assert.That(entMan.GetComponent<DeviceLinkSourceComponent>(button).LinkedPorts, Has.Count.EqualTo(3));
        });
        await server.WaitRunTicks(5);

        // twice, a ship is stored every round
        for (var i = 0; i < 2; i++)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(shipyard.TrySerializeShip(ship, out var data), "the ship can be saved");
                entMan.DeleteEntity(ship);
                Assert.That(shipyard.TryDeserializeShip(data, "test", out var loaded), "the ship can be loaded");
                ship = loaded!.Value;
            });
            await server.WaitRunTicks(5);

            await server.WaitAssertion(() =>
            {
                var button = Find(ship, "SignalButton");
                var shutter = Find(ship, "ShuttersNormal");
                Assert.That(entMan.GetComponent<DeviceLinkSourceComponent>(button).LinkedPorts.Keys, Is.EquivalentTo(new[] { shutter }));
                Assert.That(entMan.GetComponent<DoorComponent>(shutter).State, Is.EqualTo(DoorState.Closed));
                Assert.That(entMan.GetComponent<WiresComponent>(Find(ship, "Airlock")).WiresList, Is.Not.Empty, "the airlock has wires");
                links.InvokePort(button, "Pressed");
            });
            await server.WaitRunTicks(5);

            await server.WaitAssertion(() =>
            {
                var shutter = Find(ship, "ShuttersNormal");
                Assert.That(entMan.GetComponent<DoorComponent>(shutter).State, Is.Not.EqualTo(DoorState.Closed), "the button opens the door");
                doors.SetState(shutter, DoorState.Closed);

                var pod = Find(ship, "CloningPod");
                Assert.That(entMan.GetComponent<CloningConsoleComponent>(Find(ship, "ComputerCloningConsole")).CloningPod, Is.EqualTo(pod));

                var analyzer = Find(ship, "MachineArtifactAnalyzer");
                var console = Find(ship, "ComputerAnalysisConsole");
                Assert.That(entMan.GetComponent<AnalysisConsoleComponent>(console).AnalyzerEntity, Is.EqualTo(analyzer));
                Assert.That(entMan.GetComponent<ArtifactAnalyzerComponent>(analyzer).Console, Is.EqualTo(console));
            });
        }

        await server.WaitPost(() => entMan.DeleteEntity(ship));
        await pair.CleanReturnAsync();
    }

    /// <summary>buttons switch thrusters, and storing a ship with its thrusters off doesn't make them cheaper</summary>
    [Test]
    [TestCase("Thruster")]
    [TestCase("SmallThruster")]
    [TestCase("Gyroscope")]
    public async Task ButtonsSwitchThrusters(string id)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var shipyard = entMan.System<ShipyardSystem>();
        var links = entMan.System<DeviceLinkSystem>();
        var map = await pair.CreateTestMap(true, "Plating");

        EntityUid ship = default, button = default, thruster = default;
        var load = 0f;
        await server.WaitPost(() =>
        {
            ship = map.Grid.Owner;
            entMan.EnsureComponent<Content.Server.Shuttles.Components.ShuttleComponent>(ship);
            button = entMan.SpawnAtPosition("SignalButton", map.GridCoords);
            thruster = entMan.SpawnAtPosition(id, map.GridCoords);
            links.SaveLinks(null, button, thruster, [("Pressed", "Toggle")]);
            load = entMan.GetComponent<ApcPowerReceiverComponent>(thruster).Load;
            entMan.GetComponent<ApcPowerReceiverComponent>(thruster).NeedsPower = false;
        });
        Assert.That(load, Is.GreaterThan(1));
        await server.WaitRunTicks(5);

        async Task Press(bool on)
        {
            await server.WaitPost(() => links.InvokePort(button, "Pressed"));
            await server.WaitRunTicks(5);
            await server.WaitAssertion(() =>
            {
                var comp = entMan.GetComponent<Content.Server.Shuttles.Components.ThrusterComponent>(thruster);
                Assert.That(comp.Enabled, Is.EqualTo(on));
                Assert.That(comp.IsOn, Is.EqualTo(on));
                Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(thruster).Load, Is.EqualTo(on ? load : 1));
            });
        }

        await Press(false);
        await Press(true);
        await Press(false);

        await server.WaitAssertion(() =>
        {
            Assert.That(shipyard.TrySerializeShip(ship, out var data));
            entMan.DeleteEntity(ship);
            Assert.That(shipyard.TryDeserializeShip(data, "test", out var loaded));
            ship = loaded!.Value;
            var source = entMan.AllEntities<DeviceLinkSourceComponent>().Single(x => entMan.GetComponent<TransformComponent>(x).GridUid == ship);
            button = source;
            thruster = source.Comp.LinkedPorts.Keys.Single();
        });
        await server.WaitRunTicks(5);
        await Press(true);

        await server.WaitPost(() => entMan.DeleteEntity(ship));
        await pair.CleanReturnAsync();
    }

    /// <summary>ships must survive a round trip: nothing refills, duplicates or disappears</summary>
    [Test]
    public async Task VesselsRoundTrip([Range(0, 2)] int slice)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var shipyard = entMan.System<ShipyardSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var loader = entMan.System<Robust.Shared.EntitySerialization.Systems.MapLoaderSystem>();
        var pricing = entMan.System<PricingSystem>();
        var problems = new System.Collections.Generic.List<string>();

        foreach (var vessel in proto.EnumeratePrototypes<VesselPrototype>().OrderBy(v => v.ID).Where((_, i) => i % 9 == slice))
        {
            MapId map = default;
            Entity<Robust.Shared.Map.Components.MapGridComponent>? grid = null;
            await server.WaitPost(() =>
            {
                maps.CreateMap(out map);
                loader.TryLoadGrid(map, vessel.ShuttlePath, out grid);
            });
            await server.WaitRunTicks(3); // let spawners finish

            await server.WaitPost(() =>
            {
                if (grid == null)
                    return;

                // things that stay behind when a ship is really stored
                foreach (var item in shipyard.FilterShip(grid.Value.Owner).Leave)
                {
                    entMan.DeleteEntity(item);
                }

                var before = Tally(entMan, grid.Value.Owner);
                var connected = Connected(entMan, grid.Value.Owner);
                var (count, value) = (Count(entMan, grid.Value.Owner), pricing.AppraiseGrid(grid.Value));
                if (!shipyard.TrySerializeShip(grid.Value, out var data))
                    problems.Add($"{vessel.ID}: can't be saved");
                else if (!shipyard.TryDeserializeShip(data, vessel.ID, out var ship))
                    problems.Add($"{vessel.ID}: can't be loaded");
                else
                {
                    var (newCount, newValue) = (Count(entMan, ship.Value), pricing.AppraiseGrid(ship.Value));
                    if (newCount != count || Math.Abs(newValue - value) > 1 + value * 0.01)
                        problems.Add($"{vessel.ID}: {count} entities worth {value:F0} became {newCount} worth {newValue:F0}: " +
                            string.Join(", ", before.Except(Tally(entMan, ship.Value)).Select(p => $"{p.Value} {p.Key}")));
                    if (Connected(entMan, ship.Value) != connected)
                        problems.Add($"{vessel.ID}: {Connected(entMan, ship.Value)} of {connected} devices are on the device network");
                    entMan.DeleteEntity(ship.Value);
                }

                maps.DeleteMap(map);
            });
        }

        Assert.That(problems, Is.Empty, string.Join('\n', problems));
        await pair.CleanReturnAsync();
    }

    private static async Task<(bool Success, string Message)> Run(Pair.TestPair pair, Func<Task<(bool, string)>> action)
    {
        Task<(bool Success, string Message)> task = default!;
        await pair.Server.WaitPost(() => task = action());
        for (var i = 0; i < 200 && !task.IsCompleted; i++)
        {
            await pair.RunTicksSync(2);
        }

        Assert.That(task.IsCompleted, "the hangar answered");
        return await task;
    }

    private static System.Collections.Generic.Dictionary<string, int> Tally(IEntityManager entMan, EntityUid root,
        System.Collections.Generic.Dictionary<string, int> found = null)
    {
        found ??= new System.Collections.Generic.Dictionary<string, int>();
        var children = entMan.GetComponent<TransformComponent>(root).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            var id = entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID ?? "?";
            found[id] = found.GetValueOrDefault(id) + 1;
            Tally(entMan, child, found);
        }

        return found;
    }

    private static int Connected(IEntityManager entMan, EntityUid grid)
    {
        var network = entMan.System<DeviceNetworkSystem>();
        return entMan.AllEntities<DeviceNetworkComponent>()
            .Count(d => entMan.GetComponent<TransformComponent>(d).GridUid == grid && network.IsDeviceConnected(d, d.Comp));
    }

    private static int Count(IEntityManager entMan, EntityUid root)
    {
        var n = 0;
        var children = entMan.GetComponent<TransformComponent>(root).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            // sounds that happen to be playing are entities too, and aren't saved
            if (!entMan.HasComponent<Robust.Shared.Audio.Components.AudioComponent>(child))
                n += 1 + Count(entMan, child);
        }

        return n;
    }

    private static bool Contains(IEntityManager entMan, EntityUid root, string id)
    {
        var children = entMan.GetComponent<TransformComponent>(root).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID == id || Contains(entMan, child, id))
                return true;
        }

        return false;
    }
}
