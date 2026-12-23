using System.Linq;
using Content.Server._NF.Bank;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Server.Popups;
using Content.Server.Station.Systems;
using Content.Server.VendingMachines;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Sector;
using Content.Shared._NF.Bank.Components;
using Content.Shared.Access.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Database;
using Content.Shared.UserInterface;
using Content.Shared.VendingMachines;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._Asbestos.Sector;

/// <summary>
/// makes commercial vending machines (snacks, drinks, clothes... anything public that isn't a supply machine) charge marks,
/// on the station as well as in the sector. what station machines take goes to the station's pool, cargo pays it out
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
    [Dependency] private StationSystem _station = default!;
    [Dependency] private IComponentFactory _factory = default!;

    private static readonly ProtoId<FreeVendingPrototype> FreeList = "Default";
    private readonly Dictionary<string, bool> _commercial = new();

    /// <summary>what an item without any price costs before markup (same as Frontier)</summary>
    private const double UnpricedItem = 20;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VendingMachineComponent, AfterActivatableUIOpenEvent>(OnOpened);
        SubscribeLocalEvent<VendingMachineComponent, VendingPurchaseAttemptEvent>(OnPurchase);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _commercial.Clear());
    }

    /// <summary>whether this machine sells goods for marks</summary>
    public bool ChargesMoney(EntityUid machine)
    {
        return MetaData(machine).EntityPrototype is { } proto && IsCommercial(proto);
    }

    /// <summary>
    /// public machines are commercial, unless they hand out supplies. goes by the prototype, ships have their access
    /// cleared but a ship's engivend is still a supply machine
    /// </summary>
    private bool IsCommercial(EntityPrototype proto)
    {
        if (_commercial.TryGetValue(proto.ID, out var known))
            return known;

        var locked = proto.TryGetComponent<AccessReaderComponent>(out var reader, _factory) && reader.AccessLists.Count > 0;
        var free = _proto.Index(FreeList).Machines;
        var supplies = _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true).Any(p => free.Contains(p.id));
        return _commercial[proto.ID] = !locked && !supplies;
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

        // a station with a cargo budget keeps the takings, everywhere else the marks are just spent
        if (_station.GetOwningStation(ent) is { } station && HasComp<StationBankAccountComponent>(station))
        {
            var pool = EnsureComp<StationMarksPoolComponent>(station);
            pool.Marks += price;
            Dirty(station, pool);
        }
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.User):user} bought {item} from {ToPrettyString(ent)} for {price} marks");
    }
}
