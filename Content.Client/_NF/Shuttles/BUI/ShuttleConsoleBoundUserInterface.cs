// SPDX-License-Identifier: AGPL-3.0-or-later

// New Frontiers - This file is licensed under AGPLv3
// Copyright (c) 2024 New Frontiers Contributors
// See AGPLv3.txt for details.
using Content.Client.Shuttles.UI;
using Content.Shared._NF.Shuttles.Events;

namespace Content.Client.Shuttles.BUI;

public sealed partial class ShuttleConsoleBoundUserInterface
{
    private void NfOpen()
    {
        _window ??= new ShuttleConsoleWindow();
        _window.OnInertiaDampeningModeChanged += OnInertiaDampeningModeChanged;
        _window.OnNetworkPortButtonPressed += OnNetworkPortButtonPressed;
        _window.OnServiceFlagsChanged += OnServiceFlagsChanged; // Frontier
        _window.OnSetTargetCoordinates += OnSetTargetCoordinates; // Frontier
        _window.OnSetHideTarget += OnSetHideTarget; // Frontier
    }
    private void OnInertiaDampeningModeChanged(NetEntity? entityUid, InertiaDampeningMode mode)
    {
        SendMessage(new SetInertiaDampeningRequest
        {
            ShuttleEntityUid = entityUid,
            Mode = mode,
        });
    }

    // Frontier: service flags, settable target
    private void OnServiceFlagsChanged(NetEntity? entityUid, Content.Shared.Shuttles.Components.ServiceFlags flags)
    {
        SendMessage(new SetServiceFlagsRequest
        {
            ShuttleEntityUid = entityUid,
            ServiceFlags = flags,
        });
    }

    private void OnSetTargetCoordinates(NetEntity? entityUid, System.Numerics.Vector2 position)
    {
        SendMessage(new SetTargetCoordinatesRequest
        {
            ShuttleEntityUid = entityUid,
            TrackedPosition = position,
            TrackedEntity = NetEntity.Invalid
        });
    }

    private void OnSetHideTarget(NetEntity? entityUid, bool hide)
    {
        SendMessage(new SetHideTargetRequest
        {
            Hidden = hide
        });
    }
    // End Frontier

    private void OnNetworkPortButtonPressed(string sourcePort)
    {
        SendMessage(new ShuttlePortButtonPressedMessage
        {
            SourcePort = sourcePort,
        });
    }
}
