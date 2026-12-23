using System.Linq;
using Content.Server._Asbestos.ShipSave;
using Content.Shared._Asbestos.CCVar;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Doors.Components;
using Content.Shared.StationRecords;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// Asbestos: a bought or retrieved ship's doors open only for its owner's ID, and for crew the owner adds at the
/// ship's console (ShipCrewSystem)
/// </summary>
public sealed partial class ShipyardSystem
{
    private static readonly ProtoId<AccessLevelPrototype> ShipOwnerAccess = "AsbestosShipOwner";

    /// <summary>
    /// makes the ID card <paramref name="card"/> the key to every door aboard <paramref name="ship"/>, with no crew yet
    /// </summary>
    /// <returns>how many door locks were set, 0 if locking is off or the card has no record to key to</returns>
    public int LockShipToOwner(EntityUid ship, EntityUid card)
    {
        if (!_configManager.GetCVar(AsbestosCVars.ShipOwnerLock)
            || !TryComp<StationRecordKeyStorageComponent>(card, out var storage)
            || storage.Key is not { } key)
            return 0;

        var owner = EnsureComp<ShipOwnerComponent>(ship);
        owner.OwnerKey = key;
        owner.OwnerName = CompOrNull<IdCardComponent>(card)?.FullName ?? string.Empty;
        owner.Locked = true;
        owner.Crew.Clear();
        return ApplyShipLocks(ship, owner);
    }

    /// <summary>sets every door aboard to the ship's current owner, crew and locked state</summary>
    /// <returns>how many door locks were set</returns>
    public int ApplyShipLocks(EntityUid ship, ShipOwnerComponent owner)
    {
        if (owner.OwnerKey is not { } ownerKey)
            return 0;

        var keys = owner.Crew.Values.Select(c => c.Key).Append(ownerKey).ToHashSet();
        var access = owner.Locked ? new List<ProtoId<AccessLevelPrototype>> { ShipOwnerAccess } : new();
        var set = 0;
        foreach (var uid in GetChildren(ship))
        {
            if (!HasComp<DoorComponent>(uid) || !TryComp<AccessReaderComponent>(uid, out var reader))
                continue;

            foreach (var target in LockTargets((uid, reader)))
            {
                _access.TrySetAccesses(target, access);
                if (owner.Locked)
                    _access.SetAccessKeys(target, keys);
                else
                    _access.ClearAccessKeys(target);
                set++;
            }
        }

        return set;
    }

    /// <summary>the access readers that decide for a door: its electronics board if it reads from one, else itself</summary>
    private IEnumerable<Entity<AccessReaderComponent>> LockTargets(Entity<AccessReaderComponent> door)
    {
        if (door.Comp.ContainerAccessProvider is not { } slot)
        {
            yield return door;
            yield break;
        }

        if (!_container.TryGetContainer(door, slot, out var container))
            yield break;

        foreach (var board in container.ContainedEntities)
        {
            if (TryComp<AccessReaderComponent>(board, out var reader))
                yield return (board, reader);
        }
    }
}
