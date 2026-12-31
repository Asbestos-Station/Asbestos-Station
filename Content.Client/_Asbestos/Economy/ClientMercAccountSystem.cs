using Content.Shared._Asbestos.Economy;

namespace Content.Client._Asbestos.Economy;

public sealed class ClientMercAccountSystem : EntitySystem
{
    public int? Balance { get; private set; }
    public event Action<int?>? OnBalanceChanged;

    /// <summary>
    /// balances of all of our characters by slot, for the lobby
    /// </summary>
    private Dictionary<int, int> _characterBalances = new();
    public event Action? OnCharacterBalancesChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MercBalanceUpdatedEvent>(OnBalanceUpdated);
        SubscribeNetworkEvent<CharacterBalancesEvent>(OnCharacterBalances);
    }

    private void OnBalanceUpdated(MercBalanceUpdatedEvent ev)
    {
        Balance = ev.Balance;
        OnBalanceChanged?.Invoke(ev.Balance);
    }

    private void OnCharacterBalances(CharacterBalancesEvent ev)
    {
        _characterBalances = ev.Balances;
        OnCharacterBalancesChanged?.Invoke();
    }

    public void RequestCharacterBalances()
    {
        RaiseNetworkEvent(new RequestCharacterBalancesEvent());
    }

    /// <summary>
    /// null while the server hasn't answered yet
    /// </summary>
    public int? GetCharacterBalance(int slot)
    {
        return _characterBalances.TryGetValue(slot, out var balance) ? balance : null;
    }
}
