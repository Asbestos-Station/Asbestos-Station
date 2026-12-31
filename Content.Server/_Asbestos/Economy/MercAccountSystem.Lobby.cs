using System.Linq;
using System.Threading.Tasks;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Economy;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Asbestos.Economy;

// tells players in the lobby how much money their characters have
public sealed partial class MercAccountSystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPlayerManager _player = default!;

    /// <summary>
    /// every request but the first one waits a moment: that limits the database queries, and a character that was just
    /// created or deleted has made it into the database by then
    /// </summary>
    private static readonly TimeSpan BalanceRequestDelay = TimeSpan.FromSeconds(0.5);

    private readonly Dictionary<NetUserId, TimeSpan> _balanceRequests = new();
    private readonly HashSet<NetUserId> _answered = new();

    private void InitializeLobby()
    {
        SubscribeNetworkEvent<RequestCharacterBalancesEvent>(OnBalancesRequested);
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    private void ShutdownLobby()
    {
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        _balanceRequests.Remove(args.Session.UserId);
        _answered.Remove(args.Session.UserId);
    }

    private void OnBalancesRequested(RequestCharacterBalancesEvent ev, EntitySessionEventArgs args)
    {
        var user = args.SenderSession.UserId;
        _balanceRequests.TryAdd(user, _answered.Add(user) ? _timing.RealTime : _timing.RealTime + BalanceRequestDelay);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_balanceRequests.Count == 0)
            return;

        foreach (var (user, time) in _balanceRequests.ToArray())
        {
            if (_timing.RealTime < time)
                continue;

            _balanceRequests.Remove(user);
            _ = SendBalances(user);
        }
    }

    private async Task SendBalances(NetUserId user)
    {
        try
        {
            var accounts = await _db.GetMercAccountsForUserAsync(user);
            var stored = new Dictionary<int, int>();
            foreach (var (slot, _, profileId, balance) in accounts)
            {
                var current = balance;
                if (!_balances.ContainsKey(profileId) && _writeChains.TryGetValue(profileId, out var chain))
                {
                    await chain; // never show a balance older than our own pending writes
                    current = await _db.GetMercBalanceAsync(profileId);
                }

                if (_balances.TryGetValue(profileId, out var loaded))
                    current = loaded;

                if (current is { } amount)
                    stored[slot] = amount;
            }

            if (!_player.TryGetSessionById(user, out var session)
                || !session.Channel.IsConnected
                || !_prefs.TryGetCachedPreferences(user, out var prefs))
                return;

            // characters that have never been played don't have an account yet
            var starting = Math.Max(0, _cfg.GetCVar(AsbestosCVars.MercStartingBalance));
            var balances = prefs.Characters.Keys.ToDictionary(slot => slot, slot => stored.GetValueOrDefault(slot, starting));
            RaiseNetworkEvent(new CharacterBalancesEvent(balances), session);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load the merc balances of {user}: {e}");
        }
    }
}
