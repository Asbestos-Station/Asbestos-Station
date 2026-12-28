using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._Asbestos.Economy;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MercOrderConsoleComponent : Component
{
    /// <summary>
    /// If true, will directly skip order approval
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool InstantOrder = true;

    /// <summary>
    /// Max Radius for buy pellets on same grid
    /// </summary>
    [DataField]
    public float PalletDistance = 8f;

    [DataField]
    public SoundSpecifier ApproveSound = new SoundPathSpecifier("/Audio/Effects/Cargo/ping.ogg");

    [ViewVariables]
    public TimeSpan NextDenySoundTime = TimeSpan.Zero;
}