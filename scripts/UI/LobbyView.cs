using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 房间大厅：玩家列表、踢人、添加电脑、开始游戏。
/// 对应原项目 ConnectionViewManager + ConnectionView.uxml/ConnectionItem.uxml。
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
    private Label _headId;
    private ScrollContainer _listScroll;
    private VBoxContainer _listBox;
    private Label _hintLabel;
    private Button _addBotButton;
    private Button _quitButton;
    private Button _startButton;
    private bool _gameStarted;
    private string _hintOverride;

    public void Init(GameController game)
    {
        _game = game;
        Name = "Lobby";
        Theme = UiKit.CreateTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        BuildUi();
        _game.RosterChanged += RefreshFromGame;
    }

    public override void _ExitTree()
    {
        if (_game != null) _game.RosterChanged -= RefreshFromGame;
    }

    private void BuildUi()
    {
        _scrim = new ColorRect
        {
            Name = "Scrim",
            Color = ScrimSolid,
            MouseFilter = MouseFilterEnum.Stop,
        };
        AddChild(_scrim);
        UiKit.Fill(_scrim);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(center);
        UiKit.Fill(center);

        var card = new PanelContainer
        {
            Name = "Card",
            CustomMinimumSize = new Vector2(760f, 0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
        };
        card.AddThemeStyleboxOverride("panel", UiKit.Box(UiKit.CardDark, 18, new Color(1f, 1f, 1f, 0.10f), 1, 36, 30, 36, 26));
        center.AddChild(UiKit.Margin(card, 24, 24, 24, 24));

        var body = UiKit.VBox(0);
        card.AddChild(body);

        // ---- 标题行 ----
        var head = UiKit.HBox(12);
        _title = UiKit.Label("", 44, UiKit.Text);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(_title);

        var countBadge = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ShrinkEnd, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        countBadge.AddThemeStyleboxOverride("panel", UiKit.Box(new Color(242f / 255f, 181f / 255f, 68f / 255f, 0.12f), 14, null, 0, 14, 4));
        _countLabel = UiKit.Label("", 20, UiKit.Amber, HorizontalAlignment.Center);
        countBadge.AddChild(_countLabel);
        head.AddChild(countBadge);
        body.AddChild(head);

        _subtitle = UiKit.Label("", 19, UiKit.TextMuted);
        _subtitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(UiKit.Margin(_subtitle, 0, 6, 0, 20));

        // ---- 表头 ----
        var listHead = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        listHead.AddThemeStyleboxOverride("panel", UiKit.Box(Colors.Transparent, 0, new Color(1f, 1f, 1f, 0.08f), 0, 16, 0, 16, 8));
        // 只保留下边框：单独设置 BorderWidthBottom=1。
        var headStyle = (StyleBoxFlat)listHead.GetThemeStylebox("panel");
        headStyle.BorderWidthBottom = 1;
        var headRow = UiKit.HBox(0);
        _headName = UiKit.Label("", 20, UiKit.TextFaint);
        _headName.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        headRow.AddChild(_headName);

        _headId = UiKit.Label("ID", 20, UiKit.TextFaint);
        _headId.CustomMinimumSize = new Vector2(110f, 0f);
        headRow.AddChild(_headId);

        var headKick = UiKit.Label("", 20, UiKit.TextFaint, HorizontalAlignment.Center);
        headKick.CustomMinimumSize = new Vector2(76f, 0f);
        headRow.AddChild(headKick);
        listHead.AddChild(headRow);
        body.AddChild(UiKit.Margin(listHead, 0, 0, 0, 8));

        // ---- 玩家列表 ----
        _listBox = UiKit.VBox(8);
        _listScroll = new ScrollContainer
        {
            Name = "List",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            CustomMinimumSize = new Vector2(0f, 150f),
        };
        _listScroll.AddChild(_listBox);
        body.AddChild(UiKit.Margin(_listScroll, 0, 0, 0, 8));

        _hintLabel = UiKit.Label("", 19, UiKit.TextMuted);
        _hintLabel.CustomMinimumSize = new Vector2(0f, 26f);
        body.AddChild(_hintLabel);

        // ---- 底部按钮 ----
        var actions = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        actions.AddThemeConstantOverride("separation", 14);
        body.AddChild(UiKit.Margin(actions, 0, 14, 0, 0));

        _addBotButton = UiKit.Button("", UiKit.ButtonKind.Ghost, 29, 150, 52);
        _addBotButton.Name = "AddBot";
        _addBotButton.Pressed += () => _game.AddBot();
        actions.AddChild(_addBotButton);

        _quitButton = UiKit.Button("", UiKit.ButtonKind.Ghost, 29, 150, 52);
        _quitButton.Name = "Quit";
        _quitButton.Pressed += () => _game.LeaveToMenu();
        actions.AddChild(_quitButton);

        _startButton = UiKit.Button("", UiKit.ButtonKind.Primary, 29, 150, 52);
        _startButton.Name = "Start";
        _startButton.Pressed += () => _game.RequestStartGame();
        _startButton.Disabled = true;
        actions.AddChild(_startButton);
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
            _hintLabel.AddThemeColorOverride("font_color", UiKit.Danger);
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
            _hintLabel.AddThemeColorOverride("font_color", UiKit.Danger);
        }
        else
        {
            _hintLabel.Text = ready
                ? Localization.Get(isServer ? "lobby.ready" : "lobby.waitingForHost")
                : Localization.Get(isServer ? "lobby.waitingOrBot" : "lobby.waitingForHost");
            _hintLabel.AddThemeColorOverride("font_color", ready ? UiKit.Amber : UiKit.TextMuted);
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
            _listBox.AddChild(BuildRow(data));
    }

    private Control BuildRow(PlayerData data)
    {
        bool isLocal = _game.LocalPlayerId == data.ClientId;
        bool isHost = data.ClientId == 1;

        var row = new PanelContainer
        {
            Name = "PlayerRow",
            CustomMinimumSize = new Vector2(0f, 64f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        row.AddThemeStyleboxOverride("panel", UiKit.Box(isLocal ? new Color(242f / 255f, 181f / 255f, 68f / 255f, 0.16f) : UiKit.White005, 10, null, 0, 16, 0));

        var content = UiKit.HBox(0);
        row.AddChild(content);

        var main = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
            ClipContents = true,
        };
        main.AddThemeConstantOverride("separation", 12);

        string playerName = string.IsNullOrEmpty(data.Name) ? Localization.Get("lobby.bot") : data.Name;
        // 昵称最长 64 字节；大厅里最多显示约 10 个字符，超出用省略号（完整名字放在悬浮提示里）。
        string shownName = playerName.Length > 10 ? playerName.Substring(0, 9) + "…" : playerName;
        Label nameLabel = UiKit.Label(shownName, 30, new Color(235f / 255f, 235f / 255f, 235f / 255f));
        nameLabel.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        nameLabel.TooltipText = playerName;
        main.AddChild(nameLabel);

        string roleText = isHost ? Localization.Get("lobby.roleHost") : (isLocal ? Localization.Get("lobby.roleYou") : string.Empty);
        if (roleText.Length > 0)
        {
            var roleBadge = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            roleBadge.AddThemeStyleboxOverride("panel", UiKit.Box(new Color(242f / 255f, 181f / 255f, 68f / 255f, 0.14f), 8, null, 0, 10, 2));
            roleBadge.AddChild(UiKit.Label(roleText, 18, UiKit.Amber, HorizontalAlignment.Center));
            main.AddChild(roleBadge);
        }
        // 把名字和身份标签留在左侧，剩余空间用占位撑开，ID 与踢出按钮仍与表头对齐。
        main.AddChild(UiKit.Spacer());
        content.AddChild(main);

        Label idLabel = UiKit.Label(data.IsBot ? Localization.Get("lobby.bot") : "ID: " + data.ClientId, 20, UiKit.TextFaint);
        idLabel.CustomMinimumSize = new Vector2(110f, 0f);
        content.AddChild(idLabel);

        Button kick = UiKit.Button(Localization.Get("lobby.kick"), UiKit.ButtonKind.Danger, 20, 76, 36, 8);
        kick.Name = "Kick";
        kick.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        kick.Visible = _game.IsServer;
        kick.Disabled = isLocal;
        ulong capturedId = data.ClientId;
        kick.Pressed += () => _game.KickPlayer(capturedId);
        content.AddChild(kick);

        return row;
    }
}
