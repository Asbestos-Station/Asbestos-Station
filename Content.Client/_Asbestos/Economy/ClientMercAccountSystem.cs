using Content.Shared._Asbestos.Economy;

namespace Content.Client._Asbestos.Economy;

public sealed class ClientMercAccountSystem : EntitySystem
{
    public int? Balance { get; private set; }
    public event Action<int?>? OnBalanceChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MercBalanceUpdatedEvent>(OnBalanceUpdated);
    }

    private void OnBalanceUpdated(MercBalanceUpdatedEvent ev)
    {
        Balance = ev.Balance;
        OnBalanceChanged?.Invoke(ev.Balance);
    }
}