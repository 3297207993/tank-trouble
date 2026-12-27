using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 客户端搜到的房间。Address 用收到公告的来源地址，而不是房主自己报的 IP——
/// 房主不知道哪块网卡对这边可达。
/// </summary>
public sealed class DiscoveredRoom
{
    public DiscoveryProtocol.RoomInfo Info;
    public string Address;
    public long LastSeenTimestamp;
}

/// <summary>
/// 加入房间界面里的“附近的房间”：监听房主的组播公告。
/// 只负责发现和排序，界面由 JoinRoomView 根据事件自行刷新。
/// </summary>
public partial class RoomBrowser : Node
{
    /// <summary>超过这个时间没再收到公告，就认为房间已经不存在了。</summary>
    public const float ExpireSeconds = 4f;

    public const float ProbeInterval = 1f;

    public event Action<DiscoveredRoom> RoomSelected;

    /// <summary>房间列表（增、删、内容变化或到期）发生变化时触发。</summary>
    public event Action RoomsChanged;

    private readonly Dictionary<ulong, DiscoveredRoom> _rooms = new();
    private readonly List<DiscoveredRoom> _view = new();

    private DiscoveryChannel _channel;
    private float _nextProbeTime;

    /// <summary>发现通道是否可用；不可用时界面提示手动填写地址。</summary>
    public bool DiscoveryAvailable { get; private set; }

    /// <summary>按界面展示顺序排好的房间列表。</summary>
    public IReadOnlyList<DiscoveredRoom> Rooms => _view;

    public override void _Ready()
    {
        _channel = new DiscoveryChannel();
        if (_channel.Start(DiscoveryProtocol.DefaultPort, DiscoveryProtocol.DefaultMulticastAddress))
        {
            DiscoveryAvailable = true;
            ProbeNow();
        }
        else
        {
            DiscoveryAvailable = false;
            _channel = null;
        }
    }

    public override void _Process(double delta)
    {
        if (_channel == null || !_channel.IsRunning) return;

        float now = NowSeconds();
        if (now >= _nextProbeTime) ProbeNow();
        DrainIncoming();
    }

    public void ProbeNow()
    {
        _nextProbeTime = NowSeconds() + ProbeInterval;
        _channel?.Send(DiscoveryProtocol.EncodeProbe());
    }

    /// <summary>由界面在某一行被点击时调用，把选中的房间通知出去。</summary>
    public void SelectRoom(DiscoveredRoom room)
    {
        if (room != null) RoomSelected?.Invoke(room);
    }

    private void DrainIncoming()
    {
        bool changed = false;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();

        while (_channel.TryDequeue(out DiscoveryChannel.Packet packet))
        {
            if (!DiscoveryProtocol.TryDecode(packet.Data, packet.Length, out byte type, out DiscoveryProtocol.RoomInfo info)) continue;
            if (type != DiscoveryProtocol.TypeAnnounce) continue;

            if (!_rooms.TryGetValue(info.RoomId, out DiscoveredRoom room))
            {
                room = new DiscoveredRoom();
                _rooms.Add(info.RoomId, room);
                changed = true;
            }
            else if (!SameDisplayText(room.Info, info))
            {
                changed = true;
            }

            room.Info = info;
            room.Address = packet.Remote.Address.ToString();
            room.LastSeenTimestamp = now;
        }

        // 收不到公告就说明房主已经离开，或对方网络断了。
        List<ulong> expired = null;
        foreach (KeyValuePair<ulong, DiscoveredRoom> pair in _rooms)
        {
            if (!IsExpired(pair.Value, now)) continue;
            expired ??= new List<ulong>();
            expired.Add(pair.Key);
        }
        if (expired != null)
        {
            foreach (ulong id in expired) _rooms.Remove(id);
            changed = true;
        }

        if (changed) Rebuild();
    }

    private static bool IsExpired(DiscoveredRoom room, long now)
    {
        double elapsed = (now - room.LastSeenTimestamp) / (double)System.Diagnostics.Stopwatch.Frequency;
        return elapsed > ExpireSeconds;
    }

    private static bool SameDisplayText(in DiscoveryProtocol.RoomInfo a, in DiscoveryProtocol.RoomInfo b)
    {
        return a.Players == b.Players
            && a.InGame == b.InGame
            && a.RoomName == b.RoomName
            && a.HostName == b.HostName;
    }

    private void Rebuild()
    {
        _view.Clear();
        _view.AddRange(_rooms.Values);
        _view.Sort(CompareRooms);
        RoomsChanged?.Invoke();
    }

    private static int CompareRooms(DiscoveredRoom a, DiscoveredRoom b)
    {
        // 大厅中的房间排前面，人多的排前面。
        if (a.Info.InGame != b.Info.InGame) return a.Info.InGame ? 1 : -1;
        if (a.Info.Players != b.Info.Players) return b.Info.Players.CompareTo(a.Info.Players);
        return string.Compare(a.Info.RoomName, b.Info.RoomName, StringComparison.Ordinal);
    }

    private static float NowSeconds() => Time.GetTicksMsec() / 1000f;

    public override void _ExitTree()
    {
        if (_channel != null)
        {
            _channel.Stop();
            _channel = null;
        }
    }
}
