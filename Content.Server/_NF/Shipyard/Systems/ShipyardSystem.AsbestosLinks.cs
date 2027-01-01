using System.Linq;
using Content.Server.Cloning.Components;
using Content.Server.DeviceLinking.Systems;
using Content.Server.Wires;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Research.Components;
using Content.Shared.Xenoarchaeology.Equipment.Components;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// Asbestos: keeps buttons, doors, air alarms etc. linked when a ship is stored and retrieved
/// </summary>
public sealed partial class ShipyardSystem
{
    [Dependency] private DeviceLinkSystem _deviceLink = default!;

    /// <summary>
    /// links to things that aren't aboard can't be saved, they would all turn into the same invalid entity
    /// </summary>
    private void RemoveOutsideLinks(EntityUid ship)
    {
        var aboard = GetChildren(ship).ToHashSet();
        foreach (var uid in aboard)
        {
            if (TryComp<DeviceLinkSourceComponent>(uid, out var source))
                _deviceLink.RemoveAllFromSource(uid, source, sink => !aboard.Contains(sink));
        }
    }

    /// <summary>
    /// Some connections are not part of a save, they are only made on MapInit. That doesn't happen again for a stored
    /// ship since it was already played on, so without this signals wouldn't arrive and doors had no wires.
    /// Only these components get the event, otherwise lockers would be filled again and so on
    /// </summary>
    private void RestoreConnections(EntityUid ship)
    {
        var all = GetChildren(ship);
        RaiseMapInit<DeviceNetworkComponent>(all); // first, the others may send something
        RaiseMapInit<WiresComponent>(all);
        RaiseMapInit<CloningConsoleComponent>(all);
        RaiseMapInit<AnalysisConsoleComponent>(all);
        RaiseMapInit<ResearchClientComponent>(all);
    }

    private void RaiseMapInit<T>(List<EntityUid> entities) where T : IComponent
    {
        foreach (var uid in entities)
        {
            if (TryComp<T>(uid, out var comp))
                EntityManager.EventBus.RaiseComponentEvent(uid, comp, new MapInitEvent());
        }
    }
}
