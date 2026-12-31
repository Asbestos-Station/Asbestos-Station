using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._Asbestos.Economy;

/// <summary>
/// what station jobs earn per payday, in marks. Jobs that are not listed earn nothing
/// </summary>
[Prototype]
public sealed partial class MarksPayrollPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public Dictionary<ProtoId<JobPrototype>, int> Wages = new();
}
