using System;
using System.Text;
using Godot;

namespace TankTrouble;

/// <summary>
/// 房主端的房间公告：每隔一秒把房间信息发到局域网，并单播回应客户端的探测。
/// 发现功能只是锦上添花，任何一步失败都不会影响联机。
/// </summary>
public partial class RoomBeacon : Node
{
    /// <summary>房间名。留空时自动用“&lt;电脑名&gt; 的房间”，同一局域网里多间房也能区分开。</summary>
    public string RoomName = string.Empty;

    /// <summary>公告间隔（秒）。客户端超过 4 秒收不到公告就会把房间移除。</summary>
    public float AnnounceInterval = 1f;

    /// <summary>当前人数（含电脑玩家）；房主自己至少算一名玩家。</summary>
    public Func<int> PlayerCountProvider;

    /// <summary>是否已经开局。</summary>
    public Func<bool> InGameProvider;

    public ushort GamePort = 7777;

    private DiscoveryChannel _channel;
    private ulong _roomId;
    private string _hostName;
    private string _resolvedRoomName;
    private double _nextAnnounceTime;

    public override void _Ready()
    {
        _hostName = PlayerProfile.EffectiveName;
        _resolvedRoomName = string.IsNullOrWhiteSpace(RoomName) ? MakeDefaultRoomName() : RoomName;
        _roomId = DiscoveryProtocol.NewRoomId();
        if (AnnounceInterval < 0.2f) AnnounceInterval = 0.2f;

        _channel = new DiscoveryChannel();
        if (!_channel.Start(DiscoveryProtocol.DefaultPort, DiscoveryProtocol.DefaultMulticastAddress))
        {
            GD.PushWarning("[LAN] 房间发现启动失败：没有找到可用的网络接口，其他玩家需要手动填写地址。");
            _channel = null;
            return;
        }

        Announce();
    }

    public override void _Process(double delta)
    {
        if (_channel == null) return;

        // 有客户端来问就立刻回一包，让刷新按钮点下去马上有结果。
        while (_channel.TryDequeue(out DiscoveryChannel.Packet packet))
        {
            if (!DiscoveryProtocol.TryDecode(packet.Data, packet.Length, out byte type, out _)) continue;
            if (type != DiscoveryProtocol.TypeProbe) continue;
            _channel.Reply(packet, DiscoveryProtocol.EncodeAnnounce(BuildInfo()));
        }

        if (NowSeconds() >= _nextAnnounceTime) Announce();
    }

    private void Announce()
    {
        _nextAnnounceTime = NowSeconds() + AnnounceInterval;
        _channel.Send(DiscoveryProtocol.EncodeAnnounce(BuildInfo()));
    }

    private DiscoveryProtocol.RoomInfo BuildInfo()
    {
        int players = PlayerCountProvider != null ? PlayerCountProvider() : 0;
        if (players < 1) players = 1;

        return new DiscoveryProtocol.RoomInfo
        {
            RoomId = _roomId,
            RoomName = _resolvedRoomName,
            HostName = _hostName,
            GamePort = GamePort,
            Players = (byte)Mathf.Clamp(players, 0, 255),
            InGame = InGameProvider != null && InGameProvider(),
        };
    }

    private static string MakeDefaultRoomName()
    {
        // 同一局域网里可能开着好几间房，用电脑名区分比全都叫“房主的房间”清楚。
        string fullName = Localization.Format("room.defaultName", System.Environment.MachineName);
        return Encoding.UTF8.GetString(DiscoveryProtocol.TruncateUtf8(fullName, DiscoveryProtocol.MaxNameBytes));
    }

    private static double NowSeconds() => Time.GetTicksMsec() / 1000.0;

    public override void _ExitTree()
    {
        if (_channel != null)
        {
            _channel.Stop();
            _channel = null;
        }
    }
}
