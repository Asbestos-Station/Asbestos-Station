using Content.Shared.VendingMachines;
using Robust.Shared.GameStates;

namespace Content.Shared._Asbestos.Sector;

/// <summary>
/// A vending machine that charges marks. Added by the server to commercial machines when they're opened, supply and
/// department machines stay free
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SectorVendingComponent : Component
{
    /// <summary>price per entity prototype</summary>
    [DataField, AutoNetworkedField]
    public Dictionary<string, int> Prices = new();
}

/// <summary>
/// raised on a vending machine when an authorized user picks an item. Cancel to refuse the sale
/// </summary>
[ByRefEvent]
public record struct VendingPurchaseAttemptEvent(EntityUid User, InventoryType Type, string Item, bool Cancelled = false);
