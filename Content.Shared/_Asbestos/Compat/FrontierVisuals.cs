using Robust.Shared.Serialization;

namespace Content.Shared._Asbestos.Compat;

// appearance keys that ported Frontier prototypes mention but whose systems aren't in this repo (DeltaV mail,
// powered drains, Frontier's vehicle and power cell visuals). Nothing sets them, so those sprites keep their
// default look, they exist so the prototypes pass validation

[Serializable, NetSerializable]
public enum MailVisuals : byte
{
    IsBroken,
    IsFragile,
    IsLocked,
    IsPriority,
    IsPriorityInactive,
    IsTrash,
}

[Serializable, NetSerializable]
public enum MailVisualLayers : byte
{
    Breakage,
    FragileStamp,
    Icon,
    JobStamp,
    Lock,
    PriorityTape,
}

[Serializable, NetSerializable]
public enum AdvDrainVisualState : byte
{
    IsDraining,
    IsRunning,
    IsVoiding,
}

[Serializable, NetSerializable]
public enum PowerCellSlotVisuals : byte
{
    Enabled,
}

[Serializable, NetSerializable]
public enum VehicleVisualLayers : byte
{
    AutoAnimate,
}
