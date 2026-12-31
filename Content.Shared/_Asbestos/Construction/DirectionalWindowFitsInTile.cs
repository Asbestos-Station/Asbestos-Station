using Content.Shared.Construction;
using Content.Shared.Construction.Conditions;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Tag;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.Shared._Asbestos.Construction;

/// <summary>
/// like <see cref="EmptyOrWindowValidInTile"/> together with <see cref="NoWindowsInTile"/>, but directional windows on
/// the other edges of the tile are fine
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class DirectionalWindowFitsInTile : IConstructionCondition
{
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    private readonly EmptyOrWindowValidInTile _validTile = new();
    private readonly NoWindowsInTile _noWindows = new();

    public bool Condition(EntityUid user, EntityCoordinates location, Direction direction)
    {
        var entMan = IoCManager.Resolve<IEntityManager>();
        var windows = entMan.System<DirectionalWindowSystem>();
        var tags = entMan.System<TagSystem>();

        if (!entMan.System<TurfSystem>().TryGetTileRef(location, out var tile)
            || !entMan.TryGetComponent(tile.Value.GridUid, out MapGridComponent? grid))
            return false;

        var others = new List<EntityUid>();
        var hasDirectional = false;
        foreach (var ent in entMan.System<SharedMapSystem>().GetAnchoredEntities(tile.Value.GridUid, grid, tile.Value.GridIndices))
        {
            if (!windows.IsDirectionalWindow(ent))
            {
                others.Add(ent);
                continue;
            }

            if (windows.GetEdge(ent) == direction)
                return false;

            hasDirectional = true;
        }

        if (!hasDirectional)
            return _validTile.Condition(user, location, direction) && _noWindows.Condition(user, location, direction);

        var blocked = false;
        var windowBase = false;
        foreach (var ent in others)
        {
            if (tags.HasTag(ent, WindowTag))
                return false;

            windowBase |= entMan.HasComponent<SharedCanBuildWindowOnTopComponent>(ent);
            blocked |= IsImpassable(entMan, ent);
        }

        return windowBase || !blocked;
    }

    private static bool IsImpassable(IEntityManager entMan, EntityUid uid)
    {
        if (!entMan.TryGetComponent(uid, out FixturesComponent? fixtures))
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard && (fixture.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
                return true;
        }

        return false;
    }

    public ConstructionGuideEntry GenerateGuideEntry()
    {
        return new ConstructionGuideEntry
        {
            Localization = "construction-step-condition-directional-window-fits-in-tile",
        };
    }
}
