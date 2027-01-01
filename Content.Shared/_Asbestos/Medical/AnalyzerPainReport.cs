using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared._Asbestos.Medical;

/// <summary>
/// Everything a health analyzer shows that isn't damage: pain with its causes and open incisions.
/// </summary>
[Serializable, NetSerializable]
public sealed class AnalyzerPainReport
{
    public List<AnalyzerPartPain> Parts = new();

    /// <summary>
    /// How long the painkillers of the patient still work, null without any.
    /// </summary>
    public TimeSpan? PainkillersLeft;

    /// <summary>
    /// Whether the painkillers also work on fractures.
    /// </summary>
    public bool StrongPainkillers;
}

[Serializable, NetSerializable]
public sealed class AnalyzerPartPain
{
    public NetEntity Part;
    public BodyPartType Type;
    public BodyPartSymmetry Symmetry;

    /// <summary>
    /// What the part would hurt without painkillers.
    /// </summary>
    public FixedPoint2 Pain;

    /// <summary>
    /// The causes of the pain, worst first.
    /// </summary>
    public List<AnalyzerPainCause> Causes = new();

    public bool OpenIncision;
}

[Serializable, NetSerializable]
public enum AnalyzerPainCause : byte
{
    Unknown,
    Wound,

    /// <summary>
    /// The damage is healed, but a fracture or a hurt organ keeps the wound from closing.
    /// </summary>
    HeldOpenWound,
    Fracture,
    MendedBone,
    Surgery,
    Infection,
}
