using Content.Shared.Containers.ItemSlots;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Asbestos.Economy;

/// <summary>
/// an exchange terminal: converts the station currency (spesos) into merc credits and back,
/// at server-configured rates and per-character per-round caps. All math happens on the server
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MercExchangeComponent : Component
{
    public const string SpesoSlotId = "merc-exchange-speso-slot";

    /// <summary>where spesos are inserted to buy merc credits</summary>
    [DataField]
    public ItemSlot SpesoSlot = new();

    [DataField]
    public SoundSpecifier ErrorSound = new SoundPathSpecifier("/Audio/Effects/Cargo/buzz_sigh.ogg");

    [DataField]
    public SoundSpecifier ConfirmSound = new SoundPathSpecifier("/Audio/Effects/Cargo/ping.ogg");
}

[Serializable, NetSerializable]
public enum MercExchangeUiKey : byte
{
    Key,
}

/// <param name="HasAccount">false if the user has no loaded merc account (e.g. not a spawned character)</param>
/// <param name="InsertedSpesos">spesos in the slot, -1 if the slot holds something that is not spesos</param>
/// <param name="BuyRemaining">merc credits the user may still buy this round, -1 = unlimited</param>
/// <param name="SellRemaining">merc credits the user may still sell this round, -1 = unlimited</param>
[Serializable, NetSerializable]
public sealed class MercExchangeBoundUserInterfaceState(
    bool enabled,
    bool hasAccount,
    int balance,
    int insertedSpesos,
    int buyRate,
    int sellRate,
    int buyRemaining,
    int sellRemaining) : BoundUserInterfaceState
{
    public readonly bool Enabled = enabled;
    public readonly bool HasAccount = hasAccount;
    public readonly int Balance = balance;
    public readonly int InsertedSpesos = insertedSpesos;
    public readonly int BuyRate = buyRate;
    public readonly int SellRate = sellRate;
    public readonly int BuyRemaining = buyRemaining;
    public readonly int SellRemaining = sellRemaining;
}

/// <summary>convert the inserted spesos into merc credits (as many as rate and cap allow, the rest stays inserted)</summary>
[Serializable, NetSerializable]
public sealed class MercExchangeBuyMessage : BoundUserInterfaceMessage;

/// <summary>sell this many merc credits from the user's account for spesos</summary>
[Serializable, NetSerializable]
public sealed class MercExchangeSellMessage(int amount) : BoundUserInterfaceMessage
{
    public readonly int Amount = amount;
}
