using Content.Client.VendingMachines;
using Content.Client._Funkystation.VendingMachines;
using Content.Shared._Asbestos.Sector;
using Content.Shared.VendingMachines;
using Robust.Client.GameObjects;

namespace Content.Client._Asbestos.Sector;

/// <summary>redraws an open vending window once the server has sent the machine's prices</summary>
public sealed class SectorVendingSystem : EntitySystem
{
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SectorVendingComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<SectorVendingComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_ui.TryGetOpenUi<BoundUserInterface>(ent.Owner, VendingMachineUiKey.Key, out var bui) && bui is IVendingMachineBoundUi vending)
            vending.Refresh();
    }
}
