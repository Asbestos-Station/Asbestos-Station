using Robust.Shared.Serialization;

namespace Content.Shared._Asbestos.ShipSave;

/// <summary>client asks to store the ship whose deed is in the console. The server decides everything else</summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleStoreShipMessage : BoundUserInterfaceMessage;

/// <summary>client asks to bring one of its stored ships back</summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleRetrieveShipMessage(int ship) : BoundUserInterfaceMessage
{
    public readonly int Ship = ship;
}

/// <summary>server tells one player which ships that character has stored</summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleHangarMessage(List<StoredShipInfo> ships, int slots) : BoundUserInterfaceMessage
{
    public readonly List<StoredShipInfo> Ships = ships;
    public readonly int Slots = slots;
}

[Serializable, NetSerializable]
public record struct StoredShipInfo(int Id, string Name, int Value);
