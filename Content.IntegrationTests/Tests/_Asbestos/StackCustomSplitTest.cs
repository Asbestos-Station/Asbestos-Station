using System.Linq;
using Content.Goobstation.Common.Stack;
using Content.Goobstation.Shared.Stacks;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Asbestos;

/// <summary>
/// the custom split verb opens the split window on the stack and the amount actually splits it
/// </summary>
[TestFixture]
public sealed class StackCustomSplitTest
{
    [Test]
    public async Task CustomSplitOpensAndSplits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var map = await pair.CreateTestMap();

        var verbs = entMan.System<SharedVerbSystem>();
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var hands = entMan.System<SharedHandsSystem>();

        EntityUid user = default;
        EntityUid cash = default;

        await server.WaitPost(() =>
        {
            user = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            cash = entMan.SpawnAtPosition("SpaceCash100", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, cash), Is.True);

            var custom = verbs.GetLocalVerbs(cash, user, typeof(AlternativeVerb))
                .Single(v => v.Text == loc.GetString("comp-stack-split-custom"));
            verbs.ExecuteVerb(custom, user, cash, true);

            Assert.That(ui.IsUiOpen(cash, StackCustomSplitUiKey.Key, user), Is.True);
        });

        await server.WaitPost(() =>
        {
            var msg = new StackCustomSplitAmountMessage(30)
            {
                Actor = user,
                UiKey = StackCustomSplitUiKey.Key,
            };
            entMan.EventBus.RaiseLocalEvent(cash, msg);
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StackComponent>(cash).Count, Is.EqualTo(70));
        });

        await pair.CleanReturnAsync();
    }
}
