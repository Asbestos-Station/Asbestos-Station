using System.Linq;
using Content.Shared.Sprite;
using Content.Shared.Storage.Components;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// spawns everything that comes with contents or a random look in one go. Goob's own sweep tests stop at the first few
/// problems, this one lists them all, which makes it the quickest check after a Frontier update
/// </summary>
[TestFixture]
public sealed class PortedFillTest
{
    [Test]
    public async Task FilledPrototypesAreValid()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var map = await pair.CreateTestMap();

        var ids = server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && !pair.IsTestPrototype(p))
            .Where(p => p.TryGetComponent<StorageFillComponent>(out _, factory)
                        || p.TryGetComponent<RandomSpriteComponent>(out _, factory))
            .Select(p => p.ID)
            .ToList();
        Assert.That(ids, Is.Not.Empty);

        foreach (var chunk in ids.Chunk(100))
        {
            var spawned = Array.Empty<EntityUid>();
            await server.WaitPost(() => spawned = chunk.Select(id => entMan.SpawnAttachedTo(id, map.GridCoords)).ToArray());
            await pair.RunTicksSync(3);
            await server.WaitPost(() =>
            {
                foreach (var uid in spawned)
                {
                    entMan.DeleteEntity(uid);
                }
            });
        }

        // problems are logged as errors, which fail the test
        await pair.CleanReturnAsync();
    }
}
