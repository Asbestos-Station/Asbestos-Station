using System.Linq;
using Content.Server._NF.GameRule;
using Content.Server._NF.GameTicking.Events;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Maps;
using Content.Server.Station.Systems;
using Content.Server.Worldgen.Prototypes;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Sector;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Server._Asbestos.Sector;

/// <summary>
/// generates the mercenary sector on its own map beside the station: the outpost, Frontier's points of interest and
/// the debris field. The station round itself is untouched
/// </summary>
public sealed partial class SectorSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private PointOfInterestSystem _poi = default!;
    [Dependency] private SectorComponentsSystem _components = default!;
    [Dependency] private SectorShuttleLinkSystem _shuttleLink = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private static readonly ProtoId<WorldgenConfigPrototype> Worldgen = "NFDefault";

    /// <summary>the sector's map this round, or <see cref="MapId.Nullspace"/> if there is none</summary>
    [ViewVariables]
    public MapId SectorMap { get; private set; } = MapId.Nullspace;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LoadingMapsEvent>(OnLoadingMaps);
        SubscribeLocalEvent<PostGameMapLoad>(OnMapLoaded, after: [typeof(StationSystem)]);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => SectorMap = MapId.Nullspace);
    }

    private void OnLoadingMaps(LoadingMapsEvent ev)
    {
        if (!_cfg.GetCVar(AsbestosCVars.SectorEnabled) || ev.Maps.Count == 0)
            return;

        var id = _cfg.GetCVar(AsbestosCVars.SectorOutpost);
        if (!_proto.TryIndex<GameMapPrototype>(id, out var outpost))
        {
            Log.Error($"asbestos.sector.outpost is '{id}', which is not a game map; no sector this round");
            return;
        }

        // never first: the first map is the crew's station
        if (!ev.Maps.Contains(outpost))
            ev.Maps.Add(outpost);
    }

    private void OnMapLoaded(PostGameMapLoad ev)
    {
        if (SectorMap != MapId.Nullspace
            || !_cfg.GetCVar(AsbestosCVars.SectorEnabled)
            || ev.GameMap.ID != _cfg.GetCVar(AsbestosCVars.SectorOutpost))
            return;

        SectorMap = ev.Map;
        EnsureComp<SectorMapComponent>(_map.GetMap(ev.Map));
        if (_cfg.GetCVar(AsbestosCVars.SectorPointsOfInterest))
            GeneratePointsOfInterest(ev.Map);
    }

    private void GeneratePointsOfInterest(MapId map)
    {
        var groups = _proto.EnumeratePrototypes<PointOfInterestPrototype>()
            .Where(p => p.SpawnGamePreset.Length == 0 || p.SpawnGamePreset.Contains(PointOfInterestSystem.SectorPreset))
            .GroupBy(p => p.SpawnGroup)
            .ToDictionary(g => g.Key, g => g.ToList());

        List<PointOfInterestPrototype> Take(string group)
        {
            return groups.Remove(group, out var list) ? list : new List<PointOfInterestPrototype>();
        }

        _poi.GenerateDepots(map, Take("CargoDepot"), out var depots);
        _poi.GenerateMarkets(map, Take("MarketStation"), out var markets);
        _poi.GenerateRequireds(map, Take("Required"), out var required);
        _poi.GenerateOptionals(map, Take("Optional"), out var optional);
        _poi.GenerateUniques(map, groups, out var unique);

        Log.Info($"Sector generated on map {map}: {depots.Count} depots, {markets.Count} markets, " +
                 $"{required.Count} required, {optional.Count} optional and {unique.Count} unique points of interest");
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        if (!_map.TryGetMap(SectorMap, out var mapUid))
            return;

        _components.Apply(mapUid.Value);

        // the game ticker only initializes the station's map
        _map.InitializeMap(SectorMap);

        if (_cfg.GetCVar(AsbestosCVars.SectorDebris))
            _proto.Index(Worldgen).Apply(mapUid.Value, _serialization, EntityManager);

        _shuttleLink.AddStationStop();

        // Frontier systems (dead drops, public transit) finish their setup on this
        RaiseLocalEvent(EntityUid.Invalid, new StationsGeneratedEvent(), broadcast: true);
    }
}
