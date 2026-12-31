using Content.Server._NF.Bank;
using Content.Server.Administration.Logs;
using Content.Server.Afk;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Economy;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Asbestos.Economy;

/// <summary>
/// pays station crew a wage in marks for the time they actually work: alive, connected and not away from keyboard
/// everyone has their own clock, so joining right before a payday earns nothing extra
/// </summary>
public sealed class MarksPayrollSystem : EntitySystem
{
    [Dependency] private readonly IAdminLogManager _adminLog = default!;
    [Dependency] private readonly IAfkManager _afk = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly BankSystem _bank = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly MercAccountSystem _merc = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly SharedJobSystem _jobs = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;

    public static readonly ProtoId<MarksPayrollPrototype> Payroll = "Station";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    private bool _enabled;
    private float _multiplier;
    private TimeSpan _payInterval;
    private TimeSpan _nextCheck;

    /// <summary>time worked since the last wage, by mind: it follows a clone and does not follow a ghost role</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _worked = new();

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, AsbestosCVars.PayrollEnabled, v => _enabled = v, true);
        Subs.CVar(_cfg, AsbestosCVars.PayrollMultiplier, v => _multiplier = Math.Max(0f, v), true);
        Subs.CVar(_cfg, AsbestosCVars.PayrollInterval, v => _payInterval = TimeSpan.FromSeconds(Math.Max(60f, v)), true);

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _worked.Clear());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_enabled || _timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckInterval;
        if (_ticker.RunLevel != GameRunLevel.InRound)
            return;

        var query = EntityQueryEnumerator<ActorComponent, MercAccountComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out var actor, out _, out var mobState))
        {
            if (_mobState.IsDead(uid, mobState) || _afk.IsAfk(actor.PlayerSession))
                continue;

            if (!_mind.TryGetMind(uid, out var mindId, out _)
                || !_jobs.MindTryGetJobId(mindId, out var job)
                || job is not { } jobId)
                continue;

            var wage = GetWage(jobId);
            if (wage <= 0)
                continue;

            AddWork(uid, mindId, jobId, wage, CheckInterval);
        }
    }

    /// <summary>marks a job earns per payday, 0 if it is unpaid</summary>
    public int GetWage(ProtoId<JobPrototype> job)
    {
        if (!_proto.TryIndex(Payroll, out var payroll) || !payroll.Wages.TryGetValue(job, out var wage))
            return 0;

        return (int) MathF.Floor(wage * _multiplier);
    }

    private void AddWork(EntityUid uid, EntityUid mindId, ProtoId<JobPrototype> job, int wage, TimeSpan time)
    {
        var worked = _worked.GetValueOrDefault(mindId) + time;
        if (worked < _payInterval)
        {
            _worked[mindId] = worked;
            return;
        }

        // keep the time if the account is not loaded yet, so the wage is paid as soon as it is
        if (!_merc.TryGetProfileId(uid, out var profileId) || !_bank.TryBankDeposit(uid, wage))
        {
            _worked[mindId] = _payInterval;
            return;
        }

        _worked[mindId] = TimeSpan.Zero;

        var ev = new MarksWagePaidEvent(profileId, wage);
        RaiseLocalEvent(ref ev);

        _popup.PopupEntity(Loc.GetString("asbestos-payroll-paid", ("amount", MercCurrency.Format(wage))), uid, uid);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(uid):player} was paid {wage} marks for working as {job}");
    }
}

/// <summary>raised after a wage was paid into a merc account</summary>
[ByRefEvent]
public readonly record struct MarksWagePaidEvent(int ProfileId, int Amount);
