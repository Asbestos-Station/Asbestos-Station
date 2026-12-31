#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Asbestos.Medical;
using Content.Shared._Asbestos.Medical;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Consciousness.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Wounds;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Medical.Healing;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Asbestos.Medical;

/// <summary>
/// Pain has to have a reason that the health analyzer shows, and it has to be treatable.
/// </summary>
[TestFixture]
public sealed class PainTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private EntityUid Mob => STarget!.Value;
    private EntityUid Chest => SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(Mob, BodyPartType.Chest).First().Id;
    private FixedPoint2 Pain => SEntMan.GetComponent<ConsciousnessComponent>(Mob).NerveSystem.Comp.Pain;
    private AnalyzerPainReport Report => SEntMan.System<AnalyzerPainSystem>().GetReport(Mob);

    private async Task SetupPatient()
    {
        await AddAtmosphere();
        await AddGravity();
        var table = ToServer(await Spawn("OperatingTable", TargetCoords));
        await SpawnTarget("MobHuman", TargetCoords);
        await Server.WaitPost(() => SEntMan.System<SharedBuckleSystem>().TryBuckle(Mob, SPlayer, table));
        await PlaceInHands("OmnimedTool");
        await Server.WaitPost(() => SUiSys.OpenUi(Mob, SurgeryUIKey.Key, SPlayer));
        await RunSeconds(1.5f);
    }

    private async Task Damage(int amount)
    {
        await Server.WaitPost(() => SEntMan.System<DamageableSystem>().TryChangeDamage(Mob,
            new DamageSpecifier { DamageDict = { ["Blunt"] = amount } },
            true,
            targetPart: TargetBodyPart.Chest,
            canMiss: false));
    }

    private async Task Inject(string reagent, int amount)
    {
        await Server.WaitPost(() => Assert.That(SEntMan.System<SharedBloodstreamSystem>()
            .TryAddToBloodstream(Mob, new Solution(reagent, FixedPoint2.New(amount)))));
    }

    /// <summary>
    /// Cracks a bone and heals all the damage around it.
    /// </summary>
    private async Task CrackBone()
    {
        // hits this small never cause a random trauma
        for (var i = 0; i < 10; i++)
            await Damage(4);

        await Server.WaitPost(() =>
        {
            var chest = Chest;
            var woundable = SEntMan.GetComponent<WoundableComponent>(chest);
            var wound = SEntMan.System<WoundSystem>().GetWoundableWounds(chest).First().Owner;
            var ev = new ApplyTraumaEvent(TraumaSystem.BoneDamage,
                (chest, woundable),
                (wound, SEntMan.GetComponent<TraumaInflicterComponent>(wound)),
                woundable.Bone.ContainedEntities[0],
                45);
            SEntMan.EventBus.RaiseLocalEvent(chest, ref ev);
            SEntMan.System<WoundSystem>().TryHaltAllBleeding(chest);
        });
        await Damage(-100);
        await RunSeconds(5);
    }

    private async Task RunSurgery(string surgery)
    {
        for (var i = 0; i < 25; i++)
        {
            (string Surgery, EntProtoId Step)? next = null;
            await Server.WaitPost(() =>
            {
                Assert.That(SUiSys.TryGetUiState<SurgeryBuiState>(Mob, SurgeryUIKey.Key, out var state), Is.True);
                if (!state!.Choices[SEntMan.GetNetEntity(Chest)].Contains(surgery))
                    return;

                var sys = SEntMan.System<SharedSurgerySystem>();
                if (sys.GetNextStep(Mob, Chest, sys.GetSingleton(surgery)!.Value, SPlayer) is { } step)
                    next = (SEntMan.GetComponent<MetaDataComponent>(step.Surgery).EntityPrototype!.ID, step.Surgery.Comp.Steps[step.Step]);
            });

            if (next is not { } n)
                return;

            await SendBui(SurgeryUIKey.Key, new SurgeryStepChosenBuiMsg(SEntMan.GetNetEntity(Chest), n.Surgery, n.Step, false));
            for (var j = 0; j < 200 && ActiveDoAfters.Any(); j++)
                await RunTicks(10);

            await RunSeconds(1.5f);
        }

        Assert.Fail($"{surgery} never finished");
    }

    private bool HasCause(AnalyzerPainCause cause) => Report.Parts.Any(x => x.Causes.Contains(cause));

    private WoundableSeverity ChestOnDoll()
    {
        var doll = SEntMan.System<WoundSystem>().GetDamageableStatesOnBody(Mob);
        SEntMan.System<AnalyzerPainSystem>().UpdateDoll(Mob, Report, doll);
        return doll[TargetBodyPart.Chest];
    }

    [Test]
    public async Task FracturePainIsShownAndEnds()
    {
        await SetupPatient();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Report.Parts, Is.Empty, "a healthy patient has nothing to show");
            Assert.That(ChestOnDoll(), Is.EqualTo(WoundableSeverity.Healthy));
        });

        await CrackBone();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DamageableComponent>(Mob).TotalDamage, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(Pain, Is.GreaterThan(FixedPoint2.New(20)));
            Assert.That(HasCause(AnalyzerPainCause.Fracture), "the analyzer knows about the fracture");
            Assert.That(HasCause(AnalyzerPainCause.HeldOpenWound), "the analyzer explains the wound without damage");
            Assert.That(ChestOnDoll(), Is.Not.EqualTo(WoundableSeverity.Healthy), "the doll of the analyzer is colored");

            // bruise packs can't close that wound, they used to be wasted on it
            var pack = SEntMan.SpawnEntity("Brutepack", SEntMan.GetCoordinates(TargetCoords));
            var healing = SEntMan.GetComponent<HealingComponent>(pack);
            Assert.That(SEntMan.System<HealingSystem>().IsBodyDamaged((Mob, SEntMan.GetComponent<BodyComponent>(Mob)), null, healing, Chest), Is.False);
        });

        await RunSurgery("SurgeryMendBones");
        await RunSeconds(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HasCause(AnalyzerPainCause.Fracture), Is.False, "the fracture pain ends with the fracture");
            Assert.That(HasCause(AnalyzerPainCause.MendedBone), "the bone is still sore");
            Assert.That(Report.Parts.Any(x => x.OpenIncision), "the analyzer shows the open incision");
        });

        await RunSurgery("SurgeryCloseIncisionChest");
        await Damage(-100);
        await RunSeconds(60);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Report.Parts.Any(x => x.OpenIncision), Is.False);
            var nerves = SEntMan.GetComponent<ConsciousnessComponent>(Mob).NerveSystem.Comp;
            var pain = nerves.Modifiers[(Chest, BoneRecoveryComponent.PainIdentifier)].Change;
            Assert.That(pain, Is.GreaterThan(FixedPoint2.New(5)).And.LessThan(FixedPoint2.New(17)), "the pain fades");
        });

        await RunSeconds(270);
        await Server.WaitAssertion(() => Assert.That(HasCause(AnalyzerPainCause.MendedBone), Is.False, "the pain is over"));
    }

    [Test]
    [TestCase("Tramadol", true)]
    [TestCase("Morphine", true)]
    [TestCase("Ibuprofen", false)]
    public async Task PainkillersWork(string reagent, bool strong)
    {
        await SetupPatient();
        await CrackBone();
        await Inject(reagent, 10);
        await RunSeconds(20);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Pain, strong ? Is.EqualTo(FixedPoint2.Zero) : Is.GreaterThan(FixedPoint2.New(20)));
            Assert.That(Report.PainkillersLeft, Is.Not.Null);
            Assert.That(Report.StrongPainkillers, Is.EqualTo(strong));
            Assert.That(HasCause(AnalyzerPainCause.Fracture), "painkillers don't hide the cause");
        });

        await RunSeconds(240);
        await Server.WaitAssertion(() => Assert.That(Report.PainkillersLeft, Is.Not.Null, "10u last for about five minutes"));
        await RunSeconds(70);
        await Server.WaitAssertion(() => Assert.That(Report.PainkillersLeft, Is.Null));
    }

    [Test]
    public async Task ChemicalsDontColorTheDollForever()
    {
        await SetupPatient();
        await Inject("Siderlac", 5);
        await RunSeconds(60);
        await Server.WaitAssertion(() =>
        {
            var status = SEntMan.GetComponent<TargetingComponent>(Mob).BodyStatus;
            Assert.That(status.Values, Has.All.EqualTo(WoundableSeverity.Healthy));
        });
    }
}
