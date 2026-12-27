using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 房间大厅：界面布局定义在 scenes/ui/Lobby.tscn，玩家行来自 scenes/ui/PlayerRow.tscn。
/// 本脚本负责列表刷新、按钮状态与遮罩切换。
/// </summary>
public partial class LobbyView : Control
{
    private static readonly Color ScrimSolid = new(49f / 255f, 77f / 255f, 121f / 255f, 1f);
    private static readonly Color ScrimDim = new(6f / 255f, 10f / 255f, 18f / 255f, 0.90f);

    private GameController _game;
    private ColorRect _scrim;
    private Label _title;
    private Label _countLabel;
    private Label _subtitle;
    private Label _headName;
    private Label _hintLabel;
    private ScrollContainer _listScroll;
    private VBoxContainer _listBox;
    private Button _addBotButton;
    private Button _quitButton;
    private Button _startButton;
    private PackedScene _playerRowScene;
    private bool _gameStarted;
    private string _hintOverride;

    public override void _Ready()
    {
        _scrim = GetNode<ColorRect>("%Scrim");
        _title = GetNode<Label>("%Title");
        _countLabel = GetNode<Label>("%CountLabel");
        _subtitle = GetNode<Label>("%Subtitle");
        _headName = GetNode<Label>("%HeadName");
        _listScroll = GetNode<ScrollContainer>("%ListScroll");
        _listBox = GetNode<VBoxContainer>("%ListBox");
        _hintLabel = GetNode<Label>("%HintLabel");
        _addBotButton = GetNode<Button>("%AddBot");
        _quitButton = GetNode<Button>("%Quit");
        _startButton = GetNode<Button>("%Start");
        _playerRowScene = GD.Load<PackedScene>("res://scenes/ui/PlayerRow.tscn");

        _addBotButton.Pressed += () => _game?.AddBot();
        _quitButton.Pressed += () => _game?.LeaveToMenu();
        _startButton.Pressed += () => _game?.RequestStartGame();
    }

    public void Init(GameController game)
    {
        _game = game;
        _game.RosterChanged += RefreshFromGame;
    }

    public override void _ExitTree()
    {
        if (_game != null) _game.RosterChanged -= RefreshFromGame;
    }

    /// <summary>切换显示并更新遮罩：开局前不透明蓝底，开局后压暗战局。</summary>
    public void ShowLobby(bool show, bool gameStarted)
    {
        _gameStarted = gameStarted;
        Visible = show;
        if (_scrim != null) _scrim.Color = gameStarted ? ScrimDim : ScrimSolid;
        if (show) RefreshFromGame();
    }

    public void SetGameStarted(bool gameStarted)
    {
        _gameStarted = gameStarted;
        if (_scrim != null) _scrim.Color = gameStarted ? ScrimDim : ScrimSolid;
    }

    /// <summary>开房失败等需要常驻提示时使用；传 null 恢复正常提示。</summary>
    public void SetHintOverride(string text)
    {
        _hintOverride = text;
        if (text != null && _hintLabel != null)
        {
            _hintLabel.Text = text;
            _hintLabel.ThemeTypeVariation = "LobbyHintErrorLabel";
        }
    }

    private void RefreshFromGame()
    {
        if (_game == null || _listBox == null) return;

        IReadOnlyList<PlayerData> roster = _game.Roster;
        RebuildList(roster);

        int count = roster.Count;
        bool ready = count > 1;
        _title.Text = Localization.Get("lobby.title");
        _subtitle.Text = Localization.Get("lobby.subtitle");
        _headName.Text = Localization.Get("lobby.player");
        _addBotButton.Text = Localization.Get("lobby.addBot");
        _quitButton.Text = Localization.Get("lobby.quit");
        _startButton.Text = Localization.Get("lobby.start");
        _countLabel.Text = Localization.FormatCount("lobby.count", count);

        bool isServer = _game.IsServer;
        if (_hintOverride != null)
        {
            _hintLabel.Text = _hintOverride;
            _hintLabel.ThemeTypeVariation = "LobbyHintErrorLabel";
        }
        else
        {
            _hintLabel.Text = ready
                ? Localization.Get(isServer ? "lobby.ready" : "lobby.waitingForHost")
                : Localization.Get(isServer ? "lobby.waitingOrBot" : "lobby.waitingForHost");
            _hintLabel.ThemeTypeVariation = ready ? "LobbyHintReadyLabel" : "LobbyHintLabel";
        }

        if (isServer) _startButton.Disabled = !ready;

        bool canAddBot = isServer && !_gameStarted && _game.RosterReady;
        _addBotButton.Visible = canAddBot;
        _addBotButton.Disabled = !canAddBot;

        _listScroll.CustomMinimumSize = new Vector2(0f, Mathf.Clamp(count * 72f - 8f, 150f, 224f));
    }

    private void RebuildList(IReadOnlyList<PlayerData> roster)
    {
        foreach (Node child in _listBox.GetChildren())
        {
            _listBox.RemoveChild(child);
            child.QueueFree();
        }

        foreach (PlayerData data in roster)
        {
            var row = _playerRowScene.Instantiate<PlayerRow>();
            row.KickRequested += OnKickRequested;
            _listBox.AddChild(row);
            row.Bind(data, _game.IsServer, _game.LocalPlayerId);
        }
    }

    private void OnKickRequested(ulong clientId)
    {
        _game?.KickPlayer(clientId);
    }
}
