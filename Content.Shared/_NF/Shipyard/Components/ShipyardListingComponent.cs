using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Prototypes; // Asbestos: PrototypeIdListSerializer does not exist in this engine

namespace Content.Shared._NF.Shipyard.Components;

/// <summary>
///   When applied to a shipyard console, adds all specified shuttles to the list of sold shuttles.
/// </summary>
[RegisterComponent]
public sealed partial class ShipyardListingComponent : Component
{
    /// <summary>
    ///   All VesselPrototype IDs that should be listed in this shipyard console.
    /// </summary>
    [ViewVariables, DataField] // Asbestos: ProtoId list instead of removed PrototypeIdListSerializer
    public List<ProtoId<VesselPrototype>> Shuttles = new();
}
