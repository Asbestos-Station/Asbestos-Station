using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleSystem
{
    /// <summary>
    /// finds a free spot beside <paramref name="target"/> for the shuttle. the coordinates are on the map, so an FTL
    /// there parks the shuttle instead of docking it
    /// </summary>
    public bool TryGetFTLProximityOnMap(EntityUid shuttle, EntityUid target, out EntityCoordinates coordinates, out Angle angle)
    {
        return TryGetFTLProximity(shuttle, new EntityCoordinates(target, Vector2.Zero), out coordinates, out angle);
    }
}
