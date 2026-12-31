using Content.Shared.FixedPoint;

namespace Content.Shared._Asbestos.Medical;

/// <summary>
/// A bone in this body part was mended by surgery. It still hurts, but the pain slowly goes away.
/// Only updated by the server.
/// </summary>
[RegisterComponent]
public sealed partial class BoneRecoveryComponent : Component
{
    public const string PainIdentifier = "BoneRecovery";

    /// <summary>
    /// Pain right after the surgery.
    /// </summary>
    [DataField]
    public FixedPoint2 StartPain = 20;

    [DataField]
    public TimeSpan Duration = TimeSpan.FromMinutes(5);

    [ViewVariables]
    public TimeSpan EndsAt;

    [ViewVariables]
    public TimeSpan NextUpdate;

    [ViewVariables]
    public bool Started;
}
