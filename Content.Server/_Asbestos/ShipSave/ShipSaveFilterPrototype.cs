using Content.Shared.Contraband;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Server._Asbestos.ShipSave;

/// <summary>
/// what may not be stored with a ship. Applied when saving and again when loading, so tightening it also affects ships
/// that are already stored
/// </summary>
[Prototype]
public sealed partial class ShipSaveFilterPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>loose things that stay behind at the shipyard (on load: are removed)</summary>
    [DataField(required: true)]
    public EntityWhitelist LeaveBehind = default!;

    /// <summary>contraband of these severities is left behind as well</summary>
    [DataField]
    public HashSet<ProtoId<ContrabandSeverityPrototype>> LeaveBehindContraband = new();

    /// <summary>things that prevent the ship from being stored at all</summary>
    [DataField(required: true)]
    public EntityWhitelist Block = default!;
}
