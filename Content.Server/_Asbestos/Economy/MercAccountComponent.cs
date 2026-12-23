using Robust.Shared.Network;

namespace Content.Server._Asbestos.Economy;

/// <summary>
/// binds a spawned character entity to the persistent merc account of the character profile it was spawned from
/// transactions always use this binding, never the player's currently selected lobby character
/// server-only: clients just see <see cref="Content.Shared._NF.Bank.Components.BankAccountComponent"/>
/// </summary>
[RegisterComponent, Access(typeof(MercAccountSystem))]
public sealed partial class MercAccountComponent : Component
{
    /// <summary>database id of the bound character profile. Only valid once <see cref="Loaded"/> is true</summary>
    [ViewVariables]
    public int ProfileId;

    [ViewVariables]
    public NetUserId UserId;

    /// <summary>false until the account has been read from the database, transactions are refused until then</summary>
    [ViewVariables]
    public bool Loaded;
}

/// <summary>
/// raised on every entity bound to a merc account whenever that account's balance changes (or first loads)
/// </summary>
[ByRefEvent]
public readonly record struct MercAccountUpdatedEvent(int Balance);
