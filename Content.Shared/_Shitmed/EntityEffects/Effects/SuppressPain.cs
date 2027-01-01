using Content.Shared.FixedPoint;
using Content.Shared._Shitmed.Medical.Surgery.Consciousness.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Pain; // Asbestos
using Content.Shared._Shitmed.Medical.Surgery.Pain.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing; // Asbestos

namespace Content.Shared._Shitmed.EntityEffects.Effects;

// Todo this is half-baked yoinkage from Trauma actually fix this I just don't have the time rn.
public sealed partial class SuppressPain : EntityEffectBase<SuppressPain>
{
    [DataField(required: true)]
    public FixedPoint2 Amount = default!;

    [DataField(required: true)]
    public TimeSpan Time = default!;

    [DataField]
    public string ModifierIdentifier = "PainSuppressant";

    // <Asbestos>
    /// <summary>
    /// Extra time every metabolized tick adds, so that a bigger dose lasts longer.
    /// </summary>
    [DataField]
    public TimeSpan Extend = TimeSpan.Zero;

    /// <summary>
    /// Strong painkillers also work on fractures and surgery, not just on wounds.
    /// </summary>
    [DataField]
    public bool Strong;
    // </Asbestos>

    /// <summary>
    /// The body part to change the pain for.
    /// </summary>
    [DataField]
    public string OrganCategory = "Chest";

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString(Strong ? "asbestos-effect-guidebook-suppress-pain-strong" : "reagent-effect-guidebook-suppress-pain"); // Asbestos - strong
}

public sealed class SuppressPainEffectSystem : EntityEffectSystem<BodyComponent, SuppressPain>
{
    [Dependency] private readonly ConsciousnessSystem _consciousness = default!;
    [Dependency] private readonly PainSystem _pain = default!;
    [Dependency] private readonly SharedBodySystem _body = default!;
    [Dependency] private readonly IGameTiming _timing = default!; // Asbestos

    protected override void Effect(Entity<BodyComponent> ent, ref EntityEffectEvent<SuppressPain> args)
    {
        var scale = FixedPoint2.New(args.Scale);

        if (!_consciousness.TryGetNerveSystem(ent, out var nerveSys))
            return;

        var effect = args.Effect;

        EntityUid? organ = null;
        foreach (var (id, part) in _body.GetBodyChildren(ent.Owner, ent.Comp))
        {
            if (part.PartType.ToString().Equals(effect.OrganCategory, StringComparison.OrdinalIgnoreCase))
            {
                organ = id;
                break;
            }
        }

        if (organ is not { } foundOrgan)
            return;

        var nerves = nerveSys.Value;
        var ident = effect.ModifierIdentifier;
        var amount = effect.Amount * scale;
        // <Asbestos>
        var extend = effect.Extend * args.Scale;
        Suppress(nerves, foundOrgan, ident, amount, effect.Time, extend, PainDamageTypes.WoundPain);
        if (effect.Strong)
            Suppress(nerves, foundOrgan, ident + "Strong", amount, effect.Time, extend, PainDamageTypes.TraumaticPain);
        // </Asbestos>
    }

    // Asbestos
    private void Suppress(EntityUid nerves, EntityUid part, string ident, FixedPoint2 amount, TimeSpan time, TimeSpan extend, PainDamageTypes type)
    {
        if (!_pain.TryGetPainModifier(nerves, part, ident, out var modifier))
        {
            _pain.TryAddPainModifier(nerves, part, ident, -amount, type, time: time + extend);
            return;
        }

        if (modifier.Value.Time - _timing.CurTime is { } left && left > time)
            time = left;

        _pain.TryChangePainModifier(nerves, part, ident, modifier.Value.Change - amount, time: time + extend);
    }
}
