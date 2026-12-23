using Content.Shared.FixedPoint;

namespace Content.Server._Asbestos.Species;

[RegisterComponent]
public sealed partial class ToxicTouchComponent : Component
{
    [DataField]
    public string Solution = "skin";

    [DataField]
    public FixedPoint2 TransferAmount = FixedPoint2.New(1);

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Popup if target gets hugged by arir
    /// </summary>
    [DataField]
    public LocId HuggedByAriralPopup = "toxic-touch-hugged-by-ariral";

    /// <summary>
    /// Popup if target hugs arir.
    /// </summary>
    [DataField]
    public LocId HugAriralPopup = "toxic-touch-hug-ariral";

    [ViewVariables]
    public TimeSpan NextTouchTime;
}