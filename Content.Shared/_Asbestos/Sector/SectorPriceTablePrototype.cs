using Robust.Shared.Prototypes;

namespace Content.Shared._Asbestos.Sector;

/// <summary>
/// static prices that apply in the mercenary sector instead of the entity's own
/// built from Frontier's static prices
/// </summary>
[Prototype]
public sealed partial class SectorPriceTablePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public Dictionary<string, double> Prices = new();
}
