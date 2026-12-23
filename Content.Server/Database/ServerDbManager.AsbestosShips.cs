using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

// Asbestos-Station: stored ships
public partial interface IServerDbManager
{
    /// <summary>A character's stored and checked out ships, without their data</summary>
    Task<List<AsbestosSavedShip>> GetStoredShipsAsync(int profileId, CancellationToken cancel = default);

    /// <summary>stores a ship, replacing the checked out row it came from. False if that row is no longer checked out</summary>
    Task<bool> StoreShipAsync(AsbestosSavedShip ship, int? replaces);

    /// <summary>atomically takes a ship out, null if it can't be</summary>
    Task<AsbestosSavedShip?> CheckOutShipAsync(int id, int profileId, int roundId);

    /// <summary>false if nothing changed</summary>
    Task<bool> SetShipCheckedOutAsync(int id, bool checkedOut);

    Task<bool> DeleteShipAsync(int id);
}

public sealed partial class ServerDbManager
{
    public Task<List<AsbestosSavedShip>> GetStoredShipsAsync(int profileId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStoredShipsAsync(profileId, cancel));
    }

    public Task<bool> StoreShipAsync(AsbestosSavedShip ship, int? replaces)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.StoreShipAsync(ship, replaces));
    }

    public Task<AsbestosSavedShip?> CheckOutShipAsync(int id, int profileId, int roundId)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.CheckOutShipAsync(id, profileId, roundId));
    }

    public Task<bool> SetShipCheckedOutAsync(int id, bool checkedOut)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetShipCheckedOutAsync(id, checkedOut));
    }

    public Task<bool> DeleteShipAsync(int id)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteShipAsync(id));
    }
}
