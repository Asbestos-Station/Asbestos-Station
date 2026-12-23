using System.Diagnostics.CodeAnalysis;
using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Shared._Asbestos.Sector;
using Content.Shared.Gateway;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Pinpointer;
using Content.Shared.Teleportation.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Asbestos.Sector;

/// <summary>
/// links the sector outpost's teleporter to one on the crew's station, so players can walk between the two
/// </summary>
public sealed class SectorTeleporterSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private LinkedEntitySystem _linked = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly EntProtoId Teleporter = "AsbestosSectorTeleporter";
    private static readonly EntProtoId ArrivalsBeacon = "DefaultStationBeaconArrivals";

    /// <summary>how far from the arrivals beacon, in tiles, to look for floor for the station's teleporter</summary>
    private const int SearchRadius = 8;

    private const CollisionGroup Blocking = CollisionGroup.Impassable | CollisionGroup.HighImpassable
        | CollisionGroup.MidImpassable | CollisionGroup.LowImpassable;

    private readonly HashSet<EntityUid> _tileEntities = new();

    /// <summary>
    /// links the teleporter on <paramref name="sector"/> to the station's, spawning the station's if it has none
    /// </summary>
    /// <returns>the station's end and the outpost's end, or null if they could not be linked</returns>
    public (EntityUid Station, EntityUid Outpost)? Link(MapId sector)
    {
        var station = _ticker.DefaultMap;
        if (station == MapId.Nullspace || station == sector)
            return null;

        EntityUid? outpostEnd = null;
        EntityUid? stationEnd = null;
        var query = AllEntityQuery<SectorTeleporterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID == sector)
                outpostEnd ??= uid;
            else if (xform.MapID == station)
                stationEnd ??= uid;
        }

        if (outpostEnd == null)
        {
            Log.Info("The sector's outpost has no sector teleporter, so it is not linked to the station");
            return null;
        }

        stationEnd ??= SpawnStationEnd(station);
        if (stationEnd == null)
        {
            Log.Warning("Found no open floor near the station's arrivals for the sector teleporter");
            return null;
        }

        _linked.TryLink(stationEnd.Value, outpostEnd.Value);
        _appearance.SetData(stationEnd.Value, GatewayVisuals.Active, true);
        _appearance.SetData(outpostEnd.Value, GatewayVisuals.Active, true);
        Log.Info($"Linked the station's sector teleporter {ToPrettyString(stationEnd.Value)} at "
                 + $"{Transform(stationEnd.Value).Coordinates} to the outpost's {ToPrettyString(outpostEnd.Value)}");
        return (stationEnd.Value, outpostEnd.Value);
    }

    private EntityUid? SpawnStationEnd(MapId map)
    {
        if (!TryFindAnchor(map, out var grid, out var origin)
            || !TryFindFloor(grid.Value, origin.Value, out var tile))
            return null;

        return SpawnAttachedTo(Teleporter, _map.GridTileToLocal(grid.Value.Owner, grid.Value.Comp, tile.Value));
    }

    /// <summary>finds the arrivals beacon, or else a late-join spawn point, on the station's map</summary>
    private bool TryFindAnchor(MapId map,
        [NotNullWhen(true)] out Entity<MapGridComponent>? grid,
        [NotNullWhen(true)] out Vector2i? tile)
    {
        grid = null;
        tile = null;

        var beacons = AllEntityQuery<NavMapBeaconComponent, TransformComponent>();
        while (beacons.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID == map && MetaData(uid).EntityPrototype?.ID == ArrivalsBeacon.Id
                && TryTile(xform, out grid, out tile))
                return true;
        }

        var spawns = AllEntityQuery<SpawnPointComponent, TransformComponent>();
        while (spawns.MoveNext(out _, out var spawn, out var xform))
        {
            if (xform.MapID == map && spawn.SpawnType == SpawnPointType.LateJoin && TryTile(xform, out grid, out tile))
                return true;
        }

        return false;
    }

    private bool TryTile(TransformComponent xform,
        [NotNullWhen(true)] out Entity<MapGridComponent>? grid,
        [NotNullWhen(true)] out Vector2i? tile)
    {
        grid = null;
        tile = null;
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return false;

        grid = (gridUid, gridComp);
        tile = _map.TileIndicesFor(gridUid, gridComp, xform.Coordinates);
        return true;
    }

    /// <summary>
    /// picks a floor tile near <paramref name="origin"/> for the portal, out of the way of passers-by: it stands against
    /// a wall, never cuts a walkway in two, and goes in the most room-like spot (the most open floor around it), so
    /// rooms win over corridors. Ties go to the tile nearest the origin
    /// </summary>
    private bool TryFindFloor(Entity<MapGridComponent> grid, Vector2i origin, [NotNullWhen(true)] out Vector2i? best)
    {
        var open = new Dictionary<Vector2i, bool>();

        bool Open(Vector2i tile)
        {
            if (!open.TryGetValue(tile, out var value))
                open[tile] = value = IsOpen(grid, tile, allowSpawns: true);
            return value;
        }

        // if nothing fits, any open floor will do: a badly placed portal beats none
        best = PickFloor(grid, origin, Open, strict: true) ?? PickFloor(grid, origin, Open, strict: false);
        return best != null;
    }

    private Vector2i? PickFloor(Entity<MapGridComponent> grid, Vector2i origin, Func<Vector2i, bool> open, bool strict)
    {
        Vector2i? best = null;
        var bestScore = -1;
        var bestDistance = int.MaxValue;

        for (var x = -SearchRadius; x <= SearchRadius; x++)
        {
            for (var y = -SearchRadius; y <= SearchRadius; y++)
            {
                var tile = origin + new Vector2i(x, y);
                if (!open(tile) || !IsOpen(grid, tile, allowSpawns: false))
                    continue;

                if (strict && (!AgainstWall(tile, open) || SplitsWalkway(tile, open)))
                    continue;

                var score = 0;
                for (var nx = -2; nx <= 2; nx++)
                {
                    for (var ny = -2; ny <= 2; ny++)
                    {
                        if (open(tile + new Vector2i(nx, ny)))
                            score++;
                    }
                }

                var distance = x * x + y * y;
                if (score < bestScore || score == bestScore && distance >= bestDistance)
                    continue;

                best = tile;
                bestScore = score;
                bestDistance = distance;
            }
        }

        return best;
    }

    private static readonly Vector2i[] Orthogonal = [new(0, -1), new(1, 0), new(0, 1), new(-1, 0)];

    /// <summary>the eight neighbours of a tile, in order around it</summary>
    private static readonly Vector2i[] Ring =
        [new(-1, -1), new(0, -1), new(1, -1), new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0)];

    private static bool AgainstWall(Vector2i tile, Func<Vector2i, bool> open)
    {
        foreach (var dir in Orthogonal)
        {
            if (!open(tile + dir))
                return true;
        }

        return false;
    }

    /// <summary>
    /// whether blocking this tile would cut its open neighbours off from each other, as a portal in the middle of a
    /// corridor would. Goes round the eight neighbours counting separate stretches of open floor, stretches made of a
    /// lone corner tile don't count, since walls on both sides of a corner already close it off
    /// </summary>
    private static bool SplitsWalkway(Vector2i tile, Func<Vector2i, bool> open)
    {
        // start the walk at a closed neighbour so no stretch wraps around the end of the list
        var start = Array.FindIndex(Ring, dir => !open(tile + dir));
        if (start < 0)
            return false;

        var stretches = 0;
        var inStretch = false;
        var stretchHasSide = false;
        for (var i = 1; i <= Ring.Length; i++)
        {
            var dir = Ring[(start + i) % Ring.Length];
            if (open(tile + dir))
            {
                inStretch = true;
                stretchHasSide |= dir.X == 0 || dir.Y == 0;
                continue;
            }

            if (inStretch && stretchHasSide)
                stretches++;
            inStretch = false;
            stretchHasSide = false;
        }

        return stretches > 1;
    }

    /// <summary>
    /// whether a tile is walkable floor. Tiles with spawn points are left out unless allowed: anyone who spawned on
    /// the portal would be sent straight to the sector
    /// </summary>
    private bool IsOpen(Entity<MapGridComponent> grid, Vector2i tile, bool allowSpawns)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef)
            || _turf.IsSpace(tileRef)
            || _turf.IsTileBlocked(grid, tile, Blocking, grid.Comp))
            return false;

        _tileEntities.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, tile, _tileEntities, flags: LookupFlags.Static | LookupFlags.Sundries);
        foreach (var uid in _tileEntities)
        {
            if (HasComp<SectorTeleporterComponent>(uid))
                return false;

            if (!allowSpawns && (HasComp<SpawnPointComponent>(uid) || HasComp<ContainerSpawnPointComponent>(uid)))
                return false;
        }

        return true;
    }
}
