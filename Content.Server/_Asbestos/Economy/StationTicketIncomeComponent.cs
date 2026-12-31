namespace Content.Server._Asbestos.Economy;

/// <summary>
/// what a station's cargo got from security tickets lately, for the hourly limit (asbestos.tickets.cargo_hourly_cap)
/// </summary>
[RegisterComponent]
public sealed partial class StationTicketIncomeComponent : Component
{
    [ViewVariables]
    public readonly List<(TimeSpan Time, int Amount)> Income = new();
}
