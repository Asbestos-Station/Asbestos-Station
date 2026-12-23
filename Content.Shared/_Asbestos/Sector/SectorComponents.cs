using Robust.Shared.GameStates;

namespace Content.Shared._Asbestos.Sector;

/// <summary>
/// marks a station entity (outpost, point of interest, player ship) as part of the mercenary sector
/// <see cref="Content.Shared.Station.SharedStationSystem.GetStations"/> and round-start spawning skip these, so
/// events, antagonists and objectives keep targeting the crew's station. Sector jobs are late-join only
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SectorStationComponent : Component;

/// <summary>
/// marks the map the mercenary sector is on
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SectorMapComponent : Component;

/// <summary>
/// marks one end of the portal between the crew's station and the sector's outpost
/// the server links the two ends at round start
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SectorTeleporterComponent : Component;
