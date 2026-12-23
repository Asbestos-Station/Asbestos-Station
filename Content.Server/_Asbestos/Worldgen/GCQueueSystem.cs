using System.Linq;
using Content.Server.Worldgen.Components.GC;
using Content.Server.Worldgen.Prototypes;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Worldgen.Systems.GC;

/// <summary>
/// deletes entities (mostly world debris) a few at a time so unloading chunks doesn't stall a tick
/// ported from Frontier (upstream removed it)
/// </summary>
public sealed partial class GCQueueSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;

    private TimeSpan _maximumProcessTime = TimeSpan.Zero;

    [ViewVariables]
    private readonly Dictionary<ProtoId<GCQueuePrototype>, Queue<EntityUid>> _queues = new();

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, CCVars.GCMaximumTimeMs, ms => _maximumProcessTime = TimeSpan.FromMilliseconds(ms), true);
    }

    public override void Update(float frameTime)
    {
        if (_queues.Count == 0)
            return;

        var overallWatch = new Stopwatch();
        var queueWatch = new Stopwatch();
        var queues = _queues.ToList();
        _random.Shuffle(queues); // avert resource starvation by always processing in random order
        overallWatch.Start();

        foreach (var (id, queue) in queues)
        {
            if (overallWatch.Elapsed > _maximumProcessTime)
                return;

            var proto = _proto.Index(id);
            if (queue.Count < proto.MinDepthToProcess)
                continue;

            queueWatch.Restart();
            while (queue.Count > 0
                   && queue.Count >= proto.MinDepthToProcess
                   && queueWatch.Elapsed < proto.MaximumTickTime
                   && overallWatch.Elapsed < _maximumProcessTime)
            {
                var uid = queue.Dequeue();
                if (Deleted(uid))
                    continue;

                var ev = new TryCancelGC();
                RaiseLocalEvent(uid, ref ev);
                if (!ev.Cancelled)
                    Del(uid);
            }
        }
    }

    /// <summary>queues an entity for deletion, or deletes it right away if it isn't queueable</summary>
    public void TryGCEntity(EntityUid uid)
    {
        if (!TryComp<GCAbleObjectComponent>(uid, out var comp))
        {
            QueueDel(uid);
            return;
        }

        if (!_queues.TryGetValue(comp.Queue, out var queue))
            _queues[comp.Queue] = queue = new Queue<EntityUid>();

        var proto = _proto.Index(comp.Queue);
        if (queue.Count > proto.Depth)
        {
            QueueDel(uid);
            return;
        }

        if (proto.TrySkipQueue)
        {
            var ev = new TryGCImmediately();
            RaiseLocalEvent(uid, ref ev);
            if (!ev.Cancelled)
            {
                QueueDel(uid);
                return;
            }
        }

        queue.Enqueue(uid);
    }
}

/// <summary>raised to check if an entity may skip the queue, e.g. because it was never fully loaded</summary>
[ByRefEvent]
public record struct TryGCImmediately(bool Cancelled = false);

/// <summary>raised to check if deletion should be cancelled, e.g. because its chunk was loaded again</summary>
[ByRefEvent]
public record struct TryCancelGC(bool Cancelled = false);
