using Content.Shared._Shitmed.Body.Part;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Timing;

namespace Content.Server._Asbestos.Medical;

/// <summary>
/// Getting up with an open surgical incision makes it bleed. Lying down or getting it closed stops that.
/// </summary>
public sealed class OpenIncisionBleedSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedBloodstreamSystem _bloodstream = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly StandingStateSystem _standing = default!;

    /// <summary>
    /// Bleeding per open incision, a full blood level lasts for several minutes with this.
    /// </summary>
    public const float BleedAmount = 2f;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan PopupInterval = TimeSpan.FromSeconds(30);

    private readonly Dictionary<EntityUid, float> _bleeding = new();
    private readonly Dictionary<EntityUid, TimeSpan> _nextPopup = new();
    private TimeSpan _nextUpdate;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + UpdateInterval;
        _bleeding.Clear();

        var query = EntityQueryEnumerator<IncisionOpenComponent, BodyPartComponent>();
        while (query.MoveNext(out _, out _, out var part))
        {
            if (part.Body is { } body
                && part.PartComposition == BodyPartComposition.Organic
                && IsUp(body))
                _bleeding[body] = _bleeding.GetValueOrDefault(body) + BleedAmount;
        }

        foreach (var (body, amount) in _bleeding)
        {
            if (!TryComp<BloodstreamComponent>(body, out var blood))
                continue;

            if (blood.BleedAmountNotFromWounds < amount)
                _bloodstream.TryModifyBleedAmount((body, blood), amount - blood.BleedAmountNotFromWounds);

            if (_nextPopup.GetValueOrDefault(body) > _timing.CurTime)
                continue;

            _nextPopup[body] = _timing.CurTime + PopupInterval;
            _popup.PopupEntity(Loc.GetString("asbestos-open-incision-bleeding"), body, body, PopupType.MediumCaution);
        }

        // forget everyone who isn't bleeding anymore
        foreach (var body in _nextPopup.Keys)
        {
            if (!_bleeding.ContainsKey(body))
                _nextPopup.Remove(body);
        }
    }

    private bool IsUp(EntityUid body)
    {
        return !_mobState.IsDead(body)
            && !_standing.IsDown(body)
            && !(TryComp<BuckleComponent>(body, out var buckle) && buckle.Buckled);
    }
}
