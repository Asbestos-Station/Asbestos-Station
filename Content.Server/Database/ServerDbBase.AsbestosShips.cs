using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Asbestos-Station: stored ships
public abstract partial class ServerDbBase
{
    private const int KeptLostShips = 3;

    /// <summary>A character's ships without their data, newest first</summary>
    public async Task<List<AsbestosSavedShip>> GetStoredShipsAsync(int profileId, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.AsbestosSavedShip
            .AsNoTracking()
            .Where(s => s.ProfileId == profileId)
            .OrderByDescending(s => s.Id)
            .Select(s => new AsbestosSavedShip
            {
                Id = s.Id,
                ProfileId = s.ProfileId,
                Name = s.Name,
                Vessel = s.Vessel,
                Value = s.Value,
                EntityCount = s.EntityCount,
                CheckedOut = s.CheckedOut,
                RoundId = s.RoundId,
                SavedAt = s.SavedAt,
            })
            .ToListAsync(cancel);
    }

    /// <summary>
    /// stores a ship. <paramref name="replaces"/> is the checked out row it came from, which is removed in the same
    /// transaction, if that row is gone or was put back, the ship is a duplicate and is refused
    /// </summary>
    public async Task<bool> StoreShipAsync(AsbestosSavedShip ship, int? replaces)
    {
        await using var db = await GetDb();
        await using var transaction = await db.DbContext.Database.BeginTransactionAsync();

        if (replaces is { } old)
        {
            var removed = await db.DbContext.AsbestosSavedShip
                .Where(s => s.Id == old && s.ProfileId == ship.ProfileId && s.CheckedOut)
                .ExecuteDeleteAsync();
            if (removed != 1)
                return false;
        }

        db.DbContext.AsbestosSavedShip.Add(ship);
        await db.DbContext.SaveChangesAsync();

        // lost ships are only kept so admins can restore them, don't let them pile up
        var lost = await db.DbContext.AsbestosSavedShip
            .Where(s => s.ProfileId == ship.ProfileId && s.CheckedOut)
            .OrderByDescending(s => s.Id)
            .Skip(KeptLostShips)
            .Select(s => s.Id)
            .ToListAsync();
        if (lost.Count > 0)
            await db.DbContext.AsbestosSavedShip.Where(s => lost.Contains(s.Id)).ExecuteDeleteAsync();

        await transaction.CommitAsync();
        return true;
    }

    /// <summary>
    /// atomically takes a ship out of the hangar. Null if it isn't there, isn't theirs, or someone was faster
    /// </summary>
    public async Task<AsbestosSavedShip?> CheckOutShipAsync(int id, int profileId, int roundId)
    {
        await using var db = await GetDb();

        var updated = await db.DbContext.AsbestosSavedShip
            .Where(s => s.Id == id && s.ProfileId == profileId && !s.CheckedOut)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.CheckedOut, true)
                .SetProperty(s => s.RoundId, roundId));
        if (updated != 1)
            return null;

        return await db.DbContext.AsbestosSavedShip.AsNoTracking().SingleAsync(s => s.Id == id);
    }

    public async Task<bool> SetShipCheckedOutAsync(int id, bool checkedOut)
    {
        await using var db = await GetDb();

        return await db.DbContext.AsbestosSavedShip
            .Where(s => s.Id == id && s.CheckedOut != checkedOut)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.CheckedOut, checkedOut)) == 1;
    }

    public async Task<bool> DeleteShipAsync(int id)
    {
        await using var db = await GetDb();
        return await db.DbContext.AsbestosSavedShip.Where(s => s.Id == id).ExecuteDeleteAsync() == 1;
    }
}
