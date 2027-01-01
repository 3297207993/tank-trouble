using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 房间大厅：界面布局定义在 scenes/ui/Lobby.tscn，玩家行来自 scenes/ui/PlayerRow.tscn。
/// 本脚本负责列表刷新、房间链路 / 席位状态、按钮状态与遮罩切换。
/// </summary>
public partial class LobbyView : Control
{
    private static readonly Color ScrimSolid = new(0.027f, 0.051f, 0.090f, 1f);
    private static readonly Color ScrimDim = new(0.012f, 0.025f, 0.052f, 0.82f);
    private static readonly Color Amber = new(0.95f, 0.71f, 0.27f, 1f);
    private static readonly Color Mint = new(0.412f, 0.827f, 0.608f, 1f);
    private static readonly Color Cyan = new(0.384f, 0.78f, 0.847f, 1f);
    private static readonly Color Coral = new(0.95f, 0.53f, 0.47f, 1f);

    private GameController _game;
    private ColorRect _scrim;
    private TacticalBackdrop _backdrop;
    private Label _title;
    private Label _countLabel;
    private Label _subtitle;
    private Label _headName;
    private Label _headId;
    private Label _headKick;
    private Label _networkLabel;
    private Label _portLabel;
    private Label _permissionLabel;
    private Label _capacityLabel;
    private CapacityMeter _capacityMeter;
    private ScrollContainer _listScroll;
    private VBoxContainer _listBox;
    private MarginContainer _headerFrameMargin;
    private PanelContainer _statusStrip;
    private TextureRect _hintIcon;
    private Label _hintLabel;
    private Label _statusCodeLabel;
    private Label _escHintLabel;
    private Button _addBotButton;
    private Button _quitButton;
    private Button _startButton;
    private Texture2D _iconInfo;
    private Texture2D _iconCheck;
    private Texture2D _iconWarning;
    private PackedScene _playerRowScene;
    private bool _gameStarted;
    private string _hintOverride;

    public override void _Ready()
    {
        _scrim = GetNode<ColorRect>("%Scrim");
        _backdrop = GetNodeOrNull<TacticalBackdrop>("Backdrop");
        _title = GetNode<Label>("%Title");
        _countLabel = GetNode<Label>("%CountLabel");
        _subtitle = GetNode<Label>("%Subtitle");
        _headName = GetNode<Label>("%HeadName");
        _headId = GetNode<Label>("%HeadId");
        _headKick = GetNode<Label>("%HeadKick");
        _networkLabel = GetNode<Label>("%NetworkLabel");
        _portLabel = GetNode<Label>("%PortLabel");
        _permissionLabel = GetNode<Label>("%PermissionLabel");
        _capacityLabel = GetNode<Label>("%CapacityLabel");
        _capacityMeter = GetNode<CapacityMeter>("%CapacityMeter");
        _listScroll = GetNode<ScrollContainer>("%ListScroll");
        _listBox = GetNode<VBoxContainer>("%ListBox");
        _headerFrameMargin = GetNode<MarginContainer>("%HeaderFrameMargin");
        _listScroll.Resized += SyncHeaderAlignment;
        _listBox.Resized += SyncHeaderAlignment;
        _listScroll.GetVScrollBar().VisibilityChanged += SyncHeaderAlignment;
        _statusStrip = GetNode<PanelContainer>("%StatusStrip");
        _hintIcon = GetNode<TextureRect>("%HintIcon");
        _hintLabel = GetNode<Label>("%HintLabel");
        _statusCodeLabel = GetNode<Label>("%StatusCodeLabel");
        _escHintLabel = GetNode<Label>("%EscHintLabel");
        _addBotButton = GetNode<Button>("%AddBot");
        _quitButton = GetNode<Button>("%Quit");
        _startButton = GetNode<Button>("%Start");

        _iconInfo = GD.Load<Texture2D>("res://assets/ui/tactical/icon_info.svg");
        _iconCheck = GD.Load<Texture2D>("res://assets/ui/tactical/icon_check.svg");
        _iconWarning = GD.Load<Texture2D>("res://assets/ui/tactical/icon_warning.svg");
        _playerRowScene = GD.Load<PackedScene>("res://scenes/ui/PlayerRow.tscn");

        _addBotButton.Pressed += () => _game?.AddBot();
        _quitButton.Pressed += () => _game?.LeaveToMenu();
        _startButton.Pressed += OnStartPressed;
        ApplyBackdrop();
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

    /// <summary>切换显示并更新遮罩：开局前深藏青底，开局后半透明压暗战局。</summary>
    public void ShowLobby(bool show, bool gameStarted)
    {
        _gameStarted = gameStarted;
        Visible = show;
        ApplyBackdrop();
        if (show) RefreshFromGame();
    }

    public void SetGameStarted(bool gameStarted)
    {
        _gameStarted = gameStarted;
        ApplyBackdrop();
        if (Visible) RefreshFromGame();
    }

    /// <summary>开房失败等需要常驻提示时使用；传 null 恢复正常提示。</summary>
    public void SetHintOverride(string text)
    {
        _hintOverride = text;
        if (Visible) RefreshFromGame();
    }

    private void ApplyBackdrop()
    {
        if (_scrim != null) _scrim.Color = _gameStarted ? ScrimDim : ScrimSolid;
        _backdrop?.SetDimmed(_gameStarted);
    }

    private void RefreshFromGame()
    {
        if (_game == null || _listBox == null) return;

        IReadOnlyList<PlayerData> roster = _game.Roster;
        RebuildList(roster);

        int count = roster.Count;
        bool ready = count > 1;
        bool isServer = _game.IsServer;

        _title.Text = Localization.Get("lobby.title");
        _subtitle.Text = Localization.Get("lobby.subtitle");
        _headName.Text = Localization.Get("lobby.player");
        _headId.Text = Localization.Get("lobby.id");
        _headKick.Text = isServer ? Localization.Get("lobby.action") : string.Empty;
        _headKick.Visible = isServer;
        _addBotButton.Text = Localization.Get("lobby.addBot");
        _quitButton.Text = Localization.Get("lobby.leaveRoom");
        _startButton.Text = Localization.Get(_gameStarted ? "lobby.resume" : "lobby.start");
        _escHintLabel.Text = Localization.Get("lobby.escHint");
        _countLabel.Text = Localization.FormatCount("lobby.count", count);

        ushort port = NetworkSession.Instance != null && NetworkSession.Instance.GamePort != 0
            ? NetworkSession.Instance.GamePort
            : NetworkSession.DefaultPort;
        _networkLabel.Text = Localization.Get(isServer ? "lobby.broadcastOn" : "lobby.roomLink");
        _portLabel.Text = "PORT " + port;
        _permissionLabel.Text = Localization.Get(isServer ? "lobby.hostConsole" : "lobby.memberView");
        _capacityLabel.Text = Localization.Format("lobby.capacity", count, GameController.MaxParticipants);
        _capacityMeter.SetFill(count / (float)GameController.MaxParticipants, ready ? Mint : Amber);

        RefreshStatus(isServer, ready);
        RefreshActions(isServer, ready, count);

        // 行高 62 + 间距 8，不再为单个玩家长期留出大块空白。
        _listScroll.CustomMinimumSize = new Vector2(0f, Mathf.Clamp(count * 70f - 8f, 62f, 232f));
        SyncHeaderAlignment();
        Callable.From(SyncHeaderAlignment).CallDeferred();
    }

    /// <summary>让表头与 ScrollContainer 内的列表拥有完全一致的左右边界（含内边距与滚动条占位）。</summary>
    private void SyncHeaderAlignment()
    {
        if (_headerFrameMargin == null || _listBox == null || !IsInsideTree()) return;
        Rect2 headerOuter = _headerFrameMargin.GetGlobalRect();
        Rect2 listRect = _listBox.GetGlobalRect();
        if (headerOuter.Size.X < 10f || listRect.Size.X < 10f) return;

        int leftMargin = Mathf.Max(0, Mathf.RoundToInt(listRect.Position.X - headerOuter.Position.X));
        int rightMargin = Mathf.Max(0, Mathf.RoundToInt(headerOuter.End.X - listRect.End.X));
        _headerFrameMargin.AddThemeConstantOverride("margin_left", leftMargin);
        _headerFrameMargin.AddThemeConstantOverride("margin_right", rightMargin);
    }

    private void RefreshStatus(bool isServer, bool ready)
    {
        if (_hintOverride != null)
        {
            ApplyStatus("LobbyStatusErrorPanel", "LobbyHintErrorLabel", _hintOverride, "LINK ERR", Coral, _iconWarning);
            return;
        }

        if (_gameStarted)
        {
            ApplyStatus("LobbyStatusLivePanel", "LobbyHintLiveLabel", Localization.Get("lobby.inProgress"), "IN GAME", Cyan, _iconInfo);
            return;
        }

        if (ready && isServer)
        {
            ApplyStatus("LobbyStatusReadyPanel", "LobbyHintReadyLabel", Localization.Get("lobby.ready"), "READY", Mint, _iconCheck);
            return;
        }

        string waitingText = ready
            ? Localization.Get("lobby.waitingForHost")
            : Localization.Get(isServer ? "lobby.waitingOrBot" : "lobby.waitingForHost");
        ApplyStatus("LobbyStatusPanel", "LobbyHintLabel", waitingText, "STANDBY", Amber, _iconInfo);
    }

    private void ApplyStatus(string panelVariation, string labelVariation, string text, string code, Color color, Texture2D icon)
    {
        _statusStrip.ThemeTypeVariation = panelVariation;
        _hintLabel.ThemeTypeVariation = labelVariation;
        _hintLabel.Text = text;
        _statusCodeLabel.Text = code;
        _statusCodeLabel.Modulate = color;
        _hintIcon.Texture = icon;
        _hintIcon.Modulate = color;
    }

    private void RefreshActions(bool isServer, bool ready, int count)
    {
        bool canAddBot = isServer && !_gameStarted && _game.RosterReady && count < GameController.MaxParticipants;
        _addBotButton.Visible = isServer && !_gameStarted;
        _addBotButton.Disabled = !canAddBot;

        // 对局进行中主按钮变成“返回战局”，避免房主误点“开始”清空战绩重开。
        _startButton.Visible = isServer || _gameStarted;
        _startButton.Disabled = !_gameStarted && (!isServer || !ready);
    }

    private void OnStartPressed()
    {
        if (_game == null) return;
        if (_gameStarted) _game.ShowLobby(false);
        else _game.RequestStartGame();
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
