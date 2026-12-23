using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

// Asbestos-Station: merc currency persistence
public partial interface IServerDbManager
{
    /// <summary>database id of the character stored in <paramref name="slot"/>, if any</summary>
    Task<int?> GetProfileIdAsync(NetUserId userId, int slot, CancellationToken cancel = default);

    /// <summary>current balance of a character's merc account, creating it with a starting balance if missing</summary>
    Task<int> GetOrCreateMercAccountAsync(int profileId, int startingBalance, CancellationToken cancel = default);

    Task<int?> GetMercBalanceAsync(int profileId, CancellationToken cancel = default);

    /// <summary>atomic add, false if the account is missing or the result would be negative/overflow</summary>
    Task<bool> TryApplyMercDeltaAsync(int profileId, int delta);

    Task<List<(int Slot, string Name, int ProfileId, int? Balance)>> GetMercAccountsForUserAsync(
        NetUserId userId,
        CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<int?> GetProfileIdAsync(NetUserId userId, int slot, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetProfileIdAsync(userId, slot, cancel));
    }

    public Task<int> GetOrCreateMercAccountAsync(int profileId, int startingBalance, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.GetOrCreateMercAccountAsync(profileId, startingBalance, cancel));
    }

    public Task<int?> GetMercBalanceAsync(int profileId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMercBalanceAsync(profileId, cancel));
    }

    public Task<bool> TryApplyMercDeltaAsync(int profileId, int delta)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.TryApplyMercDeltaAsync(profileId, delta));
    }

    public Task<List<(int Slot, string Name, int ProfileId, int? Balance)>> GetMercAccountsForUserAsync(
        NetUserId userId,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMercAccountsForUserAsync(userId, cancel));
    }
}
