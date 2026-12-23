using Content.Server._NF.Salvage;
using Content.Server.StationEvents.Events;
using Content.Server.Worldgen.Components.GC;
using Robust.Shared.Map.Components;

namespace Content.Server._Asbestos.Worldgen;

/// <summary>
/// makes debris cleanup safe: anyone still aboard a debris grid when it is deleted is left floating in space instead
/// of being deleted with it, and mobs tied to that grid go with it
/// (Frontier does this inside a patched LocalityLoaderSystem.)
/// </summary>
public sealed partial class DebrisCleanupSystem : EntitySystem
{
    [Dependency] private LinkedLifecycleGridSystem _linkedLifecycleGrid = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GCAbleObjectComponent, EntityTerminatingEvent>(OnDebrisTerminating);
    }

    private void OnDebrisTerminating(Entity<GCAbleObjectComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!HasComp<MapGridComponent>(ent))
            return;

        // the whole map is going away (round restart): nobody needs saving
        if (Transform(ent).MapUid is not { } map || TerminatingOrDeleted(map))
            return;

        var query = AllEntityQuery<NFSalvageMobRestrictionsComponent>();
        while (query.MoveNext(out var uid, out var restricted))
        {
            if (restricted.LinkedGridEntity == ent.Owner)
                QueueDel(uid);
        }

        // the grid is already being deleted, so only move the players off it
        _linkedLifecycleGrid.UnparentPlayersFromGrid(grid: ent, deleteGrid: false, ignoreLifeStage: true);
    }
}
