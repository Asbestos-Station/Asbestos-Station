using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Respawn;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Asbestos;

/// <summary>
/// a dead player gets a respawn button after the wait, coming back to life restarts the wait, and the button sends
/// them to the lobby
/// </summary>
[TestFixture]
public sealed class RespawnTimerTest
{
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
