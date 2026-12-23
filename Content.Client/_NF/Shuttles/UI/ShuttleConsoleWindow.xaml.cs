// SPDX-License-Identifier: AGPL-3.0-or-later

// New Frontiers - This file is licensed under AGPLv3
// Copyright (c) 2024 New Frontiers Contributors
// See AGPLv3.txt for details.
using Content.Shared._NF.Shuttles.Events;

namespace Content.Client.Shuttles.UI;

public sealed partial class ShuttleConsoleWindow
{
    public event Action<NetEntity?, InertiaDampeningMode>? OnInertiaDampeningModeChanged;

    public event Action<string>? OnNetworkPortButtonPressed;
    public event Action<NetEntity?, Content.Shared.Shuttles.Components.ServiceFlags>? OnServiceFlagsChanged; // Frontier
    public event Action<NetEntity?, System.Numerics.Vector2>? OnSetTargetCoordinates; // Frontier
    public event Action<NetEntity?, bool>? OnSetHideTarget; // Frontier

    private void NfInitialize()
    {
        NavContainer.OnInertiaDampeningModeChanged += (entity, mode) =>
        {
            OnInertiaDampeningModeChanged?.Invoke(entity, mode);
        };

        // Frontier: service flags, settable target
        NavContainer.OnServiceFlagsChanged += (entity, flags) => OnServiceFlagsChanged?.Invoke(entity, flags);
        NavContainer.OnSetTargetCoordinates += (entity, position) => OnSetTargetCoordinates?.Invoke(entity, position);
        NavContainer.OnSetHideTarget += (entity, hide) => OnSetHideTarget?.Invoke(entity, hide);
        // End Frontier

        NavContainer.OnNetworkPortButtonPressed += (sourcePort) =>
        {
            OnNetworkPortButtonPressed?.Invoke(sourcePort);
        };
    }
}
