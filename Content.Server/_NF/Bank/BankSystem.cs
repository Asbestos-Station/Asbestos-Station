// Asbestos: replaces Frontier's version of this file.
// Frontier stores bank money as a BankBalance column patched into HumanoidCharacterProfile.
// This fork keeps money in a separate merc currency table instead (MercAccountSystem), so this file keeps
// Frontier's public API (every Frontier console calls it) but delegates storage. When Frontier changes this
// file, port API changes by hand; do not copy their storage code back in.
using System.Diagnostics.CodeAnalysis;
using Content.Server._Asbestos.Economy;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Bank.Events;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Robust.Shared.Player;

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem : SharedBankSystem
{
    [Dependency] private ISharedPlayerManager _playerManager = default!;
    [Dependency] private MercAccountSystem _merc = default!;

    private ISawmill _log = default!;

    public override void Initialize()
    {
        base.Initialize();
        _log = Logger.GetSawmill("bank");
        InitializeATM();
        InitializeStationATM();

        SubscribeLocalEvent<BankAccountComponent, MercAccountUpdatedEvent>(OnMercAccountUpdated);
        SubscribeLocalEvent<SectorBankComponent, ComponentInit>(OnSectorInit);

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateSectorBanks(frameTime);
    }

    public void OnCleanup(RoundRestartCleanupEvent _)
    {
        CleanupLedger();
    }

    /// <summary>
    /// Attempts to remove money from a character's bank account.
    /// This should always be used instead of attempting to modify the BankAccountComponent directly.
    /// When successful, the entity's BankAccountComponent will be updated with their current balance.
    /// </summary>
    /// <param name="mobUid">The UID that the bank account is attached to, typically the player controlled mob</param>
    /// <param name="amount">The integer amount of which to decrease the bank account</param>
    /// <returns>true if the transaction was successful, false if it was not</returns>
    public bool TryBankWithdraw(EntityUid mobUid, int amount)
    {
        if (amount <= 0)
        {
            _log.Info($"TryBankWithdraw: {amount} is invalid");
            return false;
        }

        if (!_merc.TryGetProfileId(mobUid, out var profileId))
        {
            _log.Info($"TryBankWithdraw: {mobUid} has no loaded bank account");
            return false;
        }

        if (!_merc.TryWithdraw(profileId, amount))
        {
            _log.Info($"TryBankWithdraw: {mobUid} could not withdraw {amount}");
            return false;
        }

        _log.Info($"{mobUid} withdrew {amount}");
        return true;
    }

    /// <summary>
    /// Attempts to add money to a character's bank account. This should always be used instead of attempting to modify the bankaccountcomponent directly
    /// </summary>
    /// <param name="mobUid">The UID that the bank account is connected to, typically the player controlled mob</param>
    /// <param name="amount">The amount of currency to add to the bank account</param>
    /// <returns>true if the transaction was successful, false if it was not</returns>
    public bool TryBankDeposit(EntityUid mobUid, int amount)
    {
        if (amount <= 0)
        {
            _log.Info($"TryBankDeposit: {amount} is invalid");
            return false;
        }

        if (!_merc.TryGetProfileId(mobUid, out var profileId))
        {
            _log.Info($"TryBankDeposit: {mobUid} has no loaded bank account");
            return false;
        }

        if (!_merc.TryDeposit(profileId, amount))
        {
            _log.Info($"TryBankDeposit: {mobUid} could not deposit {amount}");
            return false;
        }

        _log.Info($"{mobUid} deposited {amount}");
        return true;
    }

    /// <summary>
    /// Attempts to remove money from a character's bank account without a backing entity.
    /// Only works for characters whose account was loaded this round.
    /// </summary>
    public bool TryBankWithdraw(ICommonSession session, PlayerPreferences prefs, HumanoidCharacterProfile profile, int amount, [NotNullWhen(true)] out int? newBalance)
    {
        newBalance = null;
        if (amount <= 0 || !TryGetProfileId(session, prefs, profile, out var profileId))
            return false;

        if (!_merc.TryWithdraw(profileId, amount) || !_merc.TryGetBalance(profileId, out var balance))
        {
            _log.Info($"TryBankWithdraw: {session.UserId} could not withdraw {amount} from {profile.Name}");
            return false;
        }

        newBalance = balance;
        return true;
    }

    /// <summary>
    /// Attempts to add money to a character's bank account without a backing entity.
    /// Only works for characters whose account was loaded this round.
    /// </summary>
    public bool TryBankDeposit(ICommonSession session, PlayerPreferences prefs, HumanoidCharacterProfile profile, int amount, [NotNullWhen(true)] out int? newBalance)
    {
        newBalance = null;
        if (amount <= 0 || !TryGetProfileId(session, prefs, profile, out var profileId))
            return false;

        if (!_merc.TryDeposit(profileId, amount) || !_merc.TryGetBalance(profileId, out var balance))
        {
            _log.Info($"TryBankDeposit: {session.UserId} could not deposit {amount} to {profile.Name}");
            return false;
        }

        newBalance = balance;
        return true;
    }

    private bool TryGetProfileId(ICommonSession session, PlayerPreferences prefs, HumanoidCharacterProfile profile, out int profileId)
    {
        profileId = 0;
        var slot = prefs.IndexOfCharacter(profile);
        if (slot == -1)
        {
            _log.Info($"{session.UserId} tried to adjust the balance of {profile.Name}, but they were not in the user's character set.");
            return false;
        }

        return _merc.TryGetProfileId(session.UserId, slot, out profileId);
    }

    /// <summary>
    /// Retrieves a character's balance via its in-game entity, if it has one.
    /// </summary>
    /// <param name="ent">The UID that the bank account is connected to, typically the player controlled mob</param>
    /// <param name="balance">When successful, contains the account balance. Otherwise, set to 0.</param>
    /// <returns>true if the account was successfully queried.</returns>
    public bool TryGetBalance(EntityUid ent, out int balance)
    {
        balance = 0;
        return _merc.TryGetProfileId(ent, out var profileId) && _merc.TryGetBalance(profileId, out balance);
    }

    /// <summary>
    /// Retrieves the balance of the character a player is currently controlling.
    /// </summary>
    public bool TryGetBalance(ICommonSession session, out int balance)
    {
        balance = 0;
        return session.AttachedEntity is { } ent && _merc.TryGetBalance(ent, out balance);
    }

    private void OnMercAccountUpdated(EntityUid mobUid, BankAccountComponent comp, ref MercAccountUpdatedEvent args)
    {
        comp.Balance = args.Balance;
        Dirty(mobUid, comp);

        // Update any active admin UI with the new balance.
        if (_playerManager.TryGetSessionByEntity(mobUid, out var session))
            RaiseLocalEvent(new BalanceChangedEvent(session, args.Balance));
    }
}
