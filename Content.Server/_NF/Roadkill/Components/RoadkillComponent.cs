using Robust.Shared.Audio;

namespace Content.Server._NF.Roadkill.Components;

[RegisterComponent]
public sealed partial class RoadkillComponent : Component
{
    [DataField]
    public float KillSpeed;
    [DataField]
    public float DestroySpeed;
    [DataField]
    public SoundSpecifier? DestroySound;
}
