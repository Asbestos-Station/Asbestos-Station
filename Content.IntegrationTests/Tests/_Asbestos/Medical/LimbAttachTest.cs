#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Wounds;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Asbestos.Medical;

/// <summary>
/// Limbs that were cut off in a fight can be put back on or replaced, and what's put back on can be healed
/// </summary>
[TestFixture]
public sealed class LimbAttachTest : InteractionTest
{
    // does surgery without waiting
    protected override string PlayerPrototype => "AdminObserver";

    // in the order they have to be done
    private static readonly string[] Surgeries = ["SurgeryStopBloodOutput", "SurgeryFixDismemberment", "SurgeryAttachLeftArm"];

    private EntityUid? Arm(EntityUid mob)
    {
        return SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(mob, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).FirstOrNull()?.Id;
    }

    [Test]
    public async Task ArmsCanBeReplaced()
    {
        await AddAtmosphere();
        await AddGravity();
        var table = ToServer(await Spawn("OperatingTable", TargetCoords));

        foreach (var species in new[] { "MobHuman", "MobTajaran", "MobIPC" })
        {
            foreach (var cybernetic in new[] { false, true })
            {
                await ReplaceArm(table, species, cybernetic);
            }
        }
    }

    private async Task ReplaceArm(EntityUid table, string species, bool cybernetic)
    {
        var what = $"{species}, {(cybernetic ? "cybernetic" : "own")} arm";
        var body = SEntMan.System<SharedBodySystem>();
        var wounds = SEntMan.System<WoundSystem>();
        var surgery = SEntMan.System<SharedSurgerySystem>();
        var hands = SEntMan.System<SharedHandsSystem>();

        EntityUid mob = default, chest = default, arm = default, tool = default;
        await Server.WaitAssertion(() =>
        {
            mob = SEntMan.SpawnAtPosition(species, SEntMan.GetCoordinates(TargetCoords));
            SEntMan.System<SharedBuckleSystem>().TryBuckle(mob, SPlayer, table);
            chest = body.GetBodyChildrenOfType(mob, BodyPartType.Chest).First().Id;
            arm = Arm(mob)!.Value;
            SEntMan.System<DamageableSystem>().TryChangeDamage(mob,
                new DamageSpecifier { DamageDict = { ["Slash"] = 18 } },
                true,
                targetPart: body.GetTargetBodyPart(arm),
                canMiss: false);

            // what the trauma system does when it's cut off
            if (Arm(mob) != null)
            {
                Assert.That(wounds.TryInduceWound(chest, "Blunt", 0f, out var wound));
                SEntMan.System<TraumaSystem>().AddTrauma(chest,
                    (chest, SEntMan.GetComponent<WoundableComponent>(chest)),
                    (wound!.Value.Owner, SEntMan.EnsureComponent<TraumaInflicterComponent>(wound.Value.Owner)),
                    TraumaSystem.Dismemberment,
                    15f,
                    (BodyPartType.Arm, BodyPartSymmetry.Left));
                wounds.AmputateWoundable(chest, arm);
            }

            Assert.That(Arm(mob), Is.Null, what);
            tool = SEntMan.SpawnAtPosition("OmnimedTool", SEntMan.GetCoordinates(PlayerCoords));
            if (cybernetic)
                arm = SEntMan.SpawnAtPosition("LeftArmCybernetic", SEntMan.GetCoordinates(PlayerCoords));
        });
        await RunTicks(3);

        for (var i = 0; i < 20; i++)
        {
            await Server.WaitAssertion(() =>
            {
                // the first one the menu would show
                var id = Surgeries.FirstOrDefault(x =>
                {
                    var ev = new SurgeryValidEvent(mob, chest);
                    SEntMan.EventBus.RaiseLocalEvent(surgery.GetSingleton(x)!.Value, ref ev);
                    return !ev.Cancelled;
                });
                if (id == null || surgery.GetNextStep(mob, chest, surgery.GetSingleton(id)!.Value, SPlayer) is not { } next)
                    return;

                var step = next.Surgery.Comp.Steps[next.Step];
                hands.TryDrop(SPlayer, checkActionBlocker: false);
                hands.TryForcePickup(SPlayer, step == "SurgeryStepInsertFeature" ? arm : tool, hands.GetActiveHand(SPlayer)!, checkActionBlocker: false);
                Assert.That(surgery.TryDoSurgeryStep(mob, chest, SPlayer, SEntMan.GetComponent<MetaDataComponent>(next.Surgery).EntityPrototype!.ID, step, out var error),
                    $"{what}: {step} {error}");
            });
            await RunTicks(5);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Arm(mob), Is.EqualTo(arm), $"{what} is on");
            Assert.That(SEntMan.GetComponent<BodyPartComponent>(arm).Enabled, $"{what} works");

            var woundable = SEntMan.GetComponent<WoundableComponent>(arm);
            Assert.That(woundable.WoundableSeverity, Is.Not.EqualTo(WoundableSeverity.Severed), what);
            wounds.TryHealWoundsOnWoundable(arm, 200f, out _, woundable, ignoreMultipliers: true, ignoreBlockers: true);
            Assert.That(woundable.WoundableIntegrity, Is.EqualTo(woundable.IntegrityCap), $"{what} can be healed");

            SEntMan.DeleteEntity(tool);
            SEntMan.DeleteEntity(mob);
        });
        await RunTicks(3);
    }
}
