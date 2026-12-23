using Content.Server._NF.Bank;
using Content.Server.Administration.Logs;
using Content.Server.Hands.Systems;
using Content.Server.Popups;
using Content.Server.Stack;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Economy;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._Asbestos.Economy;

/// <summary>
/// exchange terminals: the only bridge between spesos and merc credits
/// </summary>
public sealed class MercExchangeSystem : SharedMercExchangeSystem
{
    [Dependency] private readonly IAdminLogManager _adminLog = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly BankSystem _bank = default!;
    [Dependency] private readonly HandsSystem _hands = default!;
    [Dependency] private readonly MercAccountSystem _merc = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly StackSystem _stack = default!;
    [Dependency] private readonly TransformSystem _transform = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private bool _enabled;
    private int _buyRate;
    private int _sellRate;
    private int _buyCap;
    private int _sellCap;

    /// <summary>merc credits bought / sold this round, by player</summary>
    private readonly Dictionary<NetUserId, int> _bought = new();
    private readonly Dictionary<NetUserId, int> _sold = new();

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, AsbestosCVars.ExchangeEnabled, v => _enabled = v, true);
        Subs.CVar(_cfg, AsbestosCVars.ExchangeBuyRate, _ => UpdateRates(), true);
        Subs.CVar(_cfg, AsbestosCVars.ExchangeSellRate, _ => UpdateRates(), true);
        Subs.CVar(_cfg, AsbestosCVars.ExchangeRoundBuyCap, v => _buyCap = Math.Max(0, v), true);
        Subs.CVar(_cfg, AsbestosCVars.ExchangeRoundSellCap, v => _sellCap = Math.Max(0, v), true);

        SubscribeLocalEvent<MercExchangeComponent, BoundUIOpenedEvent>(OnUIOpened);
        SubscribeLocalEvent<MercExchangeComponent, EntInsertedIntoContainerMessage>(OnSlotChanged);
        SubscribeLocalEvent<MercExchangeComponent, EntRemovedFromContainerMessage>(OnSlotChanged);
        SubscribeLocalEvent<MercExchangeComponent, MercExchangeBuyMessage>(OnBuy);
        SubscribeLocalEvent<MercExchangeComponent, MercExchangeSellMessage>(OnSell);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _bought.Clear();
            _sold.Clear();
        });
    }

    private void UpdateRates()
    {
        _buyRate = Math.Max(1, _cfg.GetCVar(AsbestosCVars.ExchangeBuyRate));
        var sell = Math.Max(0, _cfg.GetCVar(AsbestosCVars.ExchangeSellRate));
        if (sell > _buyRate)
        {
            Log.Warning($"asbestos.exchange.sell_rate ({sell}) is above buy_rate ({_buyRate}), which would let players " +
                        $"make money by exchanging back and forth; clamping it to {_buyRate}");
            sell = _buyRate;
        }
        _sellRate = sell;
    }

    private int Remaining(Dictionary<NetUserId, int> used, int cap, NetUserId player)
    {
        return cap == 0 ? -1 : Math.Max(0, cap - used.GetValueOrDefault(player));
    }

    /// <summary>the acting player, if the user has a loaded merc account and is player-controlled</summary>
    private bool TryGetAccountHolder(EntityUid user, out NetUserId player)
    {
        player = default;
        if (!_merc.TryGetProfileId(user, out _) || !TryComp<ActorComponent>(user, out var actor))
            return false;

        player = actor.PlayerSession.UserId;
        return true;
    }

    #region Buy (spesos -> merc)

    private void OnBuy(Entity<MercExchangeComponent> ent, ref MercExchangeBuyMessage args)
    {
        var user = args.Actor;
        if (!_enabled || !TryGetAccountHolder(user, out var player))
        {
            Deny(ent, user, "asbestos-exchange-no-account");
            return;
        }

        if (!TryGetInsertedSpesos(ent, out var cash, out var spesos))
        {
            Deny(ent, user, "asbestos-exchange-wrong-cash");
            return;
        }

        var merc = MercForSpesos(spesos, _buyRate, Remaining(_bought, _buyCap, player));
        if (merc <= 0)
        {
            Deny(ent, user, spesos < _buyRate ? "asbestos-exchange-too-little" : "asbestos-exchange-cap-reached");
            return;
        }

        var cost = merc * _buyRate; // <= spesos, cannot overflow
        if (!_bank.TryBankDeposit(user, merc))
        {
            Deny(ent, user, "asbestos-exchange-denied");
            return;
        }

        // take only what was spent, any remainder stays in the slot
        if (cost >= spesos)
            QueueDel(cash);
        else
            _stack.SetCount((cash, null), spesos - cost);

        _bought[player] = _bought.GetValueOrDefault(player) + merc;
        _adminLog.Add(LogType.MercExchange, LogImpact.Low,
            $"{ToPrettyString(user):actor} exchanged {cost} spesos for {merc} merc credits at {ToPrettyString(ent)}");
        Confirm(ent, user, Loc.GetString("asbestos-exchange-bought", ("merc", MercCurrency.Format(merc)), ("spesos", cost)));
    }

    private bool TryGetInsertedSpesos(Entity<MercExchangeComponent> ent, out EntityUid cash, out int amount)
    {
        cash = default;
        amount = 0;
        if (ent.Comp.SpesoSlot.Item is not { } item ||
            !TryComp<StackComponent>(item, out var stack) ||
            stack.StackTypeId != MercCurrency.SpesoStack)
        {
            return false;
        }

        cash = item;
        amount = stack.Count;
        return true;
    }

    #endregion

    #region Sell (merc -> spesos)

    private void OnSell(Entity<MercExchangeComponent> ent, ref MercExchangeSellMessage args)
    {
        var user = args.Actor;
        if (!_enabled || !TryGetAccountHolder(user, out var player))
        {
            Deny(ent, user, "asbestos-exchange-no-account");
            return;
        }

        var merc = args.Amount;
        var remaining = Remaining(_sold, _sellCap, player);
        if (merc <= 0 || remaining >= 0 && merc > remaining)
        {
            Deny(ent, user, merc <= 0 ? "asbestos-exchange-invalid-amount" : "asbestos-exchange-cap-reached");
            return;
        }

        if (SpesosForMerc(merc, _sellRate) is not { } payout)
        {
            Deny(ent, user, "asbestos-exchange-invalid-amount");
            return;
        }

        if (!_bank.TryBankWithdraw(user, merc))
        {
            Deny(ent, user, "asbestos-exchange-insufficient");
            return;
        }

        var coords = _transform.GetMoverCoordinates(user);
        var spawned = _stack.SpawnMultipleAtPosition(MercCurrency.SpesoStack, payout, coords);
        foreach (var stack in spawned)
        {
            if (!_hands.TryPickupAnyHand(user, stack))
                _transform.SetLocalRotation(stack, Angle.Zero);
        }

        _sold[player] = _sold.GetValueOrDefault(player) + merc;
        _adminLog.Add(LogType.MercExchange, LogImpact.Low,
            $"{ToPrettyString(user):actor} exchanged {merc} merc credits for {payout} spesos at {ToPrettyString(ent)}");
        Confirm(ent, user, Loc.GetString("asbestos-exchange-sold", ("merc", MercCurrency.Format(merc)), ("spesos", payout)));
    }

    #endregion

    #region UI

    private void OnUIOpened(Entity<MercExchangeComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUi(ent, args.Actor);
    }

    private void OnSlotChanged(Entity<MercExchangeComponent> ent, ref EntInsertedIntoContainerMessage args) => UpdateAllUsers(ent);
    private void OnSlotChanged(Entity<MercExchangeComponent> ent, ref EntRemovedFromContainerMessage args) => UpdateAllUsers(ent);

    private void UpdateAllUsers(Entity<MercExchangeComponent> ent)
    {
        foreach (var actor in _ui.GetActors(ent.Owner, MercExchangeUiKey.Key))
        {
            UpdateUi(ent, actor);
        }
    }

    private void UpdateUi(Entity<MercExchangeComponent> ent, EntityUid user)
    {
        var inserted = ent.Comp.SpesoSlot.Item == null ? 0
            : TryGetInsertedSpesos(ent, out _, out var spesos) ? spesos : -1;

        var hasAccount = TryGetAccountHolder(user, out var player);
        _merc.TryGetBalance(user, out var balance);

        _ui.SetUiState(ent.Owner, MercExchangeUiKey.Key, new MercExchangeBoundUserInterfaceState(
            _enabled,
            hasAccount,
            balance,
            inserted,
            _buyRate,
            _sellRate,
            hasAccount ? Remaining(_bought, _buyCap, player) : 0,
            hasAccount ? Remaining(_sold, _sellCap, player) : 0));
    }

    private void Deny(Entity<MercExchangeComponent> ent, EntityUid user, string locId)
    {
        _popup.PopupEntity(Loc.GetString(locId), user, user);
        _audio.PlayPvs(_audio.ResolveSound(ent.Comp.ErrorSound), ent);
        UpdateUi(ent, user);
    }

    private void Confirm(Entity<MercExchangeComponent> ent, EntityUid user, string message)
    {
        _popup.PopupEntity(message, user, user);
        _audio.PlayPvs(_audio.ResolveSound(ent.Comp.ConfirmSound), ent);
        UpdateUi(ent, user);
    }

    #endregion
}
