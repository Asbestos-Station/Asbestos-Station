using Robust.Shared.Prototypes;

// Frontier's namespace, so code ported from Frontier keeps compiling
namespace Content.Server.Worldgen.Components.GC;

/// <summary>
/// debris with this component is deleted through a rate-limited queue instead of all at once
/// when its chunk unloads. Ported from Frontier (upstream removed it)
/// </summary>
[RegisterComponent, Access(typeof(Systems.GC.GCQueueSystem))]
public sealed partial class GCAbleObjectComponent : Component
{
    /// <summary>which queue to insert this object into</summary>
    [DataField(required: true)]
    public ProtoId<Prototypes.GCQueuePrototype> Queue;
}
