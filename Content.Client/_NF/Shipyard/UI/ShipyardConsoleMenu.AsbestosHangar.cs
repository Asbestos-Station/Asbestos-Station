using Content.Shared._Asbestos.Economy;
using Content.Shared._Asbestos.ShipSave;

namespace Content.Client._NF.Shipyard.UI;

// Asbestos: ship storage
public sealed partial class ShipyardConsoleMenu
{
    public event Action? OnStoreShip;
    public event Action<int>? OnRetrieveShip;

    private int _hangarCount;
    private bool _hasCard;
    private bool _hasDeed;

    private void InitializeHangar()
    {
        StoreShipButton.OnPressed += _ => OnStoreShip?.Invoke();
        RetrieveShipButton.OnPressed += _ =>
        {
            if (_hangarCount > 0)
                OnRetrieveShip?.Invoke(HangarShips.SelectedId);
        };
        HangarShips.OnItemSelected += args => HangarShips.SelectId(args.Id);
    }

    public void UpdateHangar(ShipyardConsoleHangarMessage message)
    {
        HangarContainer.Visible = true;
        HangarLabel.Text = Loc.GetString("asbestos-hangar-label", ("used", message.Ships.Count), ("slots", message.Slots));
        HangarShips.Clear();
        foreach (var ship in message.Ships)
        {
            HangarShips.AddItem(Loc.GetString("asbestos-hangar-entry", ("name", ship.Name), ("value", MercCurrency.Format(ship.Value))), ship.Id);
        }

        _hangarCount = message.Ships.Count;
        if (_hangarCount == 0)
            HangarShips.AddItem(Loc.GetString("asbestos-hangar-empty"), 0);
        UpdateHangarButtons(_hasCard, _hasDeed);
    }

    private void UpdateHangarButtons(bool card, bool deed)
    {
        (_hasCard, _hasDeed) = (card, deed);
        StoreShipButton.Disabled = !deed;
        RetrieveShipButton.Disabled = !card || deed || _hangarCount == 0;
    }
}
