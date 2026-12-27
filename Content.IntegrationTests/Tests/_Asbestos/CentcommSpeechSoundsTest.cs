using System.Collections.Generic;
using System.Linq;
using Content.Shared.Humanoid;
using Content.Shared.Speech;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Asbestos;

[TestFixture]
public sealed class CentcommSpeechSoundsTest
{
    // ert and other centcomm ghost roles lost their speech sounds when barks are off
    [Test]
    public async Task ErtHasSpeechSounds()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        HashSet<EntityUid> before = default!;
        await server.WaitPost(() =>
        {
            before = entMan.GetEntities().ToHashSet();
            entMan.SpawnAtPosition("RandomHumanoidSpawnerERTLeader", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var ert = entMan.GetEntities()
                .Where(e => !before.Contains(e) && entMan.HasComponent<HumanoidAppearanceComponent>(e))
                .ToList();
            Assert.That(ert, Has.Count.EqualTo(1));
            Assert.That(entMan.GetComponent<SpeechComponent>(ert[0]).SpeechSounds, Is.Not.Null);
        });

        await pair.CleanReturnAsync();
    }
}
