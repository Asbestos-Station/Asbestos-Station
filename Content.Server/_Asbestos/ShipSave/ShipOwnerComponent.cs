using Content.Shared.StationRecords;

namespace Content.Server._Asbestos.ShipSave;

/// <summary>
/// on a player's ship: which character it belongs to. Deeds can be copied and stolen, only this character can store it
/// also who its doors open for (ShipyardSystem.AsbestosLocks, ShipCrewSystem)
/// </summary>
[RegisterComponent]
public sealed partial class ShipOwnerComponent : Component
{
    // not data fields: a loaded ship gets these from the database, never from its own save
    [ViewVariables]
    public int ProfileId;

    [ViewVariables]
    public string Vessel = string.Empty;

    /// <summary>database row this ship was retrieved from</summary>
    [ViewVariables]
    public int? SavedShip;

    // door access is per round too: ID record keys don't outlive the round

    /// <summary>the record on the owner's ID card that the doors are keyed to, null if the doors aren't managed</summary>
    [ViewVariables]
    public StationRecordKey? OwnerKey;

    /// <summary>name on the owner's ID card, for the crew screen</summary>
    [ViewVariables]
    public string OwnerName = string.Empty;

    /// <summary>whether the doors open for the owner and crew only, otherwise they open for anyone</summary>
    [ViewVariables]
    public bool Locked = true;

    /// <summary>people the owner gave door access, by an id the crew screen uses</summary>
    [ViewVariables]
    public Dictionary<int, ShipCrewMember> Crew = new();

    [ViewVariables]
    public int NextCrewId = 1;
}

public sealed record ShipCrewMember(string Name, StationRecordKey Key);
