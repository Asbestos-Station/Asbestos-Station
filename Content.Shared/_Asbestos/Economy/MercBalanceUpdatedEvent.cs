using Robust.Shared.Serialization;

namespace Content.Shared._Asbestos.Economy;

[Serializable, NetSerializable]
public sealed class MercBalanceUpdatedEvent(int? balance) : EntityEventArgs
{
    public readonly int? Balance = balance;
}