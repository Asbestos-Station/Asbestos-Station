using Content.Server._NF.PublicTransit;
using Content.Server._NF.PublicTransit.Prototypes;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._Asbestos.Sector;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Asbestos.Sector;

/// <summary>
/// puts the crew's station on the shuttle line to the outpost. the outpost is frontier's bus depot, so it's on every
/// route already, the station just needs to be added as the other stop
/// </summary>
public sealed class SectorShuttleLinkSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private PublicTransitSystem _transit = default!;
    [Dependency] private StationSystem _station = default!;

    public static readonly ProtoId<PublicTransitRoutePrototype> Route = "AsbestosStationLink";

    /// <summary>
    /// adds the station's main grid as a stop. has to run before the buses get set up
    /// </summary>
    /// <returns>the grid the shuttle stops at, or null if the station has none</returns>
    public EntityUid? AddStationStop()
    {
        var query = AllEntityQuery<StationDataComponent>();
        while (query.MoveNext(out var uid, out var data))
        {
            if (HasComp<SectorStationComponent>(uid)
                || _station.GetLargestGrid((uid, data)) is not { } grid
                || Transform(grid).MapID != _ticker.DefaultMap)
                continue;

            // after the outpost, which the depot puts first
            _transit.AddStop(grid, Route, 1);
            Log.Info($"Added {ToPrettyString(grid)} to the station shuttle line");
            return grid;
        }

        Log.Warning("Found no station grid for the station shuttle line");
        return null;
    }
}
