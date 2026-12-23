using Content.Shared._Asbestos.Sector;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server._Asbestos.Sector;

/// <summary>
/// Frontier's prices for things in the sector or on player ships. This repo values many machine parts far higher,
/// which would let players buy a ship and sell it (or its parts) at a profit
/// </summary>
public sealed partial class SectorPricingSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedBatterySystem _battery = default!;

    private static readonly ProtoId<SectorPriceTablePrototype> Table = "Frontier";

    public bool IsInSector(EntityUid uid)
    {
        var xform = Transform(uid);
        return HasComp<ShuttleDeedComponent>(xform.GridUid) || HasComp<SectorMapComponent>(xform.MapUid);
    }

    /// <summary>the sector's static price of an entity, or null to use its normal one</summary>
    public double? GetStaticPrice(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype is not { } proto || !IsInSector(uid))
            return null;

        return _proto.Index(Table).Prices.TryGetValue(proto.ID, out var price) ? price : null;
    }

    /// <summary>
    /// how much of an entity's value is stored charge. Electricity is worthless in the sector: ships generate it for free
    /// </summary>
    public double GetChargeValue(EntityUid uid)
    {
        return TryComp<BatteryComponent>(uid, out var battery) && IsInSector(uid)
            ? _battery.GetCharge((uid, battery)) * battery.PricePerJoule
            : 0;
    }
}
