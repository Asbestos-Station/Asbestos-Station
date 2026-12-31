using Content.Shared._Asbestos.Medical;
using Content.Shared._Shitmed.Medical.Surgery.Pain;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;

namespace Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;

public partial class TraumaSystem
{
    public const string BonePainIdentifier = "BoneDamage";

    /// <summary>
    /// Pain of a completely broken bone.
    /// </summary>
    private static readonly FixedPoint2 MaxBonePain = 43;

    /// <summary>
    /// A fracture hurts as much as the bone is damaged.
    /// </summary>
    private void UpdateBonePain(EntityUid part, FixedPoint2 integrity, FixedPoint2 cap)
    {
        if (_net.IsClient)
            return;

        // surgery needs the trauma, without one there would be no way to get rid of the pain
        if (integrity >= cap || !HasWoundableTrauma(part, BoneDamage))
        {
            RemoveBonePain(part);
            return;
        }

        if (!TryComp<BodyPartComponent>(part, out var bodyPart)
            || bodyPart.Body is not { } body
            || !_consciousness.TryGetNerveSystem(body, out var nerves))
            return;

        _pain.TryAddPainModifier(nerves.Value.Owner,
            part,
            BonePainIdentifier,
            (cap - integrity) / cap * MaxBonePain,
            PainDamageTypes.TraumaticPain,
            nerves.Value.Comp);
    }

    private void RemoveBonePain(EntityUid part)
    {
        if (_net.IsServer
            && TryComp<BodyPartComponent>(part, out var bodyPart)
            && bodyPart.Body is { } body
            && _consciousness.TryGetNerveSystem(body, out var nerves))
            _pain.TryRemovePainModifier(nerves.Value.Owner, part, BonePainIdentifier, nerves.Value.Comp);
    }

    /// <summary>
    /// Leaves a mended bone sore, see <see cref="BoneRecoveryComponent"/>.
    /// </summary>
    public void StartBoneRecovery(EntityUid part)
    {
        if (_net.IsClient)
            return;

        var recovery = EnsureComp<BoneRecoveryComponent>(part);
        recovery.EndsAt = _timing.CurTime + recovery.Duration;
        recovery.NextUpdate = TimeSpan.Zero;
        recovery.Started = false;
    }
}
