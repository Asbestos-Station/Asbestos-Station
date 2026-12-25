using Content.Server.GameTicking;
using Content.Server.Voting.Managers;
using Content.Shared._Asbestos.CCVar;
using Content.Shared.Voting;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._Asbestos.Voting;

public sealed class AutoVoteSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IVoteManager _voteManager = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly GameTicker _gameTicker = default!;

    private bool _initialVoteStarted;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        _playerManager.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _playerManager.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs e)
    {
        if (_initialVoteStarted || e.NewStatus != SessionStatus.InGame)
            return;

        if (_gameTicker.RunLevel != GameRunLevel.PreRoundLobby)
            return;

        _initialVoteStarted = true;
        StartAutoVotes();
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.PreRoundLobby)
            return;

        if (_playerManager.PlayerCount == 0)
        {
            _initialVoteStarted = false;
            return;
        }

        _initialVoteStarted = true;
        StartAutoVotes();
    }

    private void StartAutoVotes()
    {
        if (_cfg.GetCVar(AsbestosCCVars.MapAutoVoteEnabled))
            _voteManager.CreateStandardVote(null, StandardVoteType.Map);

        if (_cfg.GetCVar(AsbestosCCVars.PresetAutoVoteEnabled))
            _voteManager.CreateStandardVote(null, StandardVoteType.Preset);
    }
}