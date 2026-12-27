using System;
using System.Net;
using System.Threading.Tasks;
using Godot;

namespace TankTrouble;

/// <summary>
/// 加入房间界面：界面布局定义在 scenes/JoinRoom.tscn，房间行来自 scenes/ui/RoomRow.tscn。
/// 本脚本负责表单校验、DNS 解析、连接流程与附近的房间列表刷新。
/// </summary>
public partial class JoinRoomView : Control
{
    private const string MenuScenePath = "res://scenes/MainMenu.tscn";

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
    private PackedScene _roomRowScene;

    private ushort _defaultPort = NetworkSession.DefaultPort;
    private bool _connecting;
    private bool _destroyed;
    private bool _english;

    public override void _Ready()
    {
        _destroyed = false;

        _title = GetNode<Label>("%Title");
        _subtitle = GetNode<Label>("%Subtitle");
        _discoverTitle = GetNode<Label>("%DiscoverTitle");
        _refreshButton = GetNode<Button>("%Refresh");
        _roomScroll = GetNode<ScrollContainer>("%Rooms");
        _roomList = GetNode<VBoxContainer>("%RoomList");
        _discoverHint = GetNode<Label>("%DiscoverHint");
        _nameLabel = GetNode<Label>("%NameLabel");
        _addressLabel = GetNode<Label>("%AddressLabel");
        _portLabel = GetNode<Label>("%PortLabel");
        _nameInput = GetNode<LineEdit>("%NameInput");
        _addressInput = GetNode<LineEdit>("%AddressInput");
        _portInput = GetNode<LineEdit>("%PortInput");
        _tip = GetNode<Label>("%Tip");
        _okButton = GetNode<Button>("%Confirm");
        _quitButton = GetNode<Button>("%Quit");
        _browser = GetNode<RoomBrowser>("%RoomBrowser");
        _roomRowScene = GD.Load<PackedScene>("res://scenes/ui/RoomRow.tscn");

        _defaultPort = NetworkSession.DefaultPort;
        _portInput.PlaceholderText = _defaultPort.ToString();

        _okButton.Pressed += Connect;
        _quitButton.Pressed += OnQuitPressed;
        _refreshButton.Pressed += () => _browser.ProbeNow();
        _nameInput.TextChanged += OnNameChanged;
        _addressInput.TextChanged += OnAddressChanged;
        _portInput.TextChanged += OnPortChanged;
        _nameInput.TextSubmitted += _ => Connect();
        _addressInput.TextSubmitted += _ => Connect();
        _portInput.TextSubmitted += _ => Connect();

        _browser.RoomsChanged += RefreshRooms;
        _browser.RoomSelected += OnRoomSelected;

        NetworkSession.Instance.ConnectFailedNotify += OnConnectFailed;
        // 已连上房主、但还没收到“进入游戏”握手时房主离开，也视为连接失败，避免界面卡在“正在连接”。
        NetworkSession.Instance.ServerLeftNotify += OnConnectFailed;

        _nameInput.Text = PlayerProfile.ClientName ?? string.Empty;

        ApplyLanguage();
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

    private void ApplyLanguage()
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
        {
            var row = _roomRowScene.Instantiate<RoomRow>();
            row.Selected += OnRoomSelected;
            _roomList.AddChild(row);
            row.Bind(room, _english);
        }

        // 最多露两行（52 + 6 间距），再多就列表内部滚动。
        _roomScroll.CustomMinimumSize = new Vector2(0f, Mathf.Min(116f, count == 0 ? 0f : count * 58f - 6f));

        if (count == 0)
            SetDiscoverHint(Localization.Get("join.searchingOrManual"), false);
        else
            SetDiscoverHint(Localization.FormatCount("join.roomsFound", count), false);
    }

    private void SetDiscoverHint(string text, bool error)
    {
        if (_discoverHint == null) return;
        _discoverHint.Text = text;
        _discoverHint.ThemeTypeVariation = error ? "DiscoverHintErrorLabel" : "DiscoverHintLabel";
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

        // 没填或填对了用主题里的默认输入框样式，填错了切到红色描边的变体。
        _addressInput.ThemeTypeVariation = !addressEmpty && !addressOk ? "LineEditError" : string.Empty;
        _portInput.ThemeTypeVariation = !portEmpty && !portOk ? "LineEditError" : string.Empty;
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
        _tip.ThemeTypeVariation = isError ? "TipErrorLabel" : "TipLabel";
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
