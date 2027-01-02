using System.Linq;
using Content.Server.Body.Systems;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Respawn;
using Content.Shared.Body.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Asbestos;

/// <summary>
/// a dead player gets a respawn button after the wait, coming back to life restarts the wait, and the button sends
/// them to the lobby
/// </summary>
[TestFixture]
public sealed class RespawnTimerTest
{
    /// <summary>neither leaving the server nor going back into what's left of the body makes a dead player wait again</summary>
    [Test]
    [TestCase(false)]
    [TestCase(true)]
    public async Task StillDead(bool brain)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = false, Connected = true, InLobby = true });
        var (server, client) = pair;
        var entMan = server.EntMan;
        var ticker = entMan.System<GameTicker>();
        var minds = entMan.System<MindSystem>();
        var ghosts = entMan.System<GhostSystem>();

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(AsbestosCVars.RespawnTime, 600f);
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await pair.RunTicksSync(30);
        var user = pair.Player!.UserId;
        var body = pair.Player!.AttachedEntity!.Value;

        async Task<TimeSpan> Ghost()
        {
            await server.WaitPost(() =>
            {
                minds.TryGetMind(user, out var mindId, out _);
                ghosts.OnGhostAttempt(mindId!.Value, canReturnGlobal: true, forced: true);
            });
            await pair.RunSeconds(3);
            var ghost = pair.Player!.AttachedEntity!.Value;
            Assert.That(entMan.HasComponent<GhostComponent>(ghost), "the player is a ghost");
            return entMan.GetComponent<RespawnTimerComponent>(ghost).RespawnAt;
        }

        await server.WaitPost(() => entMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead));
        await pair.RunSeconds(2);
        var respawnAt = await Ghost();

        if (brain)
        {
            await server.WaitAssertion(() =>
            {
                var organ = entMan.System<BodySystem>().GetBodyOrganEntityComps<BrainComponent>(body).Single();
                Assert.That(entMan.System<BodySystem>().RemoveOrgan(organ, organ.Comp2));
                minds.TryGetMind(user, out var mindId, out var mind);
                minds.UnVisit(mindId!.Value, mind); // like the return to body button
                Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(organ.Owner), "the player is in their brain");
            });
        }
        else
        {
            var name = pair.Player!.Name;
            var cNet = client.ResolveDependency<IClientNetManager>();
            await client.WaitPost(() => cNet.ClientDisconnect("test"));
            await pair.RunTicksSync(10);
            Assert.That(server.PlayerMan.Sessions, Is.Empty);
            client.SetConnectTarget(server);
            await client.WaitPost(() => cNet.ClientConnect(null!, 0, name));
            for (var i = 0; i < 15; i++) // slow, like a real one
            {
                await client.WaitRunTicks(1);
                await server.WaitRunTicks(40);
            }
            await pair.RunTicksSync(30);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(body), "the player is back in their dead body");
        }
        await pair.RunSeconds(3);

        Assert.That(await Ghost(), Is.EqualTo(respawnAt), "the wait went on");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RespawnAfterWait()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = false, Connected = true, InLobby = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var ticker = entMan.System<GameTicker>();
        var mobState = entMan.System<MobStateSystem>();
        var minds = entMan.System<MindSystem>();

        await server.WaitPost(() =>
        {
            cfg.SetCVar(AsbestosCVars.RespawnTime, 60f);
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await pair.RunTicksSync(30);
        var session = pair.Player!;
        var body = session.AttachedEntity!.Value;

        async Task<EntityUid> DieAndGhost()
        {
            await server.WaitPost(() =>
            {
                mobState.ChangeMobState(body, MobState.Dead);
                minds.TryGetMind(session, out var mindId, out _);
                entMan.System<GhostSystem>().OnGhostAttempt(mindId, canReturnGlobal: true, forced: true);
            });
            await pair.RunSeconds(2);
            var ghost = session.AttachedEntity!.Value;
            Assert.That(entMan.HasComponent<GhostComponent>(ghost), "the player is a ghost");
            return ghost;
        }

        TimeSpan RespawnAt(EntityUid ghost) => entMan.GetComponent<RespawnTimerComponent>(ghost).RespawnAt;

        // first death: the button waits a minute and an early press does nothing
        var ghost = await DieAndGhost();
        var first = RespawnAt(ghost);
        Assert.That(first - timing.CurTime, Is.GreaterThan(TimeSpan.FromSeconds(50)));
        await pair.Client.WaitPost(() => pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(new RespawnRequestEvent()));
        await pair.RunSeconds(1);
        Assert.That(session.AttachedEntity, Is.EqualTo(ghost), "too early, still a ghost");

        // back in a living body, then dead again: the wait starts over
        await server.WaitPost(() =>
        {
            mobState.ChangeMobState(body, MobState.Alive);
            minds.TryGetMind(session, out var mindId, out var mind);
            minds.UnVisit(mindId, mind); // like the return to body button
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(body), "back in the body");
            Assert.That(mobState.IsAlive(body), "the body is alive");
        });
        ghost = await DieAndGhost();
        Assert.That(RespawnAt(ghost), Is.GreaterThan(first + TimeSpan.FromSeconds(4)), "coming back reset the timer");

        // a short wait runs out and the button sends the player to the lobby
        await server.WaitPost(() => cfg.SetCVar(AsbestosCVars.RespawnTime, 1f));
        await pair.RunSeconds(3);
        await pair.Client.WaitPost(() => pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(new RespawnRequestEvent()));
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.PlayerGameStatuses[session.UserId], Is.Not.EqualTo(PlayerGameStatus.JoinedGame), "back in the lobby");
            Assert.That(session.AttachedEntity, Is.Not.EqualTo(ghost));
        });

        await pair.CleanReturnAsync();
    }
}
