using Robust.Shared.Serialization;

namespace Content.Shared._Asbestos.Economy;

/// <summary>
/// a client in the lobby wants to know how much money its characters have
/// </summary>
[Serializable, NetSerializable]
public sealed class RequestCharacterBalancesEvent : EntityEventArgs;

/// <summary>
/// merc balance of every character of a player, by character slot
/// </summary>
[Serializable, NetSerializable]
public sealed class CharacterBalancesEvent(Dictionary<int, int> balances) : EntityEventArgs
{
    public readonly Dictionary<int, int> Balances = balances;
}
