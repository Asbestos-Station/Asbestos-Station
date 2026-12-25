using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Asbestos.Respawn;

/// <summary>
/// on a player's ghost: when they may go back to the lobby. counted from their last death, coming back in any body
/// resets it
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class RespawnTimerComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan RespawnAt;
}

/// <summary>sent by a ghost's respawn button</summary>
[Serializable, NetSerializable]
public sealed class RespawnRequestEvent : EntityEventArgs;
