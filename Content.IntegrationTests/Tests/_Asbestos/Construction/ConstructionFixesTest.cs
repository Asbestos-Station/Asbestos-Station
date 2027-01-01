#pragma warning disable RA0002 // the tests set the mode of the RPD directly
using System.Collections.Generic;
using System.Linq;
using Content.Client.RCD;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Tools;
using Content.Shared._Asbestos.Construction;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IgnitionSource;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Maps;
using Content.Shared.NodeContainer;
using Content.Shared.RCD;
using Content.Shared.RCD.Components;
using Content.Shared.Tag;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Placement;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Asbestos.Construction;

[TestFixture]
public sealed class ConstructionFixesTest
{
    private static readonly ProtoId<TagPrototype> Unstackable = "Unstackable";

    /// <summary>
    /// everything the RPD builds ends up anchored on the chosen pipe layer. pipes fit on every layer of a tile, devices
    /// like vents and filters only once
    /// </summary>
    [Test]
    public async Task RpdBuildsOnLayers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap(true, "Plating");
        var ent = server.EntMan;
        var protos = server.ProtoMan;
        var interaction = ent.System<SharedInteractionSystem>();
        var hands = ent.System<SharedHandsSystem>();
        var tags = ent.System<TagSystem>();
        var maps = ent.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            var user = ent.SpawnAtPosition("AdminObserver", map.GridCoords);
            var modes = protos.Index<EntityPrototype>("RPD").Components["RCD"].Component as RCDComponent;
            Assert.That(modes, Is.Not.Null);

            using (Assert.EnterMultipleScope())
            {
                // a device still goes on top of a pipe
                foreach (var mode in new ProtoId<RCDPrototype>[] { "PipeStraight", "VentGas" })
                {
                    var rpd = ent.SpawnAtPosition("RPD", map.GridCoords);
                    Assert.That(hands.TryPickupAnyHand(user, rpd));
                    var rcd = ent.GetComponent<RCDComponent>(rpd);
                    rcd.ProtoId = mode;
                    rcd.ConstructionLayer = mode == "VentGas" ? AtmosPipeLayer.Secondary : AtmosPipeLayer.Primary;
                    interaction.InteractDoAfter(user, rpd, null, map.GridCoords, true);
                    ent.DeleteEntity(rpd);
                }

                var both = maps.GetAnchoredEntities(map.Grid.Owner, map.Grid.Comp, map.Tile.GridIndices)
                    .Where(x => ent.HasComponent<NodeContainerComponent>(x)).ToList();
                Assert.That(both, Has.Count.EqualTo(2));
                both.ForEach(x => ent.DeleteEntity(x));

                foreach (var mode in modes!.AvailablePrototypes)
                {
                    var rcdProto = protos.Index(mode);
                    if (rcdProto.Mode != RcdMode.ConstructObject)
                        continue;

                    var built = new List<EntityUid>();
                    var layered = false;
                    foreach (var layer in Enum.GetValues<AtmosPipeLayer>())
                    {
                        // things that can only be in the middle take up the whole tile, there is no second one
                        if (built.Count > 0 && !layered)
                            break;

                        var rpd = ent.SpawnAtPosition("RPD", map.GridCoords);
                        Assert.That(hands.TryPickupAnyHand(user, rpd));
                        var rcd = ent.GetComponent<RCDComponent>(rpd);
                        rcd.ProtoId = mode;
                        rcd.ConstructionLayer = layer;

                        // twice: the second one has to be refused, it is the same thing on the same layer
                        for (var i = 0; i < 2; i++)
                        {
                            interaction.InteractDoAfter(user, rpd, null, map.GridCoords, true);
                        }

                        var here = maps.GetAnchoredEntities(map.Grid.Owner, map.Grid.Comp, map.Tile.GridIndices)
                            .Where(x => !built.Contains(x) && ent.HasComponent<NodeContainerComponent>(x)).ToList();
                        Assert.That(here, Has.Count.EqualTo(1), $"{mode} on {layer}");
                        if (here.Count == 0)
                            continue;

                        built.AddRange(here);
                        layered = ent.TryGetComponent(here[0], out AtmosPipeLayersComponent pipe)
                            && pipe.NumberOfPipeLayers > 1 && !pipe.PipeLayersLocked;
                        if (layered)
                        {
                            Assert.That(pipe!.CurrentPipeLayer, Is.EqualTo(layer), $"{mode} on {layer}");
                            foreach (var node in ent.GetComponent<NodeContainerComponent>(here[0]).Nodes.Values.OfType<PipeNode>())
                            {
                                Assert.That(node.CurrentPipeLayer, Is.EqualTo(layer), $"node of {mode} on {layer}");
                            }
                        }

                        // devices take the tile for themselves: no other one next to it on any layer, pipes are fine
                        if (tags.HasTag(here[0], Unstackable))
                        {
                            foreach (var other in Enum.GetValues<AtmosPipeLayer>())
                            {
                                rcd.ConstructionLayer = other;
                                foreach (var device in new ProtoId<RCDPrototype>[] { mode, "VentScrubber" })
                                {
                                    rcd.ProtoId = device;
                                    interaction.InteractDoAfter(user, rpd, null, map.GridCoords, true);
                                }
                            }

                            var devices = maps.GetAnchoredEntities(map.Grid.Owner, map.Grid.Comp, map.Tile.GridIndices)
                                .Count(x => tags.HasTag(x, Unstackable));
                            Assert.That(devices, Is.EqualTo(1), $"devices next to {mode} on {layer}");
                            ent.DeleteEntity(here[0]);
                            built.Clear();
                        }

                        ent.DeleteEntity(rpd);
                    }

                    foreach (var thing in built)
                    {
                        ent.DeleteEntity(thing);
                    }
                }
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// the client tells the server which layer the mouse is on and shows it on the preview
    /// </summary>
    [Test]
    public async Task RpdPreviewFollowsLayer()
    {
        // dirty: the player doesn't get their own body back, the next test must not reuse this server as it is
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap(true, "Plating");
        var rpd = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            var user = server.EntMan.SpawnAtPosition("AdminObserver", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            rpd = server.EntMan.SpawnAtPosition("RPD", map.GridCoords);
            server.EntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, rpd);
            var rcd = server.EntMan.GetComponent<RCDComponent>(rpd);
            rcd.ProtoId = "PipeStraight";
            server.EntMan.Dirty(rpd, rcd);
        });
        await pair.RunTicksSync(20);

        var ghosts = client.EntMan.System<RCDConstructionGhostSystem>();
        var placement = client.ResolveDependency<IPlacementManager>();
        foreach (var layer in new[] { AtmosPipeLayer.Secondary, AtmosPipeLayer.Tertiary, AtmosPipeLayer.Primary })
        {
            await client.WaitPost(() => ghosts.SetLayer(layer));
            await pair.RunTicksSync(15);
            await client.WaitAssertion(() =>
            {
                Assert.That(placement.IsActive);
                Assert.That(ghosts.HasLayers);
                var ghost = client.EntMan.EntityQuery<AtmosPipeLayersComponent>(true).First();
                Assert.That(ghost.CurrentPipeLayer, Is.EqualTo(layer));
                Assert.That(server.EntMan.GetComponent<RCDComponent>(rpd).ConstructionLayer, Is.EqualTo(layer));
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// welding as an aghost doesn't leave sparks behind that nobody can remove
    /// </summary>
    [Test]
    public async Task InstantWeldingLeavesNoSparks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap(true, "Plating");
        var ent = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var user = ent.SpawnAtPosition("AdminObserver", map.GridCoords);
            var welder = ent.SpawnAtPosition("WelderExperimental", map.GridCoords);
            var airlock = ent.SpawnAtPosition("Airlock", map.GridCoords);
            Assert.That(ent.System<SharedHandsSystem>().TryPickupAnyHand(user, welder));
            Assert.That(ent.System<ItemToggleSystem>().TryActivate(welder, user));
            var before = ent.GetComponent<WeldableComponent>(airlock).IsWelded;
            ent.System<SharedInteractionSystem>().InteractUsing(user, welder, airlock, map.GridCoords);
            Assert.That(ent.GetComponent<WeldableComponent>(airlock).IsWelded, Is.Not.EqualTo(before));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var sparks = ent.EntityQuery<MetaDataComponent>(true).Count(x => x.EntityPrototype?.ID.StartsWith("EffectWeldingSparks") == true);
            Assert.That(sparks, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// flooring comes off under directional windows and canisters, the plating below still has to be clear
    /// </summary>
    [Test]
    [TestCase("WindowDirectional")]
    [TestCase("AirCanister")]
    public async Task FlooringComesOffUnder(string obstacle)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap(true, "FloorSteel");
        var ent = server.EntMan;
        var maps = ent.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        string Tile() => tiles[maps.GetTileRef(map.Grid.Owner, map.Grid.Comp, map.Tile.GridIndices).Tile.TypeId].ID;

        await server.WaitPost(() => ent.SpawnAtPosition(obstacle, maps.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, map.Tile.GridIndices)));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var user = ent.SpawnAtPosition("AdminObserver", map.GridCoords);
            var crowbar = ent.SpawnAtPosition("Crowbar", map.GridCoords);
            Assert.That(ent.System<SharedHandsSystem>().TryPickupAnyHand(user, crowbar));
            ent.System<SharedInteractionSystem>().InteractDoAfter(user, crowbar, null, map.GridCoords, true);
            Assert.That(Tile(), Is.EqualTo("Plating"));

            Assert.That(ent.System<SharedHandsSystem>().TryDrop(user, crowbar));
            var welder = ent.SpawnAtPosition("WelderExperimental", map.GridCoords);
            Assert.That(ent.System<SharedHandsSystem>().TryPickupAnyHand(user, welder));
            ent.System<ItemToggleSystem>().TryActivate(welder, user);
            ent.System<SharedInteractionSystem>().InteractDoAfter(user, welder, null, map.GridCoords, true);
            Assert.That(Tile(), Is.EqualTo("Plating"));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// one directional window per edge of the tile, whether it gets built or wrenched down
    /// </summary>
    [Test]
    public async Task DirectionalWindowPerEdge()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap(true, "Plating");
        var ent = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var user = ent.SpawnAtPosition("AdminObserver", map.GridCoords);
            var condition = new DirectionalWindowFitsInTile();
            var anchorable = ent.System<AnchorableSystem>();
            bool Fits(Direction dir) => condition.Condition(user, map.GridCoords, dir);

            using (Assert.EnterMultipleScope())
            {
                foreach (var recipe in server.ProtoMan.EnumeratePrototypes<ConstructionPrototype>().Where(x => x.Graph == "WindowDirectional"))
                {
                    Assert.That(recipe.Conditions.OfType<DirectionalWindowFitsInTile>().Any(), recipe.ID);
                }

                Assert.That(Fits(Direction.South));
                var south = ent.SpawnAttachedTo("WindowDirectional", map.GridCoords, rotation: Direction.South.ToAngle());
                Assert.That(Fits(Direction.South), Is.False);
                Assert.That(Fits(Direction.East));
                Assert.That(Fits(Direction.North));

                var east = ent.SpawnAttachedTo("WindowReinforcedDirectional", map.GridCoords, rotation: Direction.East.ToAngle());
                Assert.That(Fits(Direction.East), Is.False);
                Assert.That(Fits(Direction.North));

                // wrench it down again
                var xform = ent.System<SharedTransformSystem>();
                xform.Unanchor(east);
                var body = ent.GetComponent<PhysicsComponent>(east);
                Assert.That(anchorable.TileFree(map.GridCoords, body, east));
                xform.SetLocalRotation(east, Direction.South.ToAngle());
                Assert.That(anchorable.TileFree(map.GridCoords, body, east), Is.False);
                ent.DeleteEntity(east);

                // on a grille it works as well, but not together with a full window or a wall
                var grille = ent.SpawnAtPosition("Grille", map.GridCoords);
                Assert.That(Fits(Direction.East));
                ent.DeleteEntity(grille);
                var wall = ent.SpawnAtPosition("WallSolid", map.GridCoords);
                Assert.That(Fits(Direction.East), Is.False);
                ent.DeleteEntity(wall);
                var window = ent.SpawnAtPosition("Window", map.GridCoords);
                Assert.That(Fits(Direction.East), Is.False);
                ent.DeleteEntity(south);
                Assert.That(Fits(Direction.East), Is.False);
                ent.DeleteEntity(window);
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// a burning flare sets plasma on fire, an unlit one doesn't
    /// </summary>
    [Test]
    public async Task FlareIgnitesPlasma()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap(true, "Plating");
        var ent = server.EntMan;
        var atmos = ent.System<AtmosphereSystem>();
        var maps = ent.System<SharedMapSystem>();
        var flare = EntityUid.Invalid;
        var user = EntityUid.Invalid;
        var origin = map.Tile.GridIndices;

        await server.WaitPost(() =>
        {
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                var pos = origin + new Vector2i(x, y);
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, pos, map.Tile.Tile);
                if (x != 0 || y != 0)
                    ent.SpawnAtPosition("WallReinforced", maps.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, pos));
            }

            ent.EnsureComponent<GridAtmosphereComponent>(map.Grid.Owner);
            user = ent.SpawnAtPosition("AdminObserver", map.GridCoords);
            flare = ent.SpawnAtPosition("Flare", map.GridCoords);
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            var air = atmos.GetTileMixture(map.Grid.Owner, null, origin, true);
            Assert.That(air, Is.Not.Null);
            air!.SetMoles(Gas.Oxygen, 40f);
            air.SetMoles(Gas.Plasma, 40f);
            air.Temperature = Atmospherics.T20C;
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(atmos.IsHotspotActive(map.Grid.Owner, origin), Is.False);
            Assert.That(ent.System<SharedInteractionSystem>().UseInHandInteraction(user, flare));
            Assert.That(ent.GetComponent<IgnitionSourceComponent>(flare).Ignited);
        });
        await pair.RunTicksSync(40);
        await server.WaitAssertion(() => Assert.That(atmos.IsHotspotActive(map.Grid.Owner, origin)));
        await pair.CleanReturnAsync();
    }
}
