// SPDX-License-Identifier: AGPL-3.0-or-later

// New Frontiers - This file is licensed under AGPLv3
// Copyright (c) 2024 New Frontiers Contributors
// See AGPLv3.txt for details.
using System.Numerics;
using Content.Shared._NF.Shuttles.Events;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Shuttles.UI;

public sealed partial class NavScreen
{
    private readonly ButtonGroup _buttonGroup = new();
    public event Action<NetEntity?, InertiaDampeningMode>? OnInertiaDampeningModeChanged;

    public event Action<string>? OnNetworkPortButtonPressed;
    public event Action<NetEntity?, ServiceFlags>? OnServiceFlagsChanged; // Frontier
    public event Action<NetEntity?, Vector2>? OnSetTargetCoordinates; // Frontier
    public event Action<NetEntity?, bool>? OnSetHideTarget; // Frontier

    private bool _targetCoordsModified = false; // Frontier

    private void NfInitialize()
    {
        // Frontier - IFF search
        IffSearchCriteria.OnTextChanged += args => OnIffSearchChanged(args.Text);

        // Frontier - Maximum IFF Distance
        MaximumIFFDistanceValue.GetChild(0).GetChild(1).Margin = new Thickness(8, 0, 0, 0);
        MaximumIFFDistanceValue.OnValueChanged += args => OnRangeFilterChanged(args);

        DampenerOff.OnPressed += _ => SetDampenerMode(InertiaDampeningMode.Cruise);
        DampenerOn.OnPressed += _ => SetDampenerMode(InertiaDampeningMode.Dampen);
        AnchorOn.OnPressed += _ => SetDampenerMode(InertiaDampeningMode.Anchor);

        DampenerOff.Group = _buttonGroup;
        DampenerOn.Group = _buttonGroup;
        AnchorOn.Group = _buttonGroup;

        // Network Port Buttons
        DeviceButton1.OnPressed += _ => OnPortButtonPressed("SignalShuttleConsole1");
        DeviceButton2.OnPressed += _ => OnPortButtonPressed("SignalShuttleConsole2");
        DeviceButton3.OnPressed += _ => OnPortButtonPressed("SignalShuttleConsole3");
        DeviceButton4.OnPressed += _ => OnPortButtonPressed("SignalShuttleConsole4");

        // Send off a request to get the current dampening mode.
        _entManager.TryGetNetEntity(_shuttleEntity, out var shuttle);
        OnInertiaDampeningModeChanged?.Invoke(shuttle, InertiaDampeningMode.None);

        // Frontier: service flags, settable target
        ServiceFlagServices.OnPressed += _ => ToggleServiceFlags(ServiceFlags.Services);
        ServiceFlagTrade.OnPressed += _ => ToggleServiceFlags(ServiceFlags.Trade);
        ServiceFlagSocial.OnPressed += _ => ToggleServiceFlags(ServiceFlags.Social);

        TargetX.OnTextChanged += _ => _targetCoordsModified = true;
        TargetY.OnTextChanged += _ => _targetCoordsModified = true;
        TargetSet.OnPressed += _ => SetTargetCoords();
        TargetShow.OnPressed += _ => SetHideTarget(!TargetShow.Pressed);
        // End Frontier
    }

    private void OnPortButtonPressed(string sourcePort)
    {
        OnNetworkPortButtonPressed?.Invoke(sourcePort);
    }

    private void SetDampenerMode(InertiaDampeningMode mode)
    {
        NavRadar.DampeningMode = mode;
        _entManager.TryGetNetEntity(_shuttleEntity, out var shuttle);
        OnInertiaDampeningModeChanged?.Invoke(shuttle, mode);
    }

    private void NfUpdateState(NavInterfaceState state)
    {
        // Frontier: service flags, settable target
        ToggleServiceFlags(NavRadar.ServiceFlags, updateButtonsOnly: true);

        TargetShow.Pressed = !state.HideTarget;
        if (!_targetCoordsModified)
        {
            var target = state.Target ?? Vector2.Zero;
            TargetX.Text = target.X.ToString("F1");
            TargetY.Text = target.Y.ToString("F1");
        }
        // End Frontier

        DampenerOff.Pressed = NavRadar.DampeningMode == InertiaDampeningMode.Cruise;
        DampenerOn.Pressed = NavRadar.DampeningMode == InertiaDampeningMode.Dampen;
        AnchorOn.Pressed = NavRadar.DampeningMode == InertiaDampeningMode.Anchor;

        // Disable the Park button (AnchorOn) while in FTL, but keep other dampener buttons enabled
        if (NavRadar.InFtl)
        {
            AnchorOn.Disabled = true;
            // If the AnchorOn button is pressed while it gets disabled, we need to switch to another mode
            if (!AnchorOn.Pressed)
                return;

            DampenerOn.Pressed = true;
            SetDampenerMode(InertiaDampeningMode.Dampen);
        }
        else
            AnchorOn.Disabled = false;
    }

    // Frontier - Maximum IFF Distance
    private void OnRangeFilterChanged(int value)
    {
        NavRadar.MaximumIFFDistance = value;
    }

    // Frontier: service flags, shuttle designation, settable target
    private void ToggleServiceFlags(ServiceFlags flags, bool updateButtonsOnly = false)
    {
        if (!updateButtonsOnly)
        {
            NavRadar.ServiceFlags = flags == ServiceFlags.None ? ServiceFlags.None : NavRadar.ServiceFlags ^ flags;
            _entManager.TryGetNetEntity(_shuttleEntity, out var shuttle);
            OnServiceFlagsChanged?.Invoke(shuttle, NavRadar.ServiceFlags);
        }

        ServiceFlagServices.Pressed = NavRadar.ServiceFlags.HasFlag(ServiceFlags.Services);
        ServiceFlagTrade.Pressed = NavRadar.ServiceFlags.HasFlag(ServiceFlags.Trade);
        ServiceFlagSocial.Pressed = NavRadar.ServiceFlags.HasFlag(ServiceFlags.Social);
    }

    private void NfAddShuttleDesignation(EntityUid? shuttle)
    {
        if (_entManager.TryGetComponent<MetaDataComponent>(shuttle, out var metadata))
        {
            var shipNameParts = metadata.EntityName.Split(' ');
            var designation = shipNameParts[^1];
            if (designation.Length > 2 && designation[2] == '-')
            {
                NavDisplayLabel.Text = string.Join(' ', shipNameParts[..^1]);
                ShuttleDesignation.Text = designation;
            }
            else
                NavDisplayLabel.Text = metadata.EntityName;
        }
    }

    private void SetTargetCoords()
    {
        Vector2 outputVector;
        if (!float.TryParse(TargetX.Text, out outputVector.X))
            outputVector.X = 0.0f;

        if (!float.TryParse(TargetY.Text, out outputVector.Y))
            outputVector.Y = 0.0f;

        NavRadar.Target = outputVector;
        NavRadar.TargetEntity = NetEntity.Invalid;
        _entManager.TryGetNetEntity(_shuttleEntity, out var shuttle);
        OnSetTargetCoordinates?.Invoke(shuttle, outputVector);
        _targetCoordsModified = false;
    }

    private void SetHideTarget(bool hide)
    {
        _entManager.TryGetNetEntity(_shuttleEntity, out var shuttle);
        OnSetHideTarget?.Invoke(shuttle, hide);
    }
    // End Frontier
}
