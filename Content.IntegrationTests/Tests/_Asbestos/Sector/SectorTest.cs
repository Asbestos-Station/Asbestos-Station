using Robust.Shared.Map.Components;
using System.Linq;
using Content.Server._Asbestos.Sector;
using Content.Server._NF.PublicTransit.Components;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Sector;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._NF.Shuttles;
using Content.Shared.GameTicking;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// starts a real round with the sector enabled and checks that it exists beside the station without disturbing it
/// </summary>
[TestFixture]
public sealed class SectorTest
{
    [Test]
    public async Task SectorGeneratesBesideStation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            Connected = true,
            InLobby = true,
        });
        var server = pair.Server;
        // pvs is on here, so the client can predict damage on the spawned player before its body parts arrive.
        // goob logs that as an error in debug builds, it's known and harmless, so only server errors fail this test.
        // the pair is dirty so this doesn't leak
        pair.ClientLogHandler.FailureLevel = Robust.Shared.Log.LogLevel.Fatal;
        var entMan = server.ResolveDependency<IEntityManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var ticker = entMan.System<GameTicker>();
        var sector = entMan.System<SectorSystem>();
        var stations = entMan.System<StationSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        await server.WaitPost(() =>
        {
            cfg.SetCVar(AsbestosCVars.SectorEnabled, true);
            cfg.SetCVar(AsbestosCVars.SectorPointsOfInterest, true); // off by default, but still has to work
            // tests send everything to the client by default, which the engine can't do for grids loaded mid-round
            cfg.SetCVar(Robust.Shared.CVars.NetPVS, true);
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

            // the sector is on its own, initialized map
            Assert.That(sector.SectorMap, Is.Not.EqualTo(MapId.Nullspace));
            Assert.That(sector.SectorMap, Is.Not.EqualTo(ticker.DefaultMap));
            Assert.That(maps.IsInitialized(sector.SectorMap));
            Assert.That(entMan.EntityQuery<MapComponent, SectorMapComponent>(true).Count(), Is.EqualTo(1));

            // outposts and points of interest exist, and are all marked as sector stations
            var sectorStations = 0;
            var query = entMan.AllEntityQueryEnumerator<StationDataComponent>();
            while (query.MoveNext(out var uid, out var data))
            {
                var onSector = data.Grids.Any(g => entMan.GetComponent<TransformComponent>(g).MapID == sector.SectorMap);
                // buses may already be in transit, on neither map
                var onStation = data.Grids.Any(g => entMan.GetComponent<TransformComponent>(g).MapID == ticker.DefaultMap);
                Assert.That(entMan.HasComponent<SectorStationComponent>(uid), Is.EqualTo(!onStation),
                    $"{entMan.ToPrettyString(uid)} has the wrong sector marker");
                if (onSector)
                    sectorStations++;
            }
            Assert.That(sectorStations, Is.GreaterThan(5), "points of interest should have spawned");
            Assert.That(entMan.EntityQuery<Content.Server._NF.Smuggling.Components.DeadDropComponent>(true).Any(),
                "dead drops were placed at the points of interest");

            // station-wide systems and round-start spawning only see the crew's station
            Assert.That(stations.GetStations(), Has.Count.EqualTo(1));
            Assert.That(ticker.GetSpawnableStations(), Has.Count.EqualTo(1));
            Assert.That(entMan.HasComponent<SectorStationComponent>(stations.GetStations()[0]), Is.False);

            // the readied player went to the station, not the sector
            var player = pair.Player!.AttachedEntity;
            Assert.That(player, Is.Not.Null);
            Assert.That(entMan.GetComponent<TransformComponent>(player!.Value).MapID, Is.EqualTo(ticker.DefaultMap));

            // ships can fly between the two
            Assert.That(entMan.HasComponent<FTLDestinationComponent>(maps.GetMap(sector.SectorMap)));
            Assert.That(entMan.HasComponent<FTLDestinationComponent>(maps.GetMap(ticker.DefaultMap)));

            Assert.That(entMan.EntityExists(entMan.System<SectorServiceSystem>().GetServiceEntity()));
        });

        // A bought ship docks at the outpost and can travel within the sector
        await server.WaitAssertion(() =>
        {
            var consoles = entMan.AllEntityQueryEnumerator<ShipyardConsoleComponent, TransformComponent>();
            EntityUid? outpost = null;
            while (consoles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapID == sector.SectorMap)
                    outpost ??= stations.GetOwningStation(uid);
            }
            Assert.That(outpost, Is.Not.Null, "the sector has a shipyard console");

            var vessel = proto.EnumeratePrototypes<VesselPrototype>().OrderBy(v => v.Price).First();
            var shipyard = entMan.System<ShipyardSystem>();
            Assert.That(shipyard.TryPurchaseShuttle(outpost!.Value, vessel.ShuttlePath, out var ship), $"buying {vessel.ID}");
            Assert.That(entMan.GetComponent<TransformComponent>(ship!.Value).MapID, Is.EqualTo(sector.SectorMap));

            entMan.EnsureComponent<ShuttleDeedComponent>(ship.Value);
            var drive = entMan.GetComponent<FTLDriveComponent>(ship.Value).Data;
            Assert.That(drive.FTLToSameMap);
            Assert.That(drive.Range, Is.EqualTo(cfg.GetCVar(AsbestosCVars.SectorShipFtlRange)));
        });
        await pair.RunTicksSync(10);

        // A shuttle runs between the outpost and the station
        EntityUid bus = default;
        await server.WaitAssertion(() =>
        {
            var grid = entMan.GetComponent<StationDataComponent>(stations.GetStations()[0]).Grids.First();
            Assert.That(entMan.GetComponent<StationTransitComponent>(grid).Routes, Does.ContainKey(SectorShuttleLinkSystem.Route),
                "the station is a stop on the shuttle line");

            var buses = entMan.AllEntityQueryEnumerator<TransitShuttleComponent>();
            while (buses.MoveNext(out var uid, out var transit))
            {
                if (transit.RouteId == SectorShuttleLinkSystem.Route)
                    bus = uid;
            }
            Assert.That(bus, Is.Not.EqualTo(EntityUid.Invalid), "the station shuttle spawned");
            var first = entMan.GetComponent<TransitShuttleComponent>(bus).CurrentGrid;
            Assert.That(entMan.GetComponent<TransformComponent>(first).MapID, Is.EqualTo(sector.SectorMap),
                "it starts at the outpost");
        });

        // wait for it to reach the outpost and leave again
        var arrived = false;
        var dockedAtLink = false;
        EntityUid? target = null;
        var timeout = timing.CurTime + TimeSpan.FromMinutes(5);
        while (target == null && timing.CurTime < timeout)
        {
            await pair.RunTicksSync(30);
            await server.WaitPost(() =>
            {
                if (!entMan.TryGetComponent<FTLComponent>(bus, out var ftl))
                {
                    if (entMan.GetComponent<TransformComponent>(bus).MapID != sector.SectorMap)
                        return;

                    arrived = true;
                    var docks = entMan.AllEntityQueryEnumerator<DockingComponent, TransformComponent>();
                    while (docks.MoveNext(out var dock, out var xform))
                    {
                        if (xform.GridUid == bus
                            && dock.DockedWith is { } other
                            && entMan.TryGetComponent<PriorityDockComponent>(other, out var priority)
                            && priority.Tag == "DockAsbestosLink")
                            dockedAtLink = true;
                    }
                }
                else if (arrived)
                    target = ftl.TargetCoordinates.EntityId;
            });
        }

        // the test station has no shuttle dock, so the shuttle parks beside it instead of taking another airlock
        Assert.That(arrived, "the shuttle arrived at the outpost");
        Assert.That(dockedAtLink, "the shuttle docked at the outpost's station shuttle dock");
        Assert.That(target, Is.EqualTo(maps.GetMap(ticker.DefaultMap)), "the shuttle left for the station");

        // A mercenary can late-join at the outpost
        await server.WaitAssertion(() =>
        {
            var jobs = entMan.System<StationJobsSystem>();
            var query = entMan.AllEntityQueryEnumerator<StationJobsComponent, SectorStationComponent>();
            EntityUid? outpost = null;
            while (query.MoveNext(out var uid, out _, out _))
            {
                if (jobs.TryGetJobSlot(uid, "Mercenary", out var slots) && slots == null)
                    outpost = uid;
            }
            Assert.That(outpost, Is.Not.Null, "an outpost offers unlimited Mercenary slots");

            ticker.Respawn(pair.Player!);
            ticker.MakeJoinGame(pair.Player!, outpost!.Value, "Mercenary");
            var mob = pair.Player!.AttachedEntity;
            Assert.That(mob, Is.Not.Null);
            Assert.That(entMan.GetComponent<TransformComponent>(mob!.Value).MapID, Is.EqualTo(sector.SectorMap));
        });

        await server.WaitPost(() =>
        {
            cfg.SetCVar(AsbestosCVars.SectorEnabled, false);
            cfg.SetCVar(AsbestosCVars.SectorPointsOfInterest, false);
            ticker.RestartRound();
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(sector.SectorMap, Is.EqualTo(MapId.Nullspace)));
        await pair.CleanReturnAsync();
    }
}
