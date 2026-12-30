using Content.Server._Goobstation.Cargo;

namespace Content.Server.Cargo.Systems;

/// <summary>
/// market saturation: the more of something a station sells, the less it is worth, recovering over time
/// Asbestos: Goob's crew bank accounts (prepaid orders, payroll reserve) are left out, marks do that job here
/// </summary>
public sealed partial class CargoSystem
{
    [Dependency] private MarketSaturationSystem _market = default!;

    private readonly Dictionary<string, float> _goobPendingSales = new();
    private EntityUid? _goobSaleStation;

    private void GoobBeginSaleAppraisal(EntityUid gridUid)
    {
        _goobPendingSales.Clear();
        _goobSaleStation = _station.GetOwningStation(gridUid);
    }

    private double GoobGetSellPrice(EntityUid uid)
    {
        if (_goobSaleStation is not { } station || IsBountyComplete(uid, out _))
            return _pricing.GetPrice(uid);

        return _market.GetSellPrice(station, uid, _goobPendingSales);
    }

    private void GoobCommitSales()
    {
        if (_goobSaleStation is { } station)
            _market.RecordSales(station, _goobPendingSales);

        _goobPendingSales.Clear();
    }
}
