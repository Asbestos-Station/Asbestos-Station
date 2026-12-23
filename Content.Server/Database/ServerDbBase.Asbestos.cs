using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// Asbestos-Station: merc currency persistence
public abstract partial class ServerDbBase
{
    public async Task<int?> GetProfileIdAsync(NetUserId userId, int slot, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.Profile
            .AsNoTracking()
            .Where(p => p.Preference.UserId == userId.UserId && p.Slot == slot)
            .Select(p => (int?) p.Id)
            .SingleOrDefaultAsync(cancel);
    }

    public async Task<int> GetOrCreateMercAccountAsync(int profileId, int startingBalance, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var existing = await db.DbContext.AsbestosMercAccount
            .AsNoTracking()
            .Where(a => a.ProfileId == profileId)
            .Select(a => (int?) a.Balance)
            .SingleOrDefaultAsync(cancel);

        if (existing != null)
            return existing.Value;

        db.DbContext.AsbestosMercAccount.Add(new AsbestosMercAccount
        {
            ProfileId = profileId,
            Balance = Math.Max(0, startingBalance),
        });

        try
        {
            await db.DbContext.SaveChangesAsync(cancel);
            return Math.Max(0, startingBalance);
        }
        catch (DbUpdateException)
        {
            // another request created it first (or the profile was deleted meanwhile)
            db.DbContext.ChangeTracker.Clear();
            var balance = await db.DbContext.AsbestosMercAccount
                .AsNoTracking()
                .Where(a => a.ProfileId == profileId)
                .Select(a => (int?) a.Balance)
                .SingleOrDefaultAsync(cancel);

            return balance ?? throw new InvalidOperationException($"Merc account for profile {profileId} could not be created");
        }
    }

    public async Task<int?> GetMercBalanceAsync(int profileId, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.AsbestosMercAccount
            .AsNoTracking()
            .Where(a => a.ProfileId == profileId)
            .Select(a => (int?) a.Balance)
            .SingleOrDefaultAsync(cancel);
    }

    /// <summary>
    /// atomically adds <paramref name="delta"/> to an account. Fails (returns false) instead of
    /// letting the balance go negative or overflow, so concurrent servers sharing a DB stay consistent
    /// </summary>
    public async Task<bool> TryApplyMercDeltaAsync(int profileId, int delta)
    {
        if (delta == 0)
            return true;

        await using var db = await GetDb();

        var query = db.DbContext.AsbestosMercAccount.Where(a => a.ProfileId == profileId);
        query = delta < 0
            ? query.Where(a => a.Balance >= -delta)
            : query.Where(a => a.Balance <= int.MaxValue - delta);

        var updated = await query.ExecuteUpdateAsync(set => set
            .SetProperty(a => a.Balance, a => a.Balance + delta));

        return updated > 0;
    }

    public async Task<List<(int Slot, string Name, int ProfileId, int? Balance)>> GetMercAccountsForUserAsync(
        NetUserId userId,
        CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.Profile
            .AsNoTracking()
            .Where(p => p.Preference.UserId == userId.UserId)
            .OrderBy(p => p.Slot)
            .Select(p => new
            {
                p.Slot,
                p.CharacterName,
                p.Id,
                Balance = db.DbContext.AsbestosMercAccount
                    .Where(a => a.ProfileId == p.Id)
                    .Select(a => (int?) a.Balance)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancel);

        return rows.Select(r => (r.Slot, r.CharacterName, r.Id, r.Balance)).ToList();
    }
}
