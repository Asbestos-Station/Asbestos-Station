using Content.Server.Administration.Logs;
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Respawn;
using Content.Shared.Body.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles.Components;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Server._Asbestos.Respawn;

/// <summary>
/// lets players go back to the lobby a while after dying. the wait counts from the last time they stopped being in a
/// living body, so being revived, cloned, borged or taking a ghost role starts it over on the next death
/// </summary>
public sealed class RespawnTimerSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RoleSystem _roles = default!;

    /// <summary>since when each player has been out of a living body this round</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _deadSince = new();
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RespawnRequestEvent>(OnRespawnRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _deadSince.Clear());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;
        _nextCheck = _timing.CurTime + TimeSpan.FromSeconds(1);

        var wait = TimeSpan.FromSeconds(_cfg.GetCVar(AsbestosCVars.RespawnTime));
        if (wait <= TimeSpan.Zero)
            return; // turned off

        foreach (var session in _player.Sessions)
        {
            // in the lobby or just reconnecting. leaving the server doesn't stop the wait
            if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { } uid)
                continue;

            if (IsLiving(uid))
            {
                // alive again, the next death starts a new wait
                _deadSince.Remove(session.UserId);
                continue;
            }

            if (!_deadSince.TryGetValue(session.UserId, out var since))
                _deadSince[session.UserId] = since = _timing.CurTime;

            if (!HasComp<GhostComponent>(uid))
                continue; // still in their dead body, the button is on the ghost

            // observers never played this round, they can go back straight away
            var observer = _mind.TryGetMind(session, out var mindId, out _) && _roles.MindHasRole<ObserverRoleComponent>(mindId);
            var respawnAt = observer ? since : since + wait;

            var timer = EnsureComp<RespawnTimerComponent>(uid);
            if (timer.RespawnAt == respawnAt)
                continue;
            timer.RespawnAt = respawnAt;
            Dirty(uid, timer);
        }
    }

    /// <summary>in a body that counts as being back in the round</summary>
    private bool IsLiving(EntityUid uid)
    {
        // players whose head came off are in their brain. If that's put into something living they move on to that
        if (HasComp<GhostComponent>(uid) || HasComp<BrainComponent>(uid))
            return false;
        return !TryComp<MobStateComponent>(uid, out var mobState) || !_mobState.IsDead(uid, mobState);
    }

    private void OnRespawnRequest(RespawnRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (_cfg.GetCVar(AsbestosCVars.RespawnTime) <= 0
            || session.AttachedEntity is not { } ghost
            || !TryComp<RespawnTimerComponent>(ghost, out var timer)
            || _timing.CurTime < timer.RespawnAt)
            return;

        _deadSince.Remove(session.UserId);
        _adminLog.Add(LogType.Respawn, LogImpact.Low, $"{session} went back to the lobby from {ToPrettyString(ghost)} with the respawn button");
        _ticker.Respawn(session);
    }
}
