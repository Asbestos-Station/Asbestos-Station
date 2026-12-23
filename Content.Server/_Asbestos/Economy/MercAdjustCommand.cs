using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared._Asbestos.Economy;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;

namespace Content.Server._Asbestos.Economy;

/// <summary>
/// adds to or removes from a character's merc balance. Works whether or not the character is in the round
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class MercAdjustCommand : IConsoleCommand
{
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly IEntitySystemManager _systems = default!;
    [Dependency] private readonly IAdminLogManager _adminLog = default!;

    public string Command => "mercadjust";
    public string Description => "Adds (or with a negative amount, removes) merc credits on a character. Find profile ids with checkbalance.";
    public string Help => "mercadjust <profileId> <amount>";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || !int.TryParse(args[0], out var profileId) || !int.TryParse(args[1], out var amount) || amount == 0)
        {
            shell.WriteLine(Help);
            return;
        }

        var merc = _systems.GetEntitySystem<MercAccountSystem>();

        // loaded this round: go through the cache so in-game balances update immediately
        bool ok;
        if (merc.TryGetBalance(profileId, out _))
        {
            ok = amount > 0 ? merc.TryDeposit(profileId, amount) : merc.TryWithdraw(profileId, -amount);
        }
        else
        {
            if (await _db.GetMercBalanceAsync(profileId) == null)
            {
                shell.WriteError($"Profile {profileId} has no merc account yet (it is created the first time that character spawns).");
                return;
            }
            ok = await _db.TryApplyMercDeltaAsync(profileId, amount);
        }

        if (!ok)
        {
            shell.WriteError("Refused: the balance would go negative or overflow.");
            return;
        }

        _adminLog.Add(LogType.MercCurrency, LogImpact.High,
            $"{shell.Player?.Name ?? "Server"} adjusted merc balance of profile {profileId} by {amount}");
        shell.WriteLine($"Adjusted profile {profileId} by {MercCurrency.Format(amount)}.");
    }
}
