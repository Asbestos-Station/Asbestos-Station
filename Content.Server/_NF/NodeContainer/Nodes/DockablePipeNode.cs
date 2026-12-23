// Asbestos: adapted to this repo's Node.GetReachableNodes signature (Frontier's upstream uses Entity<> parameters).
using Content.Server.Shuttles.Components;
using Content.Shared.NodeContainer;
using Robust.Shared.Map.Components;

namespace Content.Server.NodeContainer.Nodes;

/// <summary>
/// Frontier: a pipe node that also connects to the pipe node of whatever dock its entity is docked with,
/// so gas can flow between docked ships.
/// </summary>
[DataDefinition, Virtual]
public partial class DockablePipeNode : PipeNode
{
    public override IEnumerable<Node> GetReachableNodes(TransformComponent xform,
        EntityQuery<NodeContainerComponent> nodeQuery,
        EntityQuery<TransformComponent> xformQuery,
        MapGridComponent? grid,
        IEntityManager entMan)
    {
        foreach (var pipe in base.GetReachableNodes(xform, nodeQuery, xformQuery, grid, entMan))
        {
            yield return pipe;
        }

        if (!xform.Anchored || grid == null)
            yield break;

        if (entMan.TryGetComponent(Owner, out DockingComponent? docking)
            && docking.DockedWith != null
            && nodeQuery.TryComp(docking.DockedWith, out var otherNode))
        {
            // Hack: this doesn't take into account the direction of the dockable port.
            foreach (var node in otherNode.Nodes.Values)
            {
                if (node is DockablePipeNode pipe)
                    yield return pipe;
            }
        }
    }
}
