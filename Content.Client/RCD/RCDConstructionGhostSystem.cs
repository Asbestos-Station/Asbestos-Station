// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Hands.Systems;
using Content.Shared.Atmos.Components; // Asbestos
using Content.Shared.Atmos.EntitySystems; // Asbestos
using Content.Shared.Interaction;
using Content.Shared.RCD;
using Content.Shared.RCD.Components;
using Content.Shared.RCD.Systems; // Asbestos
using Robust.Client.Placement;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client.RCD;

/// <summary>
/// System for handling structure ghost placement in places where RCD can create objects.
/// </summary>
public sealed class RCDConstructionGhostSystem : EntitySystem
{
    private const string PlacementMode = nameof(AlignRCDConstruction);

    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly IPlacementManager _placementManager = default!;
    [Dependency] private readonly IPrototypeManager _protoManager = default!;
    [Dependency] private readonly HandsSystem _hands = default!;

    [Dependency] private readonly SharedAtmosPipeLayersSystem _pipeLayers = default!; // Asbestos

    private Direction _placementDirection = default;

    // Asbestos start
    private AtmosPipeLayer _mouseLayer;
    private (EntityUid Rcd, AtmosPipeLayer Layer)? _sentLayer;

    private EntityUid? Preview => (_placementManager as PlacementManager)?.CurrentPlacementOverlayEntity;

    /// <summary>
    /// whether the thing that is about to be built can go on different pipe layers
    /// </summary>
    public bool HasLayers => Preview is { } ghost
        && TryComp<AtmosPipeLayersComponent>(ghost, out var layers)
        && RCDSystem.SupportsLayers(layers);

    /// <summary>
    /// the pipe layer it would be built on
    /// </summary>
    public AtmosPipeLayer Layer => HasLayers ? _mouseLayer : AtmosPipeLayer.Primary;

    public void SetLayer(AtmosPipeLayer layer)
    {
        _mouseLayer = layer;
    }

    private void UpdateLayer(EntityUid rcd)
    {
        var layer = Layer;
        if (Preview is { } ghost
            && TryComp<AtmosPipeLayersComponent>(ghost, out var layers)
            && layers.CurrentPipeLayer != layer)
            _pipeLayers.SetPipeLayer((ghost, layers), layer);

        if (_sentLayer == (rcd, layer))
            return;

        _sentLayer = (rcd, layer);
        RaiseNetworkEvent(new RCDConstructionGhostLayerEvent(GetNetEntity(rcd), layer));
    }
    // Asbestos end

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Get current placer data
        var placerEntity = _placementManager.CurrentPermission?.MobUid;
        var placerProto = _placementManager.CurrentPermission?.EntityType;
        var placerIsRCD = HasComp<RCDComponent>(placerEntity);

        // Exit if erasing or the current placer is not an RCD (build mode is active)
        if (_placementManager.Eraser || (placerEntity != null && !placerIsRCD))
            return;

        // Determine if player is carrying an RCD in their active hand
        if (_playerManager.LocalSession?.AttachedEntity is not { } player)
            return;

        var heldEntity = _hands.GetActiveItem(player);

        // Don't open the placement overlay for client-side RCDs.
        // This may happen when predictively spawning one in your hands.
        if (heldEntity != null && IsClientSide(heldEntity.Value))
            return;

        if (!TryComp<RCDComponent>(heldEntity, out var rcd))
        {
            // If the player was holding an RCD, but is no longer, cancel placement
            if (placerIsRCD)
                _placementManager.Clear();

            return;
        }
        var prototype = _protoManager.Index(rcd.ProtoId);

        // Update the direction the RCD prototype based on the placer direction
        if (_placementDirection != _placementManager.Direction)
        {
            _placementDirection = _placementManager.Direction;
            RaiseNetworkEvent(new RCDConstructionGhostRotationEvent(GetNetEntity(heldEntity.Value), _placementDirection));
        }

        // If the placer has not changed, exit
        if (heldEntity == placerEntity && prototype.Prototype == placerProto)
        {
            UpdateLayer(heldEntity.Value); // Asbestos
            return;
        }

        // Create a new placer
        var newObjInfo = new PlacementInformation
        {
            MobUid = heldEntity.Value,
            PlacementOption = PlacementMode,
            EntityType = prototype.Prototype,
            Range = (int)Math.Ceiling(SharedInteractionSystem.InteractionRange),
            IsTile = (prototype.Mode == RcdMode.ConstructTile),
            UseEditorContext = false,
        };

        _placementManager.Clear();
        _placementManager.BeginPlacing(newObjInfo);
    }
}
