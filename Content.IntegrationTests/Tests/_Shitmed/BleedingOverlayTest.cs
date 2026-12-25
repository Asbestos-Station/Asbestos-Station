using System.Linq;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Shitmed;

/// <summary>
/// the bleeding overlay goes away when bleeding is stopped, even though the part didn't heal
/// </summary>
[TestFixture]
public sealed class BleedingOverlayTest
{
    [Test]
    public async Task OverlayClearsWhenBleedingStops()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var sEntMan = server.ResolveDependency<IEntityManager>();
        var cEntMan = client.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();

        EntityUid mob = default;
        EntityUid chest = default;
        await server.WaitPost(() =>
        {
            mob = sEntMan.SpawnEntity("MobHuman", map.GridCoords);
            chest = sEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(mob, BodyPartType.Chest).First().Id;
            var slash = new DamageSpecifier { DamageDict = { ["Slash"] = 40 } };
            sEntMan.System<DamageableSystem>().TryChangeDamage(mob, slash, ignoreResistances: true, targetPart: TargetBodyPart.Chest, canMiss: false);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var wounds = sEntMan.System<WoundSystem>().GetWoundableWounds(chest).ToList();
            Assert.That(wounds.Any(w => sEntMan.TryGetComponent<BleedInflicterComponent>(w, out var b) && b.IsBleeding),
                "a slash makes the chest bleed");
        });

        bool OverlayShown()
        {
            var body = pair.ToClientUid(mob);
            var sprites = cEntMan.System<SpriteSystem>();
            return sprites.LayerMapTryGet(body, "ChestBleeding", out var layer, false)
                   && sprites.TryGetLayer(body, layer, out var data, false)
                   && data.Visible;
        }

        await client.WaitAssertion(() => Assert.That(OverlayShown(), "the client shows the chest bleeding"));

        // stop the bleeding without healing the chest, like a tourniquet or a clamp
        await server.WaitPost(() => sEntMan.System<WoundSystem>().TryHaltAllBleeding(chest));
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() => Assert.That(OverlayShown(), Is.False, "the overlay goes away once the bleeding stopped"));
        await pair.CleanReturnAsync();
    }
}
