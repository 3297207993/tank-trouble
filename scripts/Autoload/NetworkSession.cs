using System;
using Godot;

namespace TankTrouble;

/// <summary>
/// 全局联机会话（autoload）：管理 ENet 传输、连接生命周期和进入游戏场景的握手。
/// 对应原项目 NetworkManager + UnityTransport + HostController 的基础设施部分。
/// 游戏状态同步由 HostGame 场景的 GameController 负责。
/// </summary>
public partial class NetworkSession : Node
{
    public const ushort DefaultPort = 7777;

    /// <summary>最多同时连接的客户端数（不含房主本人，合计最多 16 名真人）。</summary>
    public const int MaxClients = 15;

    private const double ConnectTimeoutSeconds = 8.0;

    public enum SessionKind
    {
        None,
        Host,
        Client,
    }

    public static NetworkSession Instance { get; private set; }

    public SessionKind Kind { get; private set; } = SessionKind.None;
    public bool IsHost => Kind == SessionKind.Host;
    public bool IsClientOnly => Kind == SessionKind.Client;

    /// <summary>本机玩家在房间里的逻辑 id（房主为 1，客户端由服务器分配，≥2）。</summary>
    public ulong LocalPlayerId { get; private set; }

    public ushort GamePort { get; private set; } = DefaultPort;

    /// <summary>客户端正在连接（等待 ConnectedToServer）时为 true。</summary>
    public bool IsConnecting { get; private set; }

    // ---- 供 HostGame / JoinRoomView 订阅的事件 ----
    public event Action<long> PeerConnectedNotify;
    public event Action<long, string> ClientJoinRequested;
    public event Action<long> PeerDisconnectedNotify;
    public event Action ServerLeftNotify;
    public event Action ConnectFailedNotify;

    private ENetMultiplayerPeer _peer;
    private string _pendingClientName = string.Empty;
    private double _connectStartedAt;

    public override void _Ready()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;

        // 启动时读取并应用音量 / 显示设置，初始化语言。
        SoundSettings.ApplyOnStartup();
        DisplaySettings.ApplyOnStartup();
        _ = Localization.Current;

        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        Multiplayer.PeerConnected -= OnPeerConnected;
        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        Multiplayer.ConnectedToServer -= OnConnectedToServer;
        Multiplayer.ConnectionFailed -= OnConnectionFailed;
        Multiplayer.ServerDisconnected -= OnServerDisconnected;
        ClosePeer();
    }

    /// <summary>以房主身份开始监听（同时是服务器和本地客户端）。</summary>
    public Error StartHost(ushort port = DefaultPort)
    {
        Leave();
        var peer = new ENetMultiplayerPeer();
        Error error = peer.CreateServer(port, MaxClients);
        if (error != Error.Ok)
        {
            GD.PushError($"[Net] 无法在端口 {port} 开房：{error}");
            return error;
        }

        _peer = peer;
        Multiplayer.MultiplayerPeer = _peer;
        Kind = SessionKind.Host;
        GamePort = port;
        LocalPlayerId = 1;
        GD.Print($"[Net] 房主已启动，监听端口 {port}");
        return Error.Ok;
    }

    /// <summary>以客户端身份连接房主。连接成功后在 ConnectedToServer 里自动发送加入请求。</summary>
    public Error BeginClientJoin(string playerName, string address, ushort port)
    {
        Leave();
        var peer = new ENetMultiplayerPeer();
        Error error = peer.CreateClient(address, port);
        if (error != Error.Ok)
        {
            GD.PushWarning($"[Net] 无法连接 {address}:{port}：{error}");
            peer.Close();
            return error;
        }

        _peer = peer;
        Multiplayer.MultiplayerPeer = _peer;
        Kind = SessionKind.Client;
        IsConnecting = true;
        _connectStartedAt = NowSeconds();
        _pendingClientName = TextUtil.ClampName((playerName ?? string.Empty).Trim());
        GamePort = port;
        GD.Print($"[Net] 正在连接 {address}:{port}");
        return Error.Ok;
    }

    /// <summary>关闭连接、停止监听，恢复到未联机状态。可重复调用。</summary>
    public void Leave()
    {
        Kind = SessionKind.None;
        IsConnecting = false;
        LocalPlayerId = 0;
        _pendingClientName = string.Empty;
        ClosePeer();
    }

    private void ClosePeer()
    {
        if (_peer != null)
        {
            try { _peer.Close(); } catch (Exception) { /* 已断开时忽略 */ }
            _peer = null;
        }
        if (Multiplayer.MultiplayerPeer != null)
        {
            try { Multiplayer.MultiplayerPeer = null; } catch (Exception) { /* 忽略 */ }
        }
    }

    /// <summary>房主踢掉一个真实客户端连接。</summary>
    public void Kick(long peerId)
    {
        if (!IsHost || _peer == null) return;
        _peer.DisconnectPeer((int)peerId);
    }

    /// <summary>房主批准加入并通知该客户端加载游戏场景，同时告诉它分配到的逻辑玩家 id。</summary>
    public void SendEnterGame(long peerId, ulong logicalPlayerId)
    {
        if (!IsHost) return;
        RpcId(peerId, nameof(EnterGameRpc), unchecked((long)logicalPlayerId));
    }

    public override void _Process(double delta)
    {
        if (Kind != SessionKind.Client || !IsConnecting) return;
        if (NowSeconds() - _connectStartedAt < ConnectTimeoutSeconds) return;

        // ENet 自带的超时较长，这里补一个 8 秒的界面级超时，让玩家尽快得到失败提示。
        GD.PushWarning("[Net] 连接超时");
        Kind = SessionKind.None;
        IsConnecting = false;
        ClosePeer();
        ConnectFailedNotify?.Invoke();
    }

    // ======================== 信号回调 ========================

    private void OnPeerConnected(long id)
    {
        if (!IsHost) return;
        GD.Print($"[Net] 客户端 {id} 已连接，等待加入请求");
        PeerConnectedNotify?.Invoke(id);
    }

    private void OnPeerDisconnected(long id)
    {
        if (!IsHost) return;
        GD.Print($"[Net] 客户端 {id} 已断开");
        PeerDisconnectedNotify?.Invoke(id);
    }

    private void OnConnectedToServer()
    {
        if (Kind != SessionKind.Client || !IsConnecting) return;
        IsConnecting = false;
        GD.Print("[Net] 已连接房主，发送加入请求");
        RpcId(1, nameof(RequestJoinRpc), _pendingClientName);
    }

    private void OnConnectionFailed()
    {
        if (Kind != SessionKind.Client) return;
        bool wasConnecting = IsConnecting;
        GD.PushWarning("[Net] 连接失败");
        Kind = SessionKind.None;
        IsConnecting = false;
        LocalPlayerId = 0;
        ClosePeer();
        if (wasConnecting) ConnectFailedNotify?.Invoke();
    }

    private void OnServerDisconnected()
    {
        if (Kind != SessionKind.Client) return;
        bool wasConnecting = IsConnecting;
        Kind = SessionKind.None;
        IsConnecting = false;
        LocalPlayerId = 0;
        ClosePeer();
        if (wasConnecting) ConnectFailedNotify?.Invoke();
        else ServerLeftNotify?.Invoke();
    }

    // ======================== RPC（/root/NetworkSession 在所有端路径一致） ========================

    /// <summary>客户端连上后发给房主：把填写的名字登记进房间。</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestJoinRpc(string playerName)
    {
        if (!IsHost) return;
        long sender = Multiplayer.GetRemoteSenderId();
        ClientJoinRequested?.Invoke(sender, playerName ?? string.Empty);
    }

    /// <summary>房主批准加入：客户端加载 HostGame 场景，随后由该场景上报“就绪”并领取完整状态。</summary>
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void EnterGameRpc(long logicalPlayerId)
    {
        if (!IsClientOnly) return;
        LocalPlayerId = unchecked((ulong)logicalPlayerId);
        GD.Print($"[Net] 房主已接受加入，分配玩家 id {LocalPlayerId}，进入游戏场景");
        Error error = GetTree().ChangeSceneToFile("res://scenes/HostGame.tscn");
        if (error != Error.Ok) GD.PushError($"[Net] 切换游戏场景失败：{error}");
    }

    private static double NowSeconds() => Time.GetTicksMsec() / 1000.0;
}
