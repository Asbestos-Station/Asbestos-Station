using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;

namespace Content.Server._Asbestos.ShipSave;

/// <summary>inspect, delete or restore stored ships</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class ShipSaveCommand : IConsoleCommand
{
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly IAdminLogManager _adminLog = default!;

    public string Command => "shipsave";
    public string Description => "Lists, deletes or restores stored ships. Find profile ids with checkbalance.";
    public string Help => "shipsave list <profileId> | delete <shipId> | restore <shipId>\n" +
                          "restore puts a ship that was lost with its round back into the hangar. Make sure it isn't still flying around.";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || !int.TryParse(args[1], out var id))
        {
            shell.WriteLine(Help);
            return;
        }

        var admin = shell.Player?.Name ?? "Server";
        switch (args[0])
        {
            case "list":
                var ships = await _db.GetStoredShipsAsync(id);
                shell.WriteLine(ships.Count == 0 ? "No ships." : string.Join('\n', ships.Select(s =>
                    $"{s.Id}: {s.Name} ({s.Vessel}), worth {s.Value}, {s.EntityCount} entities, round {s.RoundId}, {s.SavedAt:u}{(s.CheckedOut ? ", CHECKED OUT" : "")}")));
                return;
            case "delete":
                var deleted = await _db.DeleteShipAsync(id);
                if (deleted)
                    _adminLog.Add(LogType.ShipSave, LogImpact.High, $"{admin} deleted stored ship {id}");
                shell.WriteLine(deleted ? $"Deleted ship {id}." : $"There is no ship {id}.");
                return;
            case "restore":
                var restored = await _db.SetShipCheckedOutAsync(id, false);
                if (restored)
                    _adminLog.Add(LogType.ShipSave, LogImpact.High, $"{admin} restored stored ship {id}");
                shell.WriteLine(restored ? $"Ship {id} is back in its hangar." : $"Ship {id} doesn't exist or isn't checked out.");
                return;
            default:
                shell.WriteLine(Help);
                return;
        }
    }

    public CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1 ? CompletionResult.FromOptions(["list", "delete", "restore"]) : CompletionResult.Empty;
    }
}
