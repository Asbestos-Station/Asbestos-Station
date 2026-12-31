using Content.Shared._Asbestos.Medical;
using Content.Shared._Shitmed.Medical.Surgery.Consciousness.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Pain;
using Content.Shared._Shitmed.Medical.Surgery.Pain.Systems;
using Content.Shared.Body.Part;
using Robust.Shared.Timing;

namespace Content.Server._Asbestos.Medical;

/// <summary>
/// Lets the pain of mended bones fade.
/// </summary>
public sealed class BoneRecoverySystem : EntitySystem
{
    [Dependency] private readonly ConsciousnessSystem _consciousness = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly PainSystem _pain = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(10);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<BoneRecoveryComponent, BodyPartComponent>();
        while (query.MoveNext(out var uid, out var recovery, out var part))
        {
            if (_timing.CurTime < recovery.NextUpdate)
                continue;

            recovery.NextUpdate = _timing.CurTime + UpdateInterval;

            var left = recovery.EndsAt - _timing.CurTime;
            var hasNerves = _consciousness.TryGetNerveSystem(part.Body ?? EntityUid.Invalid, out var nerves);
            // the modifier is gone when something else healed all pain, don't bring it back then
            var reset = hasNerves && recovery.Started
                && !_pain.TryGetPainModifier(nerves!.Value.Owner, uid, BoneRecoveryComponent.PainIdentifier, out _, nerves.Value.Comp);
            if (left <= TimeSpan.Zero || !hasNerves || reset)
            {
                if (hasNerves)
                    _pain.TryRemovePainModifier(nerves!.Value.Owner, uid, BoneRecoveryComponent.PainIdentifier, nerves.Value.Comp);

                RemCompDeferred(uid, recovery);
                continue;
            }

            recovery.Started = true;
            _pain.TryAddPainModifier(nerves!.Value.Owner,
                uid,
                BoneRecoveryComponent.PainIdentifier,
                recovery.StartPain * (left / recovery.Duration),
                PainDamageTypes.TraumaticPain,
                nerves.Value.Comp,
                left);
        }
    }
}
