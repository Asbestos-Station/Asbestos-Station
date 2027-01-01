#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Asbestos.Medical;

[TestFixture]
public sealed class OpenIncisionTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private EntityUid Mob => STarget!.Value;
    private EntityUid Chest => SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(Mob, BodyPartType.Chest).First().Id;

    [Test]
    public async Task OpenIncisionBleedsWhenUp()
    {
        await AddAtmosphere();
        await AddGravity();
        var table = ToServer(await Spawn("OperatingTable", TargetCoords));
        await SpawnTarget("MobHuman", TargetCoords);
        await Server.WaitPost(() => SEntMan.System<SharedBuckleSystem>().TryBuckle(Mob, SPlayer, table));
        var buckle = SEntMan.System<SharedBuckleSystem>();
        float Bleeding() => SEntMan.GetComponent<BloodstreamComponent>(Mob).BleedAmount;
        float Blood() => SEntMan.System<SharedBloodstreamSystem>().GetBloodLevel(Mob);

        await Server.WaitPost(() => SEntMan.AddComponent<IncisionOpenComponent>(Chest));
        await RunSeconds(10);
        await Server.WaitAssertion(() => Assert.That(Bleeding(), Is.Zero, "a patient on the table doesn't bleed"));

        await Server.WaitPost(() => buckle.TryUnbuckle(Mob, Mob, popup: false));
        await RunSeconds(60);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bleeding(), Is.GreaterThan(1f), "getting up with an open incision bleeds");
            Assert.That(Blood(), Is.LessThan(1f).And.GreaterThan(0.7f), "but there is enough time to do something about it");
        });

        await Server.WaitPost(() => SEntMan.RemoveComponent<IncisionOpenComponent>(Chest));
        await RunSeconds(40);
        await Server.WaitAssertion(() => Assert.That(Bleeding(), Is.Zero, "closing the incision stops the bleeding"));
    }
}
