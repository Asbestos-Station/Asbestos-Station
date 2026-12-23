using Content.Shared._Asbestos.ShipSave;
using Robust.Client.UserInterface;

namespace Content.Client._Asbestos.ShipSave;

/// <summary>the crew access screen of an owned ship's shuttle console</summary>
public sealed class ShipCrewBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ShipCrewMenu? _menu;

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<ShipCrewMenu>();
        _menu.OnGrant += person => SendMessage(new ShipCrewGrantMessage(person));
        _menu.OnRevoke += crewId => SendMessage(new ShipCrewRevokeMessage(crewId));
        _menu.OnSetLocked += locked => SendMessage(new ShipCrewSetLockedMessage(locked));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is ShipCrewBoundUserInterfaceState crewState)
            _menu?.UpdateState(crewState);
    }
}
