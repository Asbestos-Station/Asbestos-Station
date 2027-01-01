#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server.PlayerListener;
using Content.Server.Chat.Systems;
using Content.Server.Mind;
using Content.Shared._Asbestos.CCVar;
using Content.Shared.Chat;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Asbestos;

/// <summary>
/// The dorm notifier only reports members of command who really spend time with someone.
/// </summary>
[TestFixture]
public sealed class DormNotifierTest
{
    [Test]
    [TestCase("ChiefMedicalOfficer", "Passenger", true, true, true)]
    [TestCase("Passenger", "Captain", true, true, true)]
    [TestCase("MedicalDoctor", "Passenger", true, true, false, TestName = "NoCommand")]
    [TestCase("ChiefMedicalOfficer", "Passenger", false, true, false, TestName = "OnlyOneUsedSubtle")]
    [TestCase("ChiefMedicalOfficer", "Passenger", true, false, false, TestName = "OneLeft")]
    [TestCase("ChiefMedicalOfficer", "Passenger", false, true, true, false, TestName = "SettingOff")]
    public async Task OnlyReportsCommand(string firstJob, string secondJob, bool bothSubtle, bool stays, bool reported, bool needBoth = true)
    {
        // dirty: the player doesn't get their own body back, the next test must not reuse this server as it is
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Fresh = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var dummy = await server.AddDummySession();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(GoobCVars.DormNotifierPresenceTimeout, 20);
            server.CfgMan.SetCVar(GoobCVars.DormNotifierPresenceTimeoutNude, 20);
            server.CfgMan.SetCVar(AsbestosCCVars.DormNotifierBothSubtle, needBoth);
        });

        EntityUid first = default, second = default;
        await server.WaitPost(() =>
        {
            // north of the beacon
            entMan.SpawnEntity("DefaultStationBeaconPowerBank", map.GridCoords.Offset(new System.Numerics.Vector2(0, -12)));
            first = Spawn(pair.Player!, firstJob);
            second = Spawn(dummy, secondJob);
        });
        await pair.RunSeconds(2);

        await server.WaitPost(() =>
        {
            Subtle(first);
            if (bothSubtle)
                Subtle(second);
        });
        await pair.RunSeconds(5);

        var notifier = entMan.System<DormNotifier>();
        await server.WaitAssertion(() => Assert.That(notifier.Condemned, Is.Empty, "it takes some time"));

        if (!stays)
            await server.WaitPost(() => entMan.System<SharedTransformSystem>().SetCoordinates(second, map.GridCoords.Offset(new System.Numerics.Vector2(20, 0))));

        await pair.RunSeconds(30);
        await server.WaitAssertion(() => Assert.That(notifier.Condemned, reported
            ? Is.EquivalentTo(new[] { first, second })
            : Is.Empty));

        if (reported)
        {
            await pair.Client.WaitAssertion(() =>
            {
                var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
                Assert.That(chat.History.Select(x => x.Msg.Message), Has.Some.Contains("activity detected north of SMES at (0, 0), "));
            });
        }

        await pair.CleanReturnAsync();
        return;

        EntityUid Spawn(ICommonSession session, string job)
        {
            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var minds = entMan.System<MindSystem>();
            var mind = minds.CreateMind(session.UserId);
            minds.TransferTo(mind, mob);
            entMan.System<SharedRoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: job);
            server.PlayerMan.SetAttachedEntity(session, mob, true);
            return mob;
        }

        void Subtle(EntityUid uid)
        {
            entMan.System<ChatSystem>().TrySendInGameICMessage(uid, "waves", InGameICChatType.Subtle, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        }
    }
}
