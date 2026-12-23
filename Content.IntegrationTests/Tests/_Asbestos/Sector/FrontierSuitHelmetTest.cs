using Content.Shared.Clothing.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// frontier's suits only name their helmet, without a slot. they still need to get it and the action to put it on
/// </summary>
[TestFixture]
public sealed class FrontierSuitHelmetTest
{
    [TestCase("ClothingOuterEVASuitPilot")]
    [TestCase("ClothingOuterHardsuitPilot")]
    public async Task SuitHasHelmet(string suit)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnEntity(suit, map.GridCoords);
            var toggle = entMan.GetComponent<ToggleableClothingComponent>(uid);
            Assert.That(toggle.ClothingUids.Values, Does.Contain("head"), "the helmet is spawned into the head slot");
            Assert.That(toggle.ActionEntity, Is.Not.Null, "there is an action to pull it on");
        });
        await pair.CleanReturnAsync();
    }
}
