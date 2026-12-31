// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Gameplay;
using Content.Client.Hands.Systems;
using Content.Shared.Atmos.Components; // Asbestos
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.RCD.Components;
using Content.Shared.RCD.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Placement;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client.RCD;

public sealed class AlignRCDConstruction : PlacementMode
{
    [Dependency] private readonly IEntityManager _entityManager = default!;
    private readonly SharedMapSystem _mapSystem;
    private readonly HandsSystem _handsSystem;
    private readonly RCDSystem _rcdSystem;
    private readonly SharedTransformSystem _transformSystem;
    private readonly RCDConstructionGhostSystem _ghostSystem; // Asbestos
    [Dependency] private readonly IEyeManager _eyeManager = default!; // Asbestos
    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly IStateManager _stateManager = default!;

    private const float SearchBoxSize = 2f;
    private const float PlaceColorBaseAlpha = 0.5f;

    // Asbestos start - same values as in AlignAtmosPipeLayers, so the RPD feels like building by hand
    private const float MouseDeadzoneRadius = 0.25f;
    private const float GuideRadius = 0.1f;
    private const float GuideOffset = 0.21875f;
    private static readonly Color GuideColor = new(0, 0, 0.5785f);
    // Asbestos end

    private EntityCoordinates _unalignedMouseCoords = default;

    /// <summary>
    /// This placement mode is not on the engine because it is content specific (i.e., for the RCD)
    /// </summary>
    public AlignRCDConstruction(PlacementManager pMan) : base(pMan)
    {
        IoCManager.InjectDependencies(this);
        _mapSystem = _entityManager.System<SharedMapSystem>();
        _handsSystem = _entityManager.System<HandsSystem>();
        _rcdSystem = _entityManager.System<RCDSystem>();
        _transformSystem = _entityManager.System<SharedTransformSystem>();
        _ghostSystem = _entityManager.System<RCDConstructionGhostSystem>(); // Asbestos

        ValidPlaceColor = ValidPlaceColor.WithAlpha(PlaceColorBaseAlpha);
    }

    public override void AlignPlacementMode(ScreenCoordinates mouseScreen)
    {
        _unalignedMouseCoords = ScreenToCursorGrid(mouseScreen);
        MouseCoords = _unalignedMouseCoords.AlignWithClosestGridTile(SearchBoxSize, _entityManager);

        var gridId = _transformSystem.GetGrid(MouseCoords);

        if (!_entityManager.TryGetComponent<MapGridComponent>(gridId, out var mapGrid))
            return;

        CurrentTile = _mapSystem.GetTileRef(gridId.Value, mapGrid, MouseCoords);

        float tileSize = mapGrid.TileSize;
        GridDistancing = tileSize;

        if (pManager.CurrentPermission!.IsTile)
        {
            MouseCoords = new EntityCoordinates(MouseCoords.EntityId, new Vector2(CurrentTile.X + tileSize / 2,
                CurrentTile.Y + tileSize / 2));
        }
        else
        {
            MouseCoords = new EntityCoordinates(MouseCoords.EntityId, new Vector2(CurrentTile.X + tileSize / 2 + pManager.PlacementOffset.X,
                CurrentTile.Y + tileSize / 2 + pManager.PlacementOffset.Y));
        }

        UpdateLayer(gridId.Value); // Asbestos
    }

    // Asbestos start
    /// <summary>
    /// picks the pipe layer from the position of the mouse within the tile
    /// </summary>
    private void UpdateLayer(EntityUid grid)
    {
        var diff = _unalignedMouseCoords.Position - MouseCoords.Position;
        var layer = AtmosPipeLayer.Primary;

        if (diff.Length() > MouseDeadzoneRadius)
        {
            var angle = new Angle(diff) + _eyeManager.CurrentEye.Rotation + _transformSystem.GetWorldRotation(grid) + Math.PI / 2;
            layer = angle.GetCardinalDir() is Direction.North or Direction.East ? AtmosPipeLayer.Secondary : AtmosPipeLayer.Tertiary;
        }

        _ghostSystem.SetLayer(layer);
    }

    private void DrawLayerGuide(in OverlayDrawArgs args)
    {
        if (!_ghostSystem.HasLayers
            || _transformSystem.GetGrid(MouseCoords) is not { } gridUid
            || !_entityManager.TryGetComponent<MapGridComponent>(gridUid, out var grid))
            return;

        var gridRotation = _transformSystem.GetWorldRotation(gridUid);
        var center = _mapSystem.LocalToWorld(gridUid, grid, MouseCoords.Position);
        var direction = (_eyeManager.CurrentEye.Rotation + gridRotation + Math.PI / 2).GetCardinalDir();
        var multi = direction is Direction.North or Direction.South ? -1f : 1f;
        var offset = gridRotation.RotateVec(new Vector2(multi * GuideOffset, GuideOffset));

        args.WorldHandle.DrawCircle(center, GuideRadius, GuideColor);
        args.WorldHandle.DrawCircle(center + offset, GuideRadius, GuideColor);
        args.WorldHandle.DrawCircle(center - offset, GuideRadius, GuideColor);
    }
    // Asbestos end

    public override void Render(in OverlayDrawArgs args)
    {
        var uid = pManager.CurrentPlacementOverlayEntity;
        if (!_entityManager.TryGetComponent(uid, out SpriteComponent? sprite) || !sprite.Visible)
            return;

        DrawLayerGuide(args); // Asbestos

        var locations = pManager.PlacementType switch
        {
            PlacementManager.PlacementTypes.Line => LineCoordinates(),
            PlacementManager.PlacementTypes.Grid => GridCoordinates(),
            _ => SingleCoordinate(),
        };

        var dirAng = pManager.Direction.ToAngle();
        var eyeRot = args.Viewport.Eye?.Rotation ?? default;
        var spriteSys = _entityManager.System<SpriteSystem>();
        foreach (var coordinate in locations)
        {
            if (!coordinate.IsValid(_entityManager))
                return;

            var worldPos = _transformSystem.ToMapCoordinates(coordinate).Position;
            worldPos = args.Viewport.LocalToWorld(args.Viewport.WorldToLocal(worldPos).Rounded()).Position;
            var worldRot = _transformSystem.GetWorldRotation(coordinate.EntityId) + dirAng;

            sprite.Color = IsValidPosition(coordinate) ? ValidPlaceColor : InvalidPlaceColor;
            spriteSys.RenderSprite((uid.Value, sprite), args.WorldHandle, eyeRot, worldRot, worldPos);
        }
    }

    public override bool IsValidPosition(EntityCoordinates position)
    {
        var player = _playerManager.LocalSession?.AttachedEntity;

        // If the destination is out of interaction range, set the placer alpha to zero
        if (!_entityManager.TryGetComponent<TransformComponent>(player, out var xform))
            return false;

        if (!_transformSystem.InRange(xform.Coordinates, position, SharedInteractionSystem.InteractionRange))
        {
            InvalidPlaceColor = InvalidPlaceColor.WithAlpha(0);
            return false;
        }

        // Otherwise restore the alpha value
        else
        {
            InvalidPlaceColor = InvalidPlaceColor.WithAlpha(PlaceColorBaseAlpha);
        }

        // Determine if player is carrying an RCD in their active hand
        if (!_handsSystem.TryGetActiveItem(player.Value, out var heldEntity))
            return false;

        if (!_entityManager.TryGetComponent<RCDComponent>(heldEntity, out var rcd))
            return false;

        var gridUid = _transformSystem.GetGrid(position);
        if (!_entityManager.TryGetComponent<MapGridComponent>(gridUid, out var mapGrid))
            return false;
        var tile = _mapSystem.GetTileRef(gridUid.Value, mapGrid, position);
        var posVector = _mapSystem.TileIndicesFor(gridUid.Value, mapGrid, position);

        // Determine if the user is hovering over a target
        var currentState = _stateManager.CurrentState;

        if (currentState is not GameplayStateBase screen)
            return false;

        var target = screen.GetClickedEntity(_transformSystem.ToMapCoordinates(_unalignedMouseCoords));

        // Determine if the RCD operation is valid or not
        if (!_rcdSystem.IsRCDOperationStillValid(heldEntity.Value, rcd, gridUid.Value, mapGrid, tile, posVector, rcd.ConstructionDirection, _ghostSystem.Layer, target, player.Value, false)) // Asbestos - direction, layer
            return false;

        return true;
    }
}