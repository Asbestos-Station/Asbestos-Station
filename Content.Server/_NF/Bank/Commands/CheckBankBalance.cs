// Asbestos: replaces Frontier's version of this file.
// Frontier reads HumanoidCharacterProfile.BankBalance; this fork stores balances in the merc account table,
// so this lists every character of the player from there instead.
using System.Linq;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared._Asbestos.Economy;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Console;

namespace Content.Server._NF.Bank.Commands;

/// <summary>
/// Command that allows administrators to check a player's bank balances using their username.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class CheckBankBalance : IConsoleCommand
{
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IServerDbManager _dbManager = default!;

    public string Command => "checkbalance";
    public string Description => "Lists the merc balance of every character of a player.";
    public string Help => "checkbalance <username>";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteLine(Help);
            return;
        }

        var username = args[0];
        var record = await _dbManager.GetPlayerRecordByUserName(username);
        if (record == null)
        {
            shell.WriteError($"No player named {username}.");
            return;
        }

        var accounts = await _dbManager.GetMercAccountsForUserAsync(record.UserId);
        if (accounts.Count == 0)
        {
            shell.WriteLine($"{username} has no characters.");
            return;
        }

        shell.WriteLine($"Merc balances of {username}:");
        foreach (var (slot, name, profileId, balance) in accounts)
        {
            var text = balance is { } b ? MercCurrency.Format(b) : "(no account yet)";
            shell.WriteLine($"  slot {slot}: {name} [profile {profileId}] {text}");
        }
    }

    public CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(_playerManager.Sessions.Select(s => s.Name).Order(), "<username>")
            : CompletionResult.Empty;
    }
}
