using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Server.Popups;
using Content.Server.Station.Systems;
using Content.Shared._Asbestos.Sector;
using Content.Shared.Access.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Database;

namespace Content.Server._Asbestos.Sector;

/// <summary>
/// lets cargo move the marks its station's vending machines took into the cargo budget, 1:1 as spesos
/// </summary>
public sealed class MarksPayoutSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private CargoSystem _cargo = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private StationSystem _station = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CargoOrderConsoleComponent, CargoConsoleMarksPayoutMessage>(OnPayout);
    }

    private void OnPayout(Entity<CargoOrderConsoleComponent> console, ref CargoConsoleMarksPayoutMessage args)
    {
        if (_station.GetOwningStation(console) is not { } station
            || !TryComp<StationBankAccountComponent>(station, out var bank)
            || !TryComp<StationMarksPoolComponent>(station, out var pool)
            || pool.Marks <= 0)
            return;

        // only the cargo budget's own consoles, not the department ones
        if (console.Comp.Account != bank.PrimaryAccount)
            return;

        if (!_access.IsAllowed(args.Actor, console))
        {
            _popup.PopupEntity(Loc.GetString("cargo-console-order-not-allowed"), console, args.Actor);
            return;
        }

        var amount = pool.Marks;
        pool.Marks = 0;
        Dirty(station, pool);
        _cargo.UpdateBankAccount((station, bank), amount, bank.PrimaryAccount);

        _popup.PopupEntity(Loc.GetString("asbestos-cargo-marks-paid", ("amount", amount)), console, args.Actor);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.Actor):user} paid {amount} marks from vending into the {bank.PrimaryAccount} budget at {ToPrettyString(console)}");
    }
}
