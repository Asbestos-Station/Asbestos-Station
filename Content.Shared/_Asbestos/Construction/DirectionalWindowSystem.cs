using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._Asbestos.Construction;

/// <summary>
/// directional windows only take up one edge of a tile, so several of them fit on the same tile as long as each one
/// sits on its own edge
/// </summary>
public sealed partial class DirectionalWindowSystem : EntitySystem
{
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> DirectionalWindowTag = "DirectionalWindow";

    public bool IsDirectionalWindow(EntityUid uid)
    {
        return _tag.HasTag(uid, DirectionalWindowTag);
    }

    public Direction GetEdge(EntityUid window)
    {
        return Transform(window).LocalRotation.GetCardinalDir();
    }

    /// <summary>
    /// true if both are directional windows that sit on different edges of their tile
    /// </summary>
    public bool OnDifferentEdges(EntityUid first, EntityUid second)
    {
        return IsDirectionalWindow(first) && IsDirectionalWindow(second) && GetEdge(first) != GetEdge(second);
    }
}
