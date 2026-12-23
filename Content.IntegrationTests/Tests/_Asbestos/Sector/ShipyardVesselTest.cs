using System.Collections.Generic;
using System.Linq;
using Content.Server.Cargo.Systems;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// every ship the shipyards sell must load, and must cost more than it sells for
/// </summary>
[TestFixture]
public sealed class ShipyardVesselTest
{
    // split so the slices can run as separate processes
    private const int Slices = 3;

    [Test]
    public async Task VesselsLoadAndAreNotArbitrage([Range(0, Slices - 1)] int slice)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var loader = entMan.System<MapLoaderSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var pricing = entMan.System<PricingSystem>();

        var vessels = protoMan.EnumeratePrototypes<VesselPrototype>()
            .OrderBy(v => v.ID)
            .Where((_, i) => i % Slices == slice)
            .ToList();
        Assert.That(vessels, Is.Not.Empty);

        var problems = new List<string>();
        foreach (var vessel in vessels)
        {
            await server.WaitPost(() =>
            {
                maps.CreateMap(out var mapId);
                try
                {
                    if (!loader.TryLoadGrid(mapId, vessel.ShuttlePath, out var grid))
                    {
                        problems.Add($"{vessel.ID}: failed to load {vessel.ShuttlePath}");
                        return;
                    }

                    // sold ships always have one, it changes how they are appraised
                    entMan.EnsureComponent<Content.Shared._NF.Shipyard.Components.ShuttleDeedComponent>(grid.Value);
                    var value = pricing.AppraiseGrid(grid.Value);
                    if (vessel.Price < value)
                        problems.Add($"{vessel.ID}: costs {vessel.Price} but sells for {value:F0}");

                    // A ship as bought must fit the hangar's limits, or its owner could never store it
                    var shipyard = entMan.System<Content.Server._NF.Shipyard.Systems.ShipyardSystem>();
                    if (shipyard.CheckStorageLimits(grid.Value) is { } limit)
                        problems.Add($"{vessel.ID}: can't be stored as bought: {limit}");
                }
                catch (Exception e)
                {
                    problems.Add($"{vessel.ID}: {Describe(e)}");
                }
                finally
                {
                    maps.DeleteMap(mapId);
                }
            });
        }

        Assert.That(problems, Is.Empty, string.Join('\n', problems));
        await pair.CleanReturnAsync();
    }

    /// <summary>what the value of the shipyard's ships consists of. Run by hand when prices drift</summary>
    [Test, Explicit]
    public async Task DumpAppraisal()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var totals = new Dictionary<string, (int Count, double Value)>();
        foreach (var vessel in protoMan.EnumeratePrototypes<VesselPrototype>().OrderBy(v => v.ID).Where((_, i) => i % 6 == 0))
        {
            await server.WaitPost(() =>
            {
                entMan.System<SharedMapSystem>().CreateMap(out var mapId);
                if (entMan.System<MapLoaderSystem>().TryLoadGrid(mapId, vessel.ShuttlePath, out var grid))
                {
                    entMan.EnsureComponent<Content.Shared._NF.Shipyard.Components.ShuttleDeedComponent>(grid.Value);
                    entMan.System<PricingSystem>().AppraiseGrid(grid.Value, null, (uid, price) =>
                    {
                        var id = entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "?";
                        var old = totals.GetValueOrDefault(id);
                        totals[id] = (old.Count + 1, old.Value + price);
                    });
                }

                entMan.System<SharedMapSystem>().DeleteMap(mapId);
            });
        }

        await TestContext.Out.WriteLineAsync($"TOTAL {totals.Values.Sum(v => v.Value):F0}");
        foreach (var (id, (count, value)) in totals.OrderByDescending(p => p.Value.Value).Take(60))
        {
            await TestContext.Out.WriteLineAsync($"APPRAISAL {id} x{count} = {value:F0} ({value / count:F1} each)");
        }
    }

    private static string Describe(Exception e)
    {
        var root = e.GetBaseException();
        var frames = root.StackTrace?.Split('\n').Where(f => f.Contains("at Content.")).Take(2).Select(f => f.Trim());
        return $"{root.Message.Split('\n')[0].Trim()} {string.Join(' ', frames ?? [])}";
    }
}