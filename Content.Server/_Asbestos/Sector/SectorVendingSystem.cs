using System.Linq;
using Content.Server._NF.Bank;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Server.Popups;
using Content.Server.VendingMachines;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Sector;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Database;
using Content.Shared.UserInterface;
using Content.Shared.VendingMachines;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._Asbestos.Sector;

/// <summary>
/// makes vending machines in the sector charge merc credits, as on Frontier. Goods sell for money there, so free
/// machines would be a money printer
/// </summary>
public sealed partial class SectorVendingSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private VendingMachineSystem _vending = default!;

    /// <summary>what an item without any price costs before markup (same as Frontier)</summary>
    private const double UnpricedItem = 20;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VendingMachineComponent, AfterActivatableUIOpenEvent>(OnOpened);
        SubscribeLocalEvent<VendingMachineComponent, VendingPurchaseAttemptEvent>(OnPurchase);
    }

    /// <summary>whether this machine is in the sector or on a player's ship</summary>
    public bool ChargesMoney(EntityUid machine)
    {
        if (HasComp<SectorVendingComponent>(machine))
            return true;

        var xform = Transform(machine);
        return HasComp<ShuttleDeedComponent>(xform.GridUid) || HasComp<SectorMapComponent>(xform.MapUid);
    }

    public int GetPrice(EntityUid machine, string item)
    {
        if (!_proto.TryIndex<EntityPrototype>(item, out var proto))
            return 0;

        var price = _pricing.GetEstimatedPrice(proto);
        if (price <= 0)
            price = UnpricedItem;

        var markup = TryComp<MarketModifierComponent>(machine, out var modifier)
            ? modifier.Mod
            : _cfg.GetCVar(AsbestosCVars.SectorVendingMarkup);
        return (int) Math.Ceiling(price * Math.Max(1f, markup));
    }

    private void OnOpened(Entity<VendingMachineComponent> ent, ref AfterActivatableUIOpenEvent args)
    {
        if (!ChargesMoney(ent))
            return;

        var comp = EnsureComp<SectorVendingComponent>(ent);
        comp.Prices.Clear();
        foreach (var entry in _vending.GetAllInventory(ent, ent.Comp))
        {
            comp.Prices[entry.ID] = GetPrice(ent, entry.ID);
        }

        Dirty(ent, comp);
    }

    private void OnPurchase(Entity<VendingMachineComponent> ent, ref VendingPurchaseAttemptEvent args)
    {
        if (args.Cancelled || !ChargesMoney(ent))
            return;

        // only take money if the machine is about to dispense, it handles the other cases itself
        var (type, item) = (args.Type, args.Item);
        if (ent.Comp.Ejecting || ent.Comp.Broken
            || !_vending.GetAvailableInventory(ent, ent.Comp).Any(e => e.Type == type && e.ID == item))
            return;

        var price = GetPrice(ent, item);
        if (!_bank.TryBankWithdraw(args.User, price))
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("asbestos-vending-insufficient-funds", ("price", price)), ent, args.User);
            _vending.Deny((ent, ent.Comp));
            return;
        }

        _popup.PopupEntity(Loc.GetString("asbestos-vending-charged", ("price", price)), ent, args.User);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.User):user} bought {item} from {ToPrettyString(ent)} for {price} merc credits");
    }
}
