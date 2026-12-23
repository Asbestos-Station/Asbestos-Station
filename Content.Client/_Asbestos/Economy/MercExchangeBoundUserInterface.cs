using Content.Shared._Asbestos.Economy;
using Robust.Client.UserInterface;

namespace Content.Client._Asbestos.Economy;

public sealed class MercExchangeBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private MercExchangeMenu? _menu;

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<MercExchangeMenu>();
        _menu.OnBuy += () => SendMessage(new MercExchangeBuyMessage());
        _menu.OnSell += amount => SendMessage(new MercExchangeSellMessage(amount));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is MercExchangeBoundUserInterfaceState exchangeState)
            _menu?.UpdateState(exchangeState);
    }
}
