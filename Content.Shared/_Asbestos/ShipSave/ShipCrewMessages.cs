using Robust.Shared.Serialization;

namespace Content.Shared._Asbestos.ShipSave;

/// <summary>the crew access screen, opened from an owned ship's shuttle console</summary>
[Serializable, NetSerializable]
public enum ShipCrewUiKey : byte
{
    Key,
}

/// <summary>one person on the crew screen: someone aboard, a crew member, or both</summary>
/// <param name="Person">the person, if they are aboard, only people aboard can be given access</param>
/// <param name="CrewId">their crew entry, if they have door access, used to take it away</param>
[Serializable, NetSerializable]
public sealed record ShipCrewEntry(NetEntity? Person, int? CrewId, string Name, bool Aboard, bool Owner);

[Serializable, NetSerializable]
public sealed class ShipCrewBoundUserInterfaceState(string ship, string owner, bool locked, List<ShipCrewEntry> entries)
    : BoundUserInterfaceState
{
    public string Ship { get; } = ship;
    public string Owner { get; } = owner;

    /// <summary>whether the doors open for the owner and crew only, otherwise they open for anyone</summary>
    public bool Locked { get; } = locked;

    public List<ShipCrewEntry> Entries { get; } = entries;
}

/// <summary>give someone aboard door access</summary>
[Serializable, NetSerializable]
public sealed class ShipCrewGrantMessage(NetEntity person) : BoundUserInterfaceMessage
{
    public NetEntity Person { get; } = person;
}

/// <summary>take a crew member's door access away</summary>
[Serializable, NetSerializable]
public sealed class ShipCrewRevokeMessage(int crewId) : BoundUserInterfaceMessage
{
    public int CrewId { get; } = crewId;
}

/// <summary>switch the doors between crew only and open to anyone</summary>
[Serializable, NetSerializable]
public sealed class ShipCrewSetLockedMessage(bool locked) : BoundUserInterfaceMessage
{
    public bool Locked { get; } = locked;
}
