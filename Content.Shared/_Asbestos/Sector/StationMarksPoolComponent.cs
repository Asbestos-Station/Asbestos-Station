using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Asbestos.Sector;

/// <summary>
/// marks taken by a station's commercial vending machines this round, until cargo pays them into its budget
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class StationMarksPoolComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Marks;
}

/// <summary>
/// sent from a cargo orders console: move the station's marks pool into the cargo budget as spesos, 1:1
/// </summary>
[Serializable, NetSerializable]
public sealed class CargoConsoleMarksPayoutMessage : BoundUserInterfaceMessage;

/// <summary>
/// vending machines that stay free even though anyone can use them: supplies rather than goods. Machines locked to a
/// department are free anyway. Matches the machine's prototype or any of its parents
/// </summary>
[Prototype("asbestosFreeVending")]
public sealed partial class FreeVendingPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public HashSet<EntProtoId> Machines = new();
}
