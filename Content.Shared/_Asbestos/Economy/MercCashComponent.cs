using Robust.Shared.GameStates;

namespace Content.Shared._Asbestos.Economy;

/// <summary>
/// marks physical merc currency. Merc cash deliberately does <b>not</b> have Goob's <c>CashComponent</c>:
/// Goob systems (cargo consoles, slot machines, coin flippers, siphons) treat every <c>Cash</c> item as spesos,
/// which would let merc cash be laundered into spesos without going through an exchange terminal
/// machines that take merc cash whitelist this component instead
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MercCashComponent : Component;
