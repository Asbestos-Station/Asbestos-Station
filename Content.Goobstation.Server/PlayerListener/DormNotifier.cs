// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common.CCVar;
using Content.Server._Asbestos.Chat;
using Content.Server.Afk;
using Content.Server.Chat.Systems;
using Content.Server.Pinpointer;
using Content.Shared._Asbestos.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Localizations;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Server.Containers;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server.PlayerListener;

/// <summary>
///     Notifies everyone if a member of command spends too much time alone with someone.
///     Starts to watch two players when one of them uses the subtle channel next to the other. Triggers if:
///     1. Both are humanoid players who are not dead, crit, AFK or disconnected
///     2. At least one of them has a command job
///     3. Both stay close to each other and to where it started for the whole time
///     4. Both used the subtle channel towards each other in that time, see <see cref="AsbestosCCVars.DormNotifierBothSubtle"/>
/// </summary>
/// <remarks>
///     Fires faster if at least one of them has nothing in their jumpsuit slot.
///     This is called "expedited" here.
///     Asbestos - rewritten: used to need markers on the map, and caught everyone who walked past one at the same time.
/// </remarks>
public sealed partial class DormNotifier : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private TransformSystem _transform = default!;

    private static readonly ProtoId<DepartmentPrototype> Command = "Command";

    /// <summary>
    /// How far they can be from each other, and from where it started.
    /// </summary>
    public const float Range = 5f;

    /// <summary>
    /// How long they can be out of range without starting over.
    /// </summary>
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(10);

    private bool _enabled;
    private bool _bothSubtle;
    private int _frequency = 10;
    private TimeSpan _timeout;
    private TimeSpan _timeoutExpedited;

    private int _clock;

    /// <summary>
    /// Everyone who is being watched, by the member of command and the other player.
    /// </summary>
    private readonly Dictionary<(EntityUid Boss, EntityUid Other), Watch> _watched = new();

    /// <summary>
    /// Everyone who was announced already, they are left alone for the rest of the round.
    /// </summary>
    private readonly HashSet<EntityUid> _condemned = new();

    public IReadOnlySet<EntityUid> Condemned => _condemned;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, GoobCVars.DormNotifier, value => _enabled = value, true);
        Subs.CVar(_cfg, GoobCVars.DormNotifierFrequency, value => _frequency = value, true);
        Subs.CVar(_cfg, GoobCVars.DormNotifierPresenceTimeout, value => _timeout = TimeSpan.FromSeconds(value), true);
        Subs.CVar(_cfg, GoobCVars.DormNotifierPresenceTimeoutNude, value => _timeoutExpedited = TimeSpan.FromSeconds(value), true);
        Subs.CVar(_cfg, AsbestosCCVars.DormNotifierBothSubtle, value => _bothSubtle = value, true);

        SubscribeLocalEvent<SubtleSentEvent>(OnSubtle);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestartCleanup);
    }

    private void OnSubtle(ref SubtleSentEvent args)
    {
        if (!_enabled || !IsActivePlayer(args.Source))
            return;

        // an answer to someone who is being watched already, or the start with the other one going first
        foreach (var listener in args.Listeners)
        {
            if (TryWatch(listener, args.Source) is { } watch)
                watch.OtherSubtle = true;
        }

        if (!IsCommand(args.Source))
            return;

        foreach (var other in _lookup.GetEntitiesInRange<HumanoidAppearanceComponent>(Transform(args.Source).Coordinates, Range))
        {
            if (TryWatch(args.Source, other) is { } watch)
                watch.BossSubtle |= args.Listeners.Contains(other);
        }
    }

    /// <summary>
    /// Starts to watch two players, or returns the watch that is running already.
    /// </summary>
    private Watch? TryWatch(EntityUid boss, EntityUid other)
    {
        if (_watched.TryGetValue((boss, other), out var watch))
            return watch;

        if (boss == other
            || _condemned.Contains(boss)
            || _condemned.Contains(other)
            || !IsActivePlayer(boss)
            || !IsActivePlayer(other)
            || !IsCommand(boss))
            return null;

        watch = new Watch(Transform(boss).Coordinates, _timing.CurTime);
        _watched.Add((boss, other), watch);
        return watch;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_watched.Count == 0 || _clock++ < _frequency)
            return;

        _clock = 0;

        if (!_enabled)
        {
            _watched.Clear();
            return;
        }

        foreach (var ((boss, other), watch) in _watched)
        {
            // false as soon as there is nothing left to watch
            if (!UpdateWatch(boss, other, watch))
                _watched.Remove((boss, other));
        }
    }

    private bool UpdateWatch(EntityUid boss, EntityUid other, Watch watch)
    {
        if (_condemned.Contains(boss) || _condemned.Contains(other) || !IsActivePlayer(boss) || !IsActivePlayer(other))
            return false;

        var inRange = InRange(boss, Transform(other).Coordinates) && InRange(boss, watch.Start);
        if (inRange)
            watch.LastInRange = _timing.CurTime;
        else
            return _timing.CurTime - watch.LastInRange <= Grace;

        var time = _timing.CurTime - watch.StartTime;
        var expedited = IsNude(boss) || IsNude(other);
        if (time >= (expedited ? _timeoutExpedited : _timeout) && (!_bothSubtle || watch.BossSubtle && watch.OtherSubtle))
        {
            Notify(boss, other, expedited);
            return false;
        }

        // the next subtle message starts over
        return time < _timeout;
    }

    private void OnRestartCleanup(RoundRestartCleanupEvent args)
    {
        _watched.Clear();
        _condemned.Clear();
    }

    private bool InRange(EntityUid uid, EntityCoordinates coordinates)
    {
        return _transform.InRange(Transform(uid).Coordinates, coordinates, Range);
    }

    private bool IsActivePlayer(EntityUid uid)
    {
        // Disconnected is checked by having ActorComponent present, an entity loses it if the owner disconnects or changes entity.
        return HasComp<HumanoidAppearanceComponent>(uid)
            && TryComp<ActorComponent>(uid, out var actor)
            && !_mobState.IsIncapacitated(uid)
            && !_afk.IsAfk(actor.PlayerSession);
    }

    private bool IsCommand(EntityUid uid)
    {
        return _mind.TryGetMind(uid, out var mind, out _)
            && _jobs.MindTryGetJobId(mind, out var job)
            && job != null
            && _jobs.TryGetAllDepartments(job.Value, out var departments)
            && departments.Any(x => x.ID == Command);
    }

    private bool IsNude(EntityUid uid)
    {
        // No jumpsuit slot we dont care
        return _container.TryGetContainer(uid, "jumpsuit", out var slot) && slot.Count == 0;
    }

    private void Notify(EntityUid boss, EntityUid other, bool expedited)
    {
        _condemned.Add(boss);
        _condemned.Add(other);

        var pos = _transform.GetMapCoordinates(boss);
        var location = GetLocation(pos);
        // the same numbers as on a handheld GPS
        var coords = $"({(int) pos.X}, {(int) pos.Y})";

        var message = expedited
            ? Loc.GetString("dorm-condemned-expedited",
                ("location", location),
                ("coords", coords),
                ("sinners", $"{Name(boss)}, {Name(other)}"))
            : Loc.GetString("dorm-condemned", ("location", location), ("coords", coords));

        _chat.DispatchGlobalAnnouncement(message, colorOverride: Color.Red);
    }

    /// <summary>
    /// Like <see cref="NavMapSystem.GetNearestBeaconString(MapCoordinates, bool)"/>, but that one leaves out the direction of anything close.
    /// </summary>
    private string GetLocation(MapCoordinates pos)
    {
        if (!_navMap.TryGetNearestBeacon(pos, out var beacon, out var beaconPos))
            return Loc.GetString("nav-beacon-pos-no-beacons");

        var offset = pos.Position - beaconPos.Value.Position;
        if (offset.Length() < 1.5f)
            return Loc.GetString("dorm-location-at", ("beacon", beacon.Value.Comp.Text!));

        // north of the station, not of the map
        var gridRotation = Transform(beacon.Value).GridUid is { } grid ? _transform.GetWorldRotation(grid) : Angle.Zero;
        var direction = (offset.ToWorldAngle() - gridRotation).GetDir();
        return Loc.GetString("dorm-location",
            ("direction", ContentLocalizationManager.FormatDirection(direction).ToLowerInvariant()),
            ("beacon", beacon.Value.Comp.Text!));
    }

    private sealed class Watch(EntityCoordinates start, TimeSpan startTime)
    {
        public readonly EntityCoordinates Start = start;
        public readonly TimeSpan StartTime = startTime;
        public TimeSpan LastInRange = startTime;
        public bool BossSubtle;
        public bool OtherSubtle;
    }
}
