using Robust.Shared.GameStates;

namespace Content.Shared._Asbestos.Compat;

/// <summary>marks items pets can wear, Frontier defines it outside _NF</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class PetWearableComponent : Component;
