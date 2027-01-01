using Robust.Shared.Configuration;

namespace Content.Shared._Asbestos.CCVar;

[CVarDefs]
public sealed partial class AsbestosCCVars
{
    /// <summary>
    /// Automatically starts a recall vote when the emergency shuttle is auto-called.
    /// Requires auto voting to be enabled.
    /// </summary>
    public static readonly CVarDef<bool> EvacAutoVoteEnabled =
        CVarDef.Create("asbestos.vote.evac_autovote_enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// Countdown duration in minutes for automatically called emergency evac.
    /// </summary>
    public static readonly CVarDef<int> EvacAutoCallCountdownMinutes =
        CVarDef.Create("asbestos.shuttle.evac_auto_call_countdown_minutes", 15, CVar.SERVERONLY);

    /// <summary>
    /// MapAutovote
    /// </summary>
    public static readonly CVarDef<bool> MapAutoVoteEnabled =
    CVarDef.Create("asbestos.vote.map_autovote_enabled", false, CVar.SERVERONLY);

    /// <summary>
    /// Preset autovote
    /// </summary>
    public static readonly CVarDef<bool> PresetAutoVoteEnabled =
        CVarDef.Create("asbestos.vote.preset_autovote_enabled", false, CVar.SERVERONLY);

    /// <summary>
    /// The dorm notifier only reports two players if both of them used the subtle channel, not just the member of command.
    /// </summary>
    public static readonly CVarDef<bool> DormNotifierBothSubtle =
        CVarDef.Create("asbestos.dorm_notifier.both_subtle", true, CVar.SERVERONLY);
}
