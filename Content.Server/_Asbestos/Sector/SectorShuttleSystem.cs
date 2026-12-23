using Content.Shared._Asbestos.CCVar;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shuttles;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;

namespace Content.Server._Asbestos.Sector;

/// <summary>
/// gives player-owned ships an FTL drive that works for sector travel: long range, and able to jump within one map
/// (this repo's default drive can do neither)
/// </summary>
public sealed partial class SectorShuttleSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleDeedComponent, ComponentAdd>(OnDeedAdded);
    }

    private void OnDeedAdded(Entity<ShuttleDeedComponent> ent, ref ComponentAdd args)
    {
        // deeds are put on both the ship and the owner's ID card
        if (!HasComp<MapGridComponent>(ent))
            return;

        var drive = EnsureComp<FTLDriveComponent>(ent);
        drive.Data.Range = _cfg.GetCVar(AsbestosCVars.SectorShipFtlRange);
        drive.Data.FTLToSameMap = true;
        Dirty(ent, drive);
    }
}
