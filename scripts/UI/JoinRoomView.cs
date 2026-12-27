using System;
using System.Net;
using System.Threading.Tasks;
using Godot;

namespace TankTrouble;

/// <summary>
/// 加入房间界面：附近的房间列表 + 名字 / 地址 / 端口表单。
/// 对应原项目 ClientViewManager + ClientView.uxml/uss；“附近的房间”数据来自 RoomBrowser。
/// </summary>
public partial class JoinRoomView : Control
{
    private const string MenuScenePath = "res://scenes/MainMenu.tscn";
    private static readonly Color FieldBg = new(245f / 255f, 242f / 255f, 234f / 255f);
    private static readonly Color FieldText = new(32f / 255f, 36f / 255f, 42f / 255f);
    private static readonly Color ErrorColor = new(0.93f, 0.41f, 0.35f);

    private Label _title;
    private Label _subtitle;
    private Label _discoverTitle;
    private Button _refreshButton;
    private ScrollContainer _roomScroll;
    private VBoxContainer _roomList;
    private Label _discoverHint;
    private Label _nameLabel;
    private Label _addressLabel;
    private Label _portLabel;
    private LineEdit _nameInput;
    private LineEdit _addressInput;
    private LineEdit _portInput;
    private Label _tip;
    private Button _okButton;
    private Button _quitButton;

    private RoomBrowser _browser;
    private ushort _defaultPort = NetworkSession.DefaultPort;
    private bool _connecting;
    private bool _destroyed;
    private bool _english;

    public override void _Ready()
    {
        _destroyed = false;
        Theme = UiKit.CreateTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildUi();

        _defaultPort = NetworkSession.DefaultPort;
        _portInput.PlaceholderText = _defaultPort.ToString();

        NetworkSession.Instance.ConnectFailedNotify += OnConnectFailed;
        // 已连上房主、但还没收到“进入游戏”握手时房主离开，也视为连接失败，避免界面卡在“正在连接”。
        NetworkSession.Instance.ServerLeftNotify += OnConnectFailed;

        _nameInput.Text = PlayerProfile.ClientName ?? string.Empty;

        BuildUiLanguageState();
        RefreshRooms();
        RefreshInputState();
        _nameInput.GrabFocus();
    }

    public override void _ExitTree()
    {
        _destroyed = true;
        if (NetworkSession.Instance != null)
        {
            NetworkSession.Instance.ConnectFailedNotify -= OnConnectFailed;
            NetworkSession.Instance.ServerLeftNotify -= OnConnectFailed;
        }
        if (_browser != null)
        {
            _browser.RoomsChanged -= RefreshRooms;
            _browser.RoomSelected -= OnRoomSelected;
        }
    }

    // ======================== 界面构建 ========================

    private void BuildUi()
    {
        var background = new ColorRect
        {
            Name = "Background",
            Color = new Color(20f / 255f, 33f / 255f, 55f / 255f, 1f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(background);
        UiKit.Fill(background);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(center);
        UiKit.Fill(center);

        var card = new PanelContainer
        {
            Name = "Card",
            CustomMinimumSize = new Vector2(640f, 0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
        };
        card.AddThemeStyleboxOverride("panel", UiKit.Box(UiKit.CardGlass, 18, new Color(1f, 1f, 1f, 0.10f), 1, 44, 34, 44, 30));
        center.AddChild(UiKit.Margin(card, 24, 24, 24, 24));

        var body = UiKit.VBox(0);
        card.AddChild(body);

        _title = UiKit.Label("", 44, UiKit.Text);
        body.AddChild(_title);

        _subtitle = UiKit.Label("", 19, UiKit.TextMuted);
        _subtitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(UiKit.Margin(_subtitle, 0, 0, 0, 20));

        // ---- 附近的房间 ----
        var discover = UiKit.VBox(0);
        var discoverHead = UiKit.HBox(8);
        _discoverTitle = UiKit.Label("", 22, UiKit.TextSoft);
        _discoverTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        discoverHead.AddChild(_discoverTitle);

        _refreshButton = UiKit.Button("", UiKit.ButtonKind.Ghost, 19, 88, 34, 8);
        _refreshButton.Name = "Refresh";
        _refreshButton.Pressed += () => _browser?.ProbeNow();
        discoverHead.AddChild(_refreshButton);
        discover.AddChild(UiKit.Margin(discoverHead, 0, 0, 0, 8));

        _roomList = UiKit.VBox(6);
        _roomScroll = new ScrollContainer
        {
            Name = "Rooms",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            CustomMinimumSize = new Vector2(0f, 0f),
        };
        _roomScroll.AddChild(_roomList);
        discover.AddChild(_roomScroll);

        _discoverHint = UiKit.Label("", 18, UiKit.TextMuted);
        _discoverHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _discoverHint.CustomMinimumSize = new Vector2(0f, 22f);
        discover.AddChild(UiKit.Margin(_discoverHint, 0, 4, 0, 0));
        body.AddChild(UiKit.Margin(discover, 0, 0, 0, 18));

        // ---- 表单 ----
        _nameLabel = AddFormRow(body, out _nameInput);
        _addressLabel = AddFormRow(body, out _addressInput);
        _portLabel = AddFormRow(body, out _portInput);
        _nameInput.Name = "NameInput";
        _addressInput.Name = "AddressInput";
        _portInput.Name = "PortInput";

        _nameInput.TextChanged += OnNameChanged;
        _addressInput.TextChanged += OnAddressChanged;
        _portInput.TextChanged += OnPortChanged;
        _nameInput.TextSubmitted += _ => Connect();
        _addressInput.TextSubmitted += _ => Connect();
        _portInput.TextSubmitted += _ => Connect();

        _tip = UiKit.Label("", 20, new Color(UiKit.Text.R, UiKit.Text.G, UiKit.Text.B, 0.8f), HorizontalAlignment.Center);
        _tip.CustomMinimumSize = new Vector2(0f, 26f);
        body.AddChild(_tip);

        var actions = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        actions.AddThemeConstantOverride("separation", 26);
        body.AddChild(UiKit.Margin(actions, 0, 18, 0, 0));

        _okButton = UiKit.Button("", UiKit.ButtonKind.Primary, 29, 160, 52);
        _okButton.Name = "Confirm";
        _okButton.Pressed += Connect;
        actions.AddChild(_okButton);

        _quitButton = UiKit.Button("", UiKit.ButtonKind.Ghost, 29, 160, 52);
        _quitButton.Name = "Quit";
        _quitButton.Pressed += OnQuitPressed;
        actions.AddChild(_quitButton);
    }

    private Label AddFormRow(VBoxContainer parent, out LineEdit input)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0f, 52f), MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 0);

        var label = UiKit.Label("", 28, UiKit.TextSoft, HorizontalAlignment.Right);
        label.CustomMinimumSize = new Vector2(84f, 0f);
        row.AddChild(UiKit.Margin(label, 0, 0, 18, 0));

        input = new LineEdit
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 52f),
            SelectAllOnFocus = false,
            CaretBlink = true,
        };
        input.AddThemeFontSizeOverride("font_size", 26);
        input.AddThemeColorOverride("font_color", FieldText);
        input.AddThemeColorOverride("font_selected_color", FieldText);
        input.AddThemeColorOverride("caret_color", FieldText);
        input.AddThemeColorOverride("selection_color", new Color(242f / 255f, 181f / 255f, 68f / 255f, 0.35f));
        input.AddThemeColorOverride("font_placeholder_color", new Color(120f / 255f, 124f / 255f, 130f / 255f, 0.75f));
        ApplyFieldStyle(input, false);
        row.AddChild(input);

        parent.AddChild(UiKit.Margin(row, 0, 0, 0, 14));
        return label;
    }

    private static void ApplyFieldStyle(LineEdit edit, bool error)
    {
        Color border = error ? ErrorColor : new Color(1f, 1f, 1f, 0.10f);
        Color focusBorder = error ? ErrorColor : UiKit.Amber;
        StyleBoxFlat normal = UiKit.Box(FieldBg, 9, border, 1, 12, 0);
        StyleBoxFlat focus = UiKit.Box(FieldBg, 9, focusBorder, 1, 12, 0);
        edit.AddThemeStyleboxOverride("normal", normal);
        edit.AddThemeStyleboxOverride("focus", focus);
        edit.AddThemeStyleboxOverride("read_only", normal);
    }

    private void BuildUiLanguageState()
    {
        _english = Localization.Current == GameLanguage.English;
        float labelWidth = _english ? 112f : 84f;
        _nameLabel.CustomMinimumSize = new Vector2(labelWidth, 0f);
        _addressLabel.CustomMinimumSize = new Vector2(labelWidth, 0f);
        _portLabel.CustomMinimumSize = new Vector2(labelWidth, 0f);

        _title.Text = Localization.Get("join.title");
        _subtitle.Text = Localization.Get("join.subtitle");
        _discoverTitle.Text = Localization.Get("join.nearbyRooms");
        _refreshButton.Text = Localization.Get("join.refresh");
        _nameLabel.Text = Localization.Get("join.name");
        _addressLabel.Text = Localization.Get("join.address");
        _portLabel.Text = Localization.Get("join.port");
        _okButton.Text = Localization.Get("join.confirm");
        _quitButton.Text = Localization.Get("join.quit");

        if (_browser == null)
        {
            _browser = new RoomBrowser { Name = "RoomBrowser" };
            _browser.RoomsChanged += RefreshRooms;
            _browser.RoomSelected += OnRoomSelected;
            AddChild(_browser);
        }
    }

    // ======================== 附近的房间 ========================

    private void RefreshRooms()
    {
        if (_roomList == null) return;

        foreach (Node child in _roomList.GetChildren())
        {
            _roomList.RemoveChild(child);
            child.QueueFree();
        }

        if (_browser == null) return;

        if (!_browser.DiscoveryAvailable)
        {
            _roomScroll.CustomMinimumSize = new Vector2(0f, 0f);
            SetDiscoverHint(Localization.Get("join.discoveryUnavailable"), true);
            return;
        }

        int count = _browser.Rooms.Count;
        foreach (DiscoveredRoom room in _browser.Rooms)
            _roomList.AddChild(BuildRoomRow(room));

        // 最多露两行（52 + 6 间距），再多就列表内部滚动。
        _roomScroll.CustomMinimumSize = new Vector2(0f, Mathf.Min(116f, count == 0 ? 0f : count * 58f - 6f));

        if (count == 0)
            SetDiscoverHint(Localization.Get("join.searchingOrManual"), false);
        else
            SetDiscoverHint(Localization.FormatCount("join.roomsFound", count), false);
    }

    private Button BuildRoomRow(DiscoveredRoom room)
    {
        bool inGame = room.Info.InGame;
        var row = new Button
        {
            Name = "RoomRow",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0f, 52f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipContents = true,
            Modulate = inGame ? new Color(1f, 1f, 1f, 0.55f) : Colors.White,
        };
        row.AddThemeStyleboxOverride("normal", UiKit.Box(UiKit.White005, 8, null, 0, 14, 0));
        row.AddThemeStyleboxOverride("hover", UiKit.Box(UiKit.White010, 8, null, 0, 14, 0));
        row.AddThemeStyleboxOverride("pressed", UiKit.Box(UiKit.White016, 8, null, 0, 14, 0));
        row.AddThemeStyleboxOverride("disabled", UiKit.Box(UiKit.White005, 8, null, 0, 14, 0));
        row.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        var content = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        content.AddThemeConstantOverride("separation", 0);
        row.AddChild(content);
        content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var main = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        main.AddThemeConstantOverride("separation", 12);

        string roomName = string.IsNullOrEmpty(room.Info.RoomName) ? Localization.Get("join.unnamedRoom") : room.Info.RoomName;
        Label nameLabel = UiKit.Label(roomName, 23, new Color(235f / 255f, 235f / 255f, 235f / 255f));
        nameLabel.ClipText = true;
        nameLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        nameLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        main.AddChild(nameLabel);

        string hostName = string.IsNullOrEmpty(room.Info.HostName) ? Localization.Get("join.unknownHost") : room.Info.HostName;
        Label hostLabel = UiKit.Label(hostName, 18, new Color(UiKit.Text.R, UiKit.Text.G, UiKit.Text.B, 0.5f));
        hostLabel.ClipText = true;
        hostLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        hostLabel.CustomMinimumSize = new Vector2(_english ? 130f : 140f, 0f);
        hostLabel.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        main.AddChild(hostLabel);

        content.AddChild(main);

        Label players = UiKit.Label(Localization.FormatCount("join.roomPlayers", room.Info.Players), 19,
            new Color(UiKit.Text.R, UiKit.Text.G, UiKit.Text.B, 0.65f), HorizontalAlignment.Right);
        players.CustomMinimumSize = new Vector2(_english ? 92f : 64f, 0f);
        players.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        content.AddChild(players);

        Label state = UiKit.Label(Localization.Get(inGame ? "join.roomInGame" : "join.roomLobby"), 18, UiKit.Amber, HorizontalAlignment.Right);
        state.CustomMinimumSize = new Vector2(_english ? 84f : 64f, 0f);
        state.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        content.AddChild(state);

        DiscoveredRoom captured = room;
        row.Pressed += () => _browser?.SelectRoom(captured);
        return row;
    }

    private void SetDiscoverHint(string text, bool error)
    {
        if (_discoverHint == null) return;
        _discoverHint.Text = text;
        _discoverHint.AddThemeColorOverride("font_color", error ? UiKit.Danger : UiKit.TextMuted);
    }

    private void OnRoomSelected(DiscoveredRoom room)
    {
        if (room == null) return;
        _addressInput.Text = room.Address;
        _portInput.Text = room.Info.GamePort != 0 ? room.Info.GamePort.ToString() : string.Empty;
        RefreshInputState();
        SetTip(Localization.Format("join.selected", room.Info.RoomName, room.Address, room.Info.GamePort), false);
    }

    // ======================== 表单校验与连接 ========================

    private void OnNameChanged(string text)
    {
        PlayerProfile.ClientName = text;
        RefreshInputState();
    }

    private void OnAddressChanged(string text)
    {
        // 地址里自带端口（如 http://example.com:7788）时同步到端口栏，让玩家看到实际用的端口。
        if (ServerAddress.TryParse(text, out _, out ushort? urlPort, out _) && urlPort.HasValue)
        {
            string portText = urlPort.Value.ToString();
            if (_portInput.Text != portText) _portInput.Text = portText;
        }
        RefreshInputState();
    }

    private void OnPortChanged(string text)
    {
        RefreshInputState();
    }

    private void RefreshInputState()
    {
        if (_okButton == null) return;

        bool nameEmpty = string.IsNullOrWhiteSpace(_nameInput.Text);
        bool addressEmpty = string.IsNullOrWhiteSpace(_addressInput.Text);
        bool portEmpty = string.IsNullOrWhiteSpace(_portInput.Text);
        bool addressOk = ServerAddress.TryParse(_addressInput.Text, out _, out _, out string addressError);
        bool portOk = ServerAddress.TryParsePort(_portInput.Text, out _, out string portError);

        ApplyFieldStyle(_addressInput, !addressEmpty && !addressOk);
        ApplyFieldStyle(_portInput, !portEmpty && !portOk);
        _portInput.PlaceholderText = _defaultPort.ToString();

        // 名字必填：空着会沿用静态默认值“房主”，和大厅里的房主重名。
        if (!addressEmpty && !addressOk) SetTip(addressError, true);
        else if (!portEmpty && !portOk) SetTip(portError, true);
        else if (nameEmpty) SetTip(Localization.Get("join.nameRequired"), false);
        else SetTip(string.Empty, false);

        _okButton.Disabled = !(!nameEmpty && addressOk && portOk && !_connecting);
    }

    private void SetTip(string text, bool isError = false)
    {
        if (_tip == null) return;
        _tip.Text = text;
        _tip.AddThemeColorOverride("font_color", isError ? ErrorColor : new Color(UiKit.Text.R, UiKit.Text.G, UiKit.Text.B, 0.8f));
    }

    private async void Connect()
    {
        if (_connecting) return;

        string name = (_nameInput.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            RefreshInputState();
            SetTip(Localization.Get("join.nameRequired"), true);
            return;
        }

        if (!ServerAddress.TryParse(_addressInput.Text, out string host, out ushort? addressPort, out string error))
        {
            RefreshInputState();
            SetTip(error, true);
            return;
        }
        if (!ServerAddress.TryParsePort(_portInput.Text, out ushort? fieldPort, out error))
        {
            RefreshInputState();
            SetTip(error, true);
            return;
        }

        // 端口栏 > 地址里写的端口 > 默认端口。
        ushort port = fieldPort ?? addressPort ?? _defaultPort;

        _connecting = true;
        RefreshInputState();
        SetTip(Localization.Get("join.resolving"));

        try
        {
            string address = host;
            if (!IPAddress.TryParse(host, out _))
            {
                string resolved = await Task.Run(() => ServerAddress.Resolve(host));
                if (_destroyed || !IsInstanceValid(this)) return;
                if (resolved == null)
                {
                    _connecting = false;
                    RefreshInputState();
                    SetTip(Localization.Format("join.resolveFailed", host), true);
                    return;
                }
                address = resolved;
            }

            if (_destroyed || !IsInstanceValid(this)) return;

            // 去掉首尾空白后再交给服务器，大厅里不会出现“ 张三 ”这种名字。
            PlayerProfile.ClientName = name;
            Error err = NetworkSession.Instance.BeginClientJoin(name, address, port);
            if (err == Error.Ok)
                SetTip(Localization.Format("join.connecting", host, port));
            else
            {
                _connecting = false;
                RefreshInputState();
                SetTip(Localization.Get("join.connectFailed"), true);
            }
        }
        catch (Exception e)
        {
            GD.PushError(e.ToString());
            if (_destroyed || !IsInstanceValid(this)) return;
            _connecting = false;
            RefreshInputState();
            SetTip(Localization.Get("join.connectFailed"), true);
        }
    }

    private void OnConnectFailed()
    {
        if (_destroyed) return;
        _connecting = false;
        RefreshInputState();
        SetTip(Localization.Get("join.connectFailed"), true);
    }

    private void OnQuitPressed()
    {
        NetworkSession.Instance.Leave();
        GetTree().ChangeSceneToFile(MenuScenePath);
    }
}
