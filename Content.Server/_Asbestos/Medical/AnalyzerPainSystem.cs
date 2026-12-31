using System.Linq;
using Content.Shared._Asbestos.Medical;
using Content.Shared._Shitmed.Medical.Surgery.Consciousness.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Pain.Components;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Wounds;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Robust.Shared.Timing;

namespace Content.Server._Asbestos.Medical;

/// <summary>
/// Collects what a patient feels, so that the health analyzer and the patient don't tell different stories.
/// </summary>
public sealed class AnalyzerPainSystem : EntitySystem
{
    [Dependency] private readonly ConsciousnessSystem _consciousness = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedBodySystem _body = default!;
    [Dependency] private readonly WoundSystem _wounds = default!;

    /// <summary>
    /// Pain below this isn't worth a line.
    /// </summary>
    private static readonly FixedPoint2 MinPain = 1;

    /// <summary>
    /// Wounds already show up as damage, only mention them when they really hurt.
    /// </summary>
    private static readonly FixedPoint2 MinWoundPain = 10;

    public AnalyzerPainReport GetReport(EntityUid body)
    {
        var report = new AnalyzerPainReport();
        NerveSystemComponent? nerves = null;
        if (_consciousness.TryGetNerveSystem(body, out var nerveSystem))
            nerves = nerveSystem.Value.Comp;

        foreach (var (uid, part) in _body.GetBodyChildren(body))
        {
            var data = new AnalyzerPartPain
            {
                Part = GetNetEntity(uid),
                Type = part.PartType,
                Symmetry = part.Symmetry,
                OpenIncision = HasComp<IncisionOpenComponent>(uid),
            };

            var causes = new Dictionary<AnalyzerPainCause, FixedPoint2>();
            if (nerves != null)
            {
                foreach (var ((source, identifier), modifier) in nerves.Modifiers)
                {
                    if (source != uid)
                        continue;

                    if (modifier.Change < 0)
                    {
                        AddPainkiller(report, identifier, modifier.Time);
                        continue;
                    }

                    if (modifier.Change < MinPain)
                        continue;

                    var cause = GetCause(uid, identifier);
                    causes[cause] = causes.GetValueOrDefault(cause) + modifier.Change;
                    data.Pain += modifier.Change;
                }
            }

            data.Causes = causes.OrderByDescending(x => x.Value).Select(x => x.Key).ToList();

            var onlyWounds = causes.Count == 0 || causes.Count == 1 && causes.ContainsKey(AnalyzerPainCause.Wound);
            if (data.OpenIncision || !onlyWounds || data.Pain >= MinWoundPain)
                report.Parts.Add(data);
        }

        report.Parts.Sort((a, b) => b.Pain.CompareTo(a.Pain));
        return report;
    }

    /// <summary>
    /// Makes sure that every part with something wrong is colored on the body doll of the analyzer.
    /// </summary>
    public void UpdateDoll(EntityUid body, AnalyzerPainReport report, Dictionary<TargetBodyPart, WoundableSeverity> doll)
    {
        foreach (var (uid, part) in _body.GetBodyChildren(body))
        {
            if (!TryComp<WoundableComponent>(uid, out var woundable))
                continue;

            var target = _body.GetTargetBodyPart(part);
            var severity = woundable.WoundableSeverity;
            if (doll.TryGetValue(target, out var damage) && damage > severity)
                severity = damage;

            var net = GetNetEntity(uid);
            if (severity == WoundableSeverity.Healthy && report.Parts.Any(x => x.Part == net))
                severity = WoundableSeverity.Minor;

            doll[target] = severity;
        }
    }

    private void AddPainkiller(AnalyzerPainReport report, string identifier, TimeSpan? end)
    {
        if (end - _timing.CurTime is not { } left || left <= TimeSpan.Zero)
            return;

        if (report.PainkillersLeft == null || left > report.PainkillersLeft)
            report.PainkillersLeft = left;

        report.StrongPainkillers |= identifier.EndsWith("Strong");
    }

    private AnalyzerPainCause GetCause(EntityUid part, string identifier)
    {
        return identifier switch
        {
            "WoundPain" or "TraumaticPain" => IsHeldOpen(part) ? AnalyzerPainCause.HeldOpenWound : AnalyzerPainCause.Wound,
            TraumaSystem.BonePainIdentifier => AnalyzerPainCause.Fracture,
            BoneRecoveryComponent.PainIdentifier => AnalyzerPainCause.MendedBone,
            "SurgeryPain" => AnalyzerPainCause.Surgery,
            "SiteInfection" => AnalyzerPainCause.Infection,
            _ => AnalyzerPainCause.Unknown,
        };
    }

    private bool IsHeldOpen(EntityUid part)
    {
        return TryComp<DamageableComponent>(part, out var damage)
            && _wounds.GetWoundableSeverityPoint(part) > damage.TotalDamage + 1;
    }
}
