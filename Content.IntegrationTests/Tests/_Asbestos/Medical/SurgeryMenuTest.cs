#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._Shitmed.Choice.UI;
using Content.Client._Shitmed.Medical.Surgery;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Asbestos.Medical;

/// <summary>
/// Aghosts have no body of their own, they only got empty buttons for the steps of a surgery
/// </summary>
[TestFixture]
public sealed class SurgeryMenuTest : InteractionTest
{
    protected override string PlayerPrototype => "AdminObserver";

    [Test]
    public async Task AghostCanUseTheMenu()
    {
        await AddAtmosphere();
        await AddGravity();
        var table = await Spawn("OperatingTable", TargetCoords);
        await SpawnTarget("MobHuman", TargetCoords);
        await Server.WaitPost(() => SEntMan.System<SharedBuckleSystem>().TryBuckle(STarget!.Value, SPlayer, ToServer(table)));
        await PlaceInHands("OmnimedTool");
        await Server.WaitPost(() => SUiSys.OpenUi(STarget!.Value, SurgeryUIKey.Key, SPlayer));
        await RunSeconds(1.5f);

        var chest = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(STarget!.Value, BodyPartType.Chest).First().Id;
        var window = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<SurgeryWindow>().Single();

        await Press(window.Parts, SEntMan.GetComponent<MetaDataComponent>(chest).EntityName);
        await Press(window.Surgeries, "Remove Heart");
        Assert.That(Names(window.Steps), Is.All.Not.Empty);
        Assert.That(window.Steps.Children.OfType<SurgeryStepButton>().Select(x => x.Button.Disabled), Is.All.True, "the ribcage is still closed");

        // back to the first surgery, its first step can be done
        await ClickControl(window.Steps.Children.OfType<ChoiceControl>().First().Button);
        await ClickControl(window.Steps.Children.OfType<ChoiceControl>().First().Button);
        await RunTicks(10);
        var steps = window.Steps.Children.OfType<SurgeryStepButton>().ToList();
        Assert.That(Names(window.Steps), Is.All.Not.Empty);
        Assert.That(steps[0].Button.Disabled, Is.False);
        await ClickControl(steps[0].Button);
        await RunSeconds(3);
        Assert.That(SEntMan.HasComponent<IncisionOpenComponent>(chest), "the step was done");

        steps = window.Steps.Children.OfType<SurgeryStepButton>().ToList();
        Assert.That(steps[0].Button.Disabled, "and the menu shows it");
        Assert.That(steps[1].Button.Disabled, Is.False, "the next one is ready");
    }

    private static List<string> Names(Control list)
    {
        return list.Children.OfType<ChoiceControl>().Select(x => x.NameLabel.GetMessage() ?? "").ToList();
    }

    private async Task Press(Control list, string name)
    {
        await ClickControl(list.Children.OfType<ChoiceControl>().Single(x => x.NameLabel.GetMessage() == name).Button);
        await RunTicks(10);
    }
}
