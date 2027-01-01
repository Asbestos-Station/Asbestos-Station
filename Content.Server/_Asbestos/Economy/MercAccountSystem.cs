using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._NF.Bank.Components;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Content.Shared._Asbestos.Economy;

namespace Content.Server._Asbestos.Economy;

/// <summary>
/// storage backend of the merc currency: persistent, per character, in its own DB table
/// </summary>
public sealed partial class MercAccountSystem : EntitySystem
{
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly IServerPreferencesManager _prefs = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly ITaskManager _task = default!;

    private readonly Dictionary<int, int> _balances = new();
    private readonly Dictionary<(NetUserId User, int Slot), int> _profileIds = new();
    private readonly Dictionary<int, Task> _writeChains = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        InitializeLobby();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        ShutdownLobby();

        // don't lose money on a clean shutdown. Writes never need the main thread, so blocking here is safe
        var pending = _writeChains.Values.Where(t => !t.IsCompleted).ToArray();
        if (pending.Length > 0 && !Task.WaitAll(pending, TimeSpan.FromSeconds(10)))
            Log.Error($"Shutting down with {pending.Count(t => !t.IsCompleted)} merc account writes still pending");
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        // re-read balances from the database next round (another server may have changed them)
        // loading waits for pending writes, so nothing is lost by dropping the cache now
        _balances.Clear();
        _profileIds.Clear();
        foreach (var (id, task) in _writeChains.ToArray())
        {
            if (task.IsCompleted)
                _writeChains.Remove(id);
        }
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        // Frontier attaches this in a patched StationSpawningSystem, we do it here instead
        EnsureComp<BankAccountComponent>(ev.Mob);

        var comp = EnsureComp<MercAccountComponent>(ev.Mob);
        comp.UserId = ev.Player.UserId;
        comp.Loaded = false;

        if (!_prefs.TryGetCachedPreferences(ev.Player.UserId, out var prefs) ||
            !TryFindSlot(prefs, ev.Profile, out var slot))
        {
            Log.Warning($"{ToPrettyString(ev.Mob)} spawned from a profile that is not in {ev.Player.Name}'s saved characters; no merc account");
            return;
        }

        _ = LoadAccount(ev.Mob, ev.Player.UserId, slot);
    }

    private static bool TryFindSlot(PlayerPreferences prefs, HumanoidCharacterProfile profile, out int slot)
    {
        if (prefs.TryIndexOfCharacter(profile, out slot))
            return true;

        // the spawn event may carry a copy, fall back to value equality, then to the selected slot
        foreach (var (index, candidate) in prefs.Characters)
        {
            if (candidate is HumanoidCharacterProfile humanoid && humanoid.MemberwiseEquals(profile))
            {
                slot = index;
                return true;
            }
        }

        slot = prefs.SelectedCharacterIndex;
        return prefs.Characters.ContainsKey(slot);
    }

    private async Task LoadAccount(EntityUid mob, NetUserId user, int slot)
    {
        try
        {
            var profileId = await _db.GetProfileIdAsync(user, slot);
            if (profileId is not { } id)
            {
                Log.Warning($"No database profile for {user} slot {slot}; {ToPrettyString(mob)} gets no merc account");
                return;
            }

            if (_writeChains.TryGetValue(id, out var chain))
                await chain; // never read a balance older than our own pending writes

            var balance = await _db.GetOrCreateMercAccountAsync(id, _cfg.GetCVar(AsbestosCVars.MercStartingBalance));

            // back on the main thread. If the account was already loaded this round, our cache is newer
            if (!_balances.ContainsKey(id))
                _balances[id] = balance;
            _profileIds[(user, slot)] = id;

            if (TerminatingOrDeleted(mob) || !TryComp<MercAccountComponent>(mob, out var comp))
                return;

            comp.ProfileId = id;
            comp.Loaded = true;
            var ev = new MercAccountUpdatedEvent(_balances[id]);
            RaiseLocalEvent(mob, ref ev);
            SyncBalance(mob);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load merc account for {user} slot {slot}: {e}");
        }
    }

    #region Queries

    public bool TryGetProfileId(EntityUid mob, out int profileId)
    {
        profileId = 0;
        if (!TryComp<MercAccountComponent>(mob, out var comp) || !comp.Loaded)
            return false;

        profileId = comp.ProfileId;
        return true;
    }

    /// <summary>profile id of a character by owner and slot, if that account was loaded this round</summary>
    public bool TryGetProfileId(NetUserId user, int slot, out int profileId)
    {
        return _profileIds.TryGetValue((user, slot), out profileId);
    }

    public bool TryGetBalance(EntityUid mob, out int balance)
    {
        balance = 0;
        return TryGetProfileId(mob, out var id) && TryGetBalance(id, out balance);
    }

    public bool TryGetBalance(int profileId, out int balance)
    {
        return _balances.TryGetValue(profileId, out balance);
    }

    /// <summary>owner of a loaded account, for logging</summary>
    public bool TryGetOwner(int profileId, [NotNullWhen(true)] out NetUserId? user)
    {
        foreach (var ((owner, _), id) in _profileIds)
        {
            if (id != profileId)
                continue;
            user = owner;
            return true;
        }

        user = null;
        return false;
    }

    #endregion

    #region Transactions

    public bool TryWithdraw(int profileId, int amount)
    {
        if (amount <= 0 || !_balances.TryGetValue(profileId, out var balance) || balance < amount)
            return false;

        SetCached(profileId, balance - amount);
        Persist(profileId, -amount);
        return true;
    }

    public bool TryDeposit(int profileId, int amount)
    {
        if (amount <= 0 || !_balances.TryGetValue(profileId, out var balance) || balance > int.MaxValue - amount)
            return false;

        SetCached(profileId, balance + amount);
        Persist(profileId, amount);
        return true;
    }

    /// <summary>
    /// pays into an account whether or not it is loaded this round (e.g. at round end, after the cache is dropped)
    /// the write joins the account's queue, so the next load sees it
    /// </summary>
    public void Deposit(int profileId, int amount)
    {
        if (amount <= 0)
            return;

        if (_balances.ContainsKey(profileId))
        {
            if (!TryDeposit(profileId, amount))
                Log.Error($"Could not pay {amount} into merc account {profileId}");
            return;
        }

        Persist(profileId, amount);
    }

    private void SetCached(int profileId, int balance)
    {
        _balances[profileId] = balance;

        var query = EntityQueryEnumerator<MercAccountComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Loaded || comp.ProfileId != profileId)
                continue;

            var ev = new MercAccountUpdatedEvent(balance);
            RaiseLocalEvent(uid, ref ev);
            SyncBalance(uid);
        }
    }

    private void Persist(int profileId, int delta)
    {
        var previous = _writeChains.GetValueOrDefault(profileId) ?? Task.CompletedTask;
        _writeChains[profileId] = PersistAfter(previous, profileId, delta);
    }

    private void OnPlayerAttached(PlayerAttachedEvent ev)
    {
        if (HasComp<MercAccountComponent>(ev.Entity))
        {
            int? balance = TryGetBalance(ev.Entity, out var b) ? b : null;
            RaiseNetworkEvent(new MercBalanceUpdatedEvent(balance), ev.Player);
            return;
        }

        if (!_prefs.TryGetCachedPreferences(ev.Player.UserId, out var prefs))
        {
            RaiseNetworkEvent(new MercBalanceUpdatedEvent(null), ev.Player);
            return;
        }

        var slot = prefs.SelectedCharacterIndex;
         if (!prefs.Characters.ContainsKey(slot))
          {
             RaiseNetworkEvent(new MercBalanceUpdatedEvent(null), ev.Player);
              return;
          }

          var comp = EnsureComp<MercAccountComponent>(ev.Entity);
          comp.UserId = ev.Player.UserId;
           comp.Loaded = false;

          _ = LoadAccount(ev.Entity, ev.Player.UserId, slot);
    }

    private void OnPlayerDetached(PlayerDetachedEvent ev)
    {
        if (!ev.Player.Channel.IsConnected)
            return;

        RaiseNetworkEvent(new MercBalanceUpdatedEvent(null), ev.Player);
    }

    private void SyncBalance(EntityUid mob)
    {
        if (!TryComp<ActorComponent>(mob, out var actor) || !actor.PlayerSession.Channel.IsConnected)
            return;

        int? balance = TryGetBalance(mob, out var b) ? b : null;
        RaiseNetworkEvent(new MercBalanceUpdatedEvent(balance), actor.PlayerSession);
    }

    private async Task PersistAfter(Task previous, int profileId, int delta)
    {
        try
        {
            await previous.ConfigureAwait(false);
        }
        catch
        {
            // the previous write already logged its own failure
        }

        bool ok;
        try
        {
            ok = await _db.TryApplyMercDeltaAsync(profileId, delta).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Log.Error($"Merc account write ({delta:+#;-#} for profile {profileId}) threw: {e}");
            ok = false;
        }

        if (!ok)
            _task.RunOnMainThread(() => Resync(profileId, delta));
    }

    /// <summary>
    /// the database refused a write: the account was deleted, or another server changed it
    /// trust the database and log loudly so admins can investigate
    /// </summary>
    private async void Resync(int profileId, int refusedDelta)
    {
        Log.Error($"Database refused merc delta {refusedDelta:+#;-#} for profile {profileId}; resyncing from the database");
        try
        {
            var balance = await _db.GetMercBalanceAsync(profileId);
            if (balance is { } b)
                SetCached(profileId, b);
            else
                _balances.Remove(profileId);
        }
        catch (Exception e)
        {
            Log.Error($"Merc account resync for profile {profileId} failed: {e}");
        }
    }

    #endregion
}
