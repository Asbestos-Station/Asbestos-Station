using Robust.Shared.Prototypes;

namespace Content.Server.Worldgen.Prototypes;

/// <summary>
/// settings of a deferred deletion queue. Ported from Frontier (upstream removed it)
/// </summary>
[Prototype("gcQueue")]
public sealed partial class GCQueuePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>entities are deleted immediately once the queue is deeper than this</summary>
    [DataField(required: true)]
    public int Depth { get; private set; }

    /// <summary>most time per tick spent on this queue</summary>
    [DataField]
    public TimeSpan MaximumTickTime { get; private set; } = TimeSpan.FromMilliseconds(1);

    /// <summary>the queue is only processed once it holds at least this many entities</summary>
    [DataField(required: true)]
    public int MinDepthToProcess { get; private set; }

    /// <summary>whether to ask the entity (<see cref="Systems.GC.TryGCImmediately"/>) if it can skip the queue</summary>
    [DataField]
    public bool TrySkipQueue { get; private set; }
}
