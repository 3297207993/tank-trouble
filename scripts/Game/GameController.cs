using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 联机对局控制器（HostGame 场景根节点）：房主同时是服务器，其他端是客户端。
/// 负责玩家列表 / 战绩、开局与结算、坦克与子弹的生成销毁、服务器权威判定和全部状态 RPC。
/// 对应原项目 PlayerListManager + MapGenerator 的网络部分 + ConnectionViewManager 的 RPC 部分。
/// </summary>
public partial class GameController : Node2D
{
    /// <summary>一局最多参与者（真人 + 电脑）。随机地图最小 5×5=25 格，保证每个参与者都有不重复的出生格。</summary>
    public const int MaxParticipants = 25;

    private const float EndRoundDelay = 2.0f;
    private const float BulletSnapshotInterval = 0.05f;
    private const string TankScenePath = "res://scenes/gameplay/Tank.tscn";
    private const string BulletScenePath = "res://scenes/gameplay/CommonBullet.tscn";

    public bool IsServer { get; private set; }
    public bool IsClientOnly => !IsServer;
    public ulong LocalPlayerId { get; private set; }
    public bool GameStarted => _gameStarted;
    public bool InRound => _inRound;
    public int RoundId => _roundId;
    public bool RosterReady { get; private set; }
    public MapGenerator Map { get; private set; }
    public IReadOnlyDictionary<ulong, TankController> Tanks => _tanks;
    public IReadOnlyDictionary<int, BulletController> Bullets => _bullets;
    public IReadOnlyList<PlayerData> Roster => _roster;

    public event Action RosterChanged;

    private Node2D _world;
    private Camera2D _camera;
    private PackedScene _tankScene;
    private PackedScene _bulletScene;
    private TopBarView _topBar;
    private LobbyView _lobby;
    private ScoreboardView _scoreboard;
    private RoomBeacon _beacon;

    private readonly List<PlayerData> _roster = new();
    private readonly Dictionary<ulong, TankController> _tanks = new();
    private readonly Dictionary<int, BulletController> _bullets = new();

    // peer（ENet 连接 id）与逻辑玩家 id（1 房主，2、3… 真人，高位 电脑）的映射。
    private readonly HashSet<long> _notReadyPeers = new();
    private readonly Dictionary<long, ulong> _peerToPlayerId = new();
    private readonly Dictionary<ulong, long> _playerIdToPeer = new();
    private ulong _nextPlayerId = 2;
    private int _nextBotIndex;
    private int _nextBulletNetId = 1;

    private int _roundId;
    private bool _gameStarted;
    private bool _inRound;
    private bool _lobbyOpen = true;
    private bool _leaving;
    private bool _subscribed;

    private bool _pendingHostStart;
    private float _hostStartDelay;

    private bool _endRoundScheduled;
    private double _endRoundAt;
    private float _bulletSnapshotTimer;

    public bool IsLocalPlayer(ulong playerId) => playerId != 0 && playerId == LocalPlayerId;

    public double NowSeconds() => Time.GetTicksMsec() / 1000.0;

    // ======================== 生命周期 ========================

    public override void _Ready()
    {
        Name = "HostGame";
        _world = GetNode<Node2D>("World");
        _camera = GetNode<Camera2D>("Camera2D");

        Map = new MapGenerator { Name = "MapGenerator" };
        _world.AddChild(Map);

        // 顶部栏、大厅、计分板是 HostGame.tscn 里直接实例化的原生 UI 场景（顺序即叠放顺序）。
        _topBar = GetNode<TopBarView>("UI/TopBar");
        _lobby = GetNode<LobbyView>("UI/Lobby");
        _scoreboard = GetNode<ScoreboardView>("UI/Scoreboard");
        _topBar.Init(this);
        _lobby.Init(this);
        _scoreboard.Init(this);

        SubscribeSession();
        GetViewport().SizeChanged += FitCamera;

        NetworkSession session = NetworkSession.Instance;
        if (session != null && session.IsClientOnly)
        {
            IsServer = false;
            LocalPlayerId = session.LocalPlayerId;
            RosterReady = false;
            _gameStarted = false;
            _inRound = false;
            _lobbyOpen = true;
            UpdateOverlayState();
            // 等场景完全进入树后告诉房主“我准备好了”，领取玩家列表和可能的战局快照。
            Callable.From(() =>
            {
                if (IsInstanceValid(this) && IsClientOnly)
                    RpcId(1, nameof(ClientReadyRpc));
            }).CallDeferred();
        }
        else
        {
            IsServer = true;
            LocalPlayerId = 1;
            InitializeHostLobby();
            // 延时 0.1 秒开房，确保场景里的对象都初始化完成（沿用原项目 HostController 的做法）。
            _pendingHostStart = true;
            _hostStartDelay = 0.1f;
            UpdateOverlayState();
        }
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= FitCamera;
        UnsubscribeSession();
        if (IsServer && NetworkSession.Instance != null && NetworkSession.Instance.IsHost)
            NetworkSession.Instance.Leave();
    }

    private void SubscribeSession()
    {
        NetworkSession session = NetworkSession.Instance;
        if (session == null || _subscribed) return;
        _subscribed = true;
        session.PeerConnectedNotify += OnPeerConnectedNotify;
        session.ClientJoinRequested += OnClientJoinRequested;
        session.PeerDisconnectedNotify += OnPeerDisconnectedNotify;
        session.ServerLeftNotify += OnServerLeftNotify;
    }

    private void UnsubscribeSession()
    {
        NetworkSession session = NetworkSession.Instance;
        if (session == null || !_subscribed) return;
        _subscribed = false;
        session.PeerConnectedNotify -= OnPeerConnectedNotify;
        session.ClientJoinRequested -= OnClientJoinRequested;
        session.PeerDisconnectedNotify -= OnPeerDisconnectedNotify;
        session.ServerLeftNotify -= OnServerLeftNotify;
    }

    private void InitializeHostLobby()
    {
        _roster.Clear();
        _tanks.Clear();
        _bullets.Clear();
        _peerToPlayerId.Clear();
        _playerIdToPeer.Clear();
        _notReadyPeers.Clear();
        _nextPlayerId = 2;
        _nextBotIndex = 0;
        _nextBulletNetId = 1;
        _roundId = 0;
        _gameStarted = false;
        _inRound = false;
        _lobbyOpen = true;
        _endRoundScheduled = false;
        RosterReady = true;

        _roster.Add(new PlayerData
        {
            ClientId = 1,
            Name = PlayerProfile.EffectiveName,
            IsBot = false,
        });
        RosterChanged?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_pendingHostStart)
        {
            _hostStartDelay -= (float)delta;
            if (_hostStartDelay <= 0f)
            {
                _pendingHostStart = false;
                StartHostNow();
            }
        }

        if (IsServer && _endRoundScheduled && NowSeconds() >= _endRoundAt)
        {
            _endRoundScheduled = false;
            AwardSurvivals();
            StartRound(clearScores: false);
        }
    }

    private void StartHostNow()
    {
        NetworkSession session = NetworkSession.Instance;
        if (session == null) return;

        Error error = session.StartHost(NetworkSession.DefaultPort);
        if (error != Error.Ok)
        {
            _lobby?.SetHintOverride(Localization.Format("lobby.hostFailed", NetworkSession.DefaultPort));
            return;
        }

        _beacon = new RoomBeacon
        {
            Name = "RoomBeacon",
            GamePort = NetworkSession.DefaultPort,
            PlayerCountProvider = () => _roster.Count,
            InGameProvider = () => _gameStarted,
        };
        AddChild(_beacon);
    }

    // ======================== 覆盖层（大厅 / 计分板 / 顶部栏） ========================

    private void UpdateOverlayState()
    {
        if (_lobby == null) return;
        _lobby.SetGameStarted(_gameStarted);
        _lobby.ShowLobby(_lobbyOpen, _gameStarted);
        RefreshTopBar();
    }

    private void RefreshTopBar()
    {
        if (_topBar != null) _topBar.Visible = !_lobbyOpen && !_scoreboard.IsOpen;
    }

    public void ShowLobby(bool show)
    {
        if (_scoreboard.IsOpen) ShowScoreboard(false);
        _lobbyOpen = show;
        _lobby.ShowLobby(show, _gameStarted);
        RefreshTopBar();
    }

    public void ShowScoreboard(bool show)
    {
        if (show)
        {
            _lobbyOpen = false;
            _lobby.ShowLobby(false, _gameStarted);
        }
        _scoreboard.ShowBoard(show);
        RefreshTopBar();
    }

    public override void _Input(InputEvent evt)
    {
        if (!(evt is InputEventKey keyEvent) || keyEvent.Echo) return;
        Key key = BindKey.StripModifiers(keyEvent.Keycode);

        if (key == Key.Escape)
        {
            // Esc 统一在这里处理，避免大厅和计分板抢按键：
            // 计分板开着先关计分板，否则切换大厅显示。
            if (keyEvent.Pressed)
            {
                if (_scoreboard.IsOpen) ShowScoreboard(false);
                else ShowLobby(!_lobbyOpen);
                GetViewport().SetInputAsHandled();
            }
        }
        else if (key == Key.Tab && !_lobbyOpen)
        {
            // Tab 按住显示计分板，抬起即关闭；大厅开着时不响应。
            ShowScoreboard(keyEvent.Pressed);
            GetViewport().SetInputAsHandled();
        }
    }

    private void FitCamera()
    {
        if (_camera == null || Map == null) return;
        Vector2 viewportSize = GetViewport().GetVisibleRect().Size;
        Map.FitCamera(_camera, viewportSize);
    }

    public void LeaveToMenu()
    {
        if (_leaving) return;
        _leaving = true;
        NetworkSession.Instance?.Leave();
        GetTree().ChangeSceneToFile("res://scenes/MainMenu.tscn");
    }

    private void OnServerLeftNotify()
    {
        if (IsServer || _leaving) return;
        _leaving = true;
        Callable.From(ReturnToMenuAfterDisconnect).CallDeferred();
    }

    private void ReturnToMenuAfterDisconnect()
    {
        if (!IsInstanceValid(this)) return;
        GD.Print("[Game] 房主已离开，返回主菜单");
        GetTree().ChangeSceneToFile("res://scenes/MainMenu.tscn");
    }

    // ======================== 玩家列表 ========================

    private void OnPeerConnectedNotify(long peerId)
    {
        if (!IsServer) return;
        _notReadyPeers.Add(peerId);
    }

    private void OnClientJoinRequested(long peerId, string requestedName)
    {
        if (!IsServer || _leaving) return;
        if (_peerToPlayerId.ContainsKey(peerId)) return;

        if (_roster.Count >= MaxParticipants)
        {
            GD.PushWarning($"[Game] 房间已满，拒绝连接 {peerId}");
            NetworkSession.Instance.Kick(peerId);
            return;
        }

        ulong playerId = _nextPlayerId++;
        string name = string.IsNullOrWhiteSpace(requestedName)
            ? Localization.Get("player.defaultHostName")
            : requestedName.Trim();
        name = TextUtil.ClampName(name);

        _peerToPlayerId[peerId] = playerId;
        _playerIdToPeer[playerId] = peerId;
        _roster.Add(new PlayerData { ClientId = playerId, Name = name, IsBot = false });
        BroadcastRoster();
        NetworkSession.Instance.SendEnterGame(peerId, playerId);
        GD.Print($"[Game] 允许玩家 {name} 加入（玩家 id {playerId}，连接 {peerId}）");
    }

    private void OnPeerDisconnectedNotify(long peerId)
    {
        if (!IsServer) return;
        _notReadyPeers.Remove(peerId);

        if (!_peerToPlayerId.TryGetValue(peerId, out ulong playerId)) return;
        _peerToPlayerId.Remove(peerId);
        _playerIdToPeer.Remove(playerId);

        // 断线既不记死亡，也不记最终存活；移除坦克不触发“只剩 1 辆”的自动重开。
        bool rosterChanged = RemoveRosterEntry(playerId);
        if (_tanks.ContainsKey(playerId)) RemoveTankAndNotify(playerId, playEffect: false);
        if (rosterChanged) BroadcastRoster();
        GD.Print($"[Game] 玩家 {playerId} 断线，已移出房间");
    }

    private bool RemoveRosterEntry(ulong clientId)
    {
        for (int i = _roster.Count - 1; i >= 0; i--)
        {
            if (_roster[i].ClientId == clientId)
            {
                _roster.RemoveAt(i);
                return true;
            }
        }
        return false;
    }

    private void BroadcastRoster()
    {
        RosterReady = true;
        RosterChanged?.Invoke();
        if (!IsServer) return;
        SendToReady(nameof(RosterRpc), GamePayloadCodec.EncodeRoster(_roster));
    }

    /// <summary>给指定玩家累加战绩。只能由服务器调用；返回是否真的发生了变化。</summary>
    private bool ChangeStats(ulong clientId, int kills, int deaths, int survivals)
    {
        if (!IsServer) return false;
        for (int i = 0; i < _roster.Count; i++)
        {
            if (_roster[i].ClientId != clientId) continue;
            PlayerData data = _roster[i];
            data.Kills += kills;
            data.Deaths += deaths;
            data.Survivals += survivals;
            return true;
        }
        return false;
    }

    private bool ClearScoresLocal()
    {
        bool changed = false;
        foreach (PlayerData data in _roster)
        {
            if (data.Kills == 0 && data.Deaths == 0 && data.Survivals == 0) continue;
            data.Kills = 0;
            data.Deaths = 0;
            data.Survivals = 0;
            changed = true;
        }
        return changed;
    }

    public void AddBot()
    {
        if (!IsServer || _gameStarted || _roster.Count >= MaxParticipants) return;

        string name = TextUtil.ClampName(Localization.Format("bot.name", _nextBotIndex + 1));
        ulong botId = (1UL << 63) + (ulong)_nextBotIndex;
        _nextBotIndex++;
        _roster.Add(new PlayerData { ClientId = botId, Name = name, IsBot = true });
        BroadcastRoster();
    }

    public void KickPlayer(ulong clientId)
    {
        if (!IsServer || clientId == LocalPlayerId) return;

        PlayerData data = null;
        foreach (PlayerData entry in _roster)
        {
            if (entry.ClientId != clientId) continue;
            data = entry;
            break;
        }
        if (data == null) return;

        if (data.IsBot)
        {
            if (_tanks.ContainsKey(clientId)) RemoveTankAndNotify(clientId, playEffect: false);
            RemoveRosterEntry(clientId);
            BroadcastRoster();
            return;
        }

        if (_playerIdToPeer.TryGetValue(clientId, out long peerId))
            NetworkSession.Instance.Kick(peerId);
    }

    public void RequestStartGame()
    {
        if (!IsServer) return;
        if (_roster.Count < 2) return;
        StartRound(clearScores: true);
    }

    // ======================== 开局与结算 ========================

    private void StartRound(bool clearScores)
    {
        if (!IsServer) return;
        _endRoundScheduled = false;

        if (clearScores && ClearScoresLocal()) BroadcastRoster();

        _roundId++;
        var participants = new List<PlayerData>(_roster.Count);
        foreach (PlayerData data in _roster) participants.Add(data.Clone());

        MapDataContainer map = Map.GenerateMap(participants.Count, out List<Vector2I> cells);
        var spawns = new List<TankSpawnInfo>(participants.Count);
        for (int i = 0; i < participants.Count; i++)
        {
            spawns.Add(new TankSpawnInfo
            {
                PlayerId = participants[i].ClientId,
                Name = participants[i].Name,
                IsBot = participants[i].IsBot,
                Cell = cells[i],
            });
        }

        byte[] payload = GamePayloadCodec.EncodeRoundStart(_roundId, map, spawns);
        ApplyRoundPayload(payload, serverSide: true);
        SendToReady(nameof(RoundStartRpc), payload);
        StartBotBrains();
    }

    private void ApplyRoundPayload(byte[] payload, bool serverSide)
    {
        GamePayloadCodec.DecodeRoundStart(payload, out int roundId, out MapDataContainer map, out List<TankSpawnInfo> spawns);

        ClearRoundWorld();
        _roundId = roundId;
        _inRound = true;
        Map.BuildWallsFromMap(map);

        foreach (TankSpawnInfo spawn in spawns)
        {
            Vector2 position = Map.CellCenter(spawn.Cell);
            CreateTankLocal(roundId, spawn.PlayerId, spawn.Name, spawn.IsBot, position, 0f, 0f, TankController.InitialAmmo);
        }

        _gameStarted = true;
        _lobbyOpen = false;
        UpdateOverlayState();
        FitCamera();
        GD.Print($"[Game] 第 {roundId} 局开始：地图 {map.XCount}×{map.YCount}，坦克 {spawns.Count} 辆（{(serverSide ? "服务器" : "客户端")}）");
    }

    private void StartBotBrains()
    {
        if (!IsServer) return;
        foreach (TankController tank in _tanks.Values)
        {
            if (!tank.IsBot || !tank.IsAlive) continue;
            var brain = new AiTankController { Name = "AiBrain" };
            tank.AddChild(brain);
            brain.Initialize(Map, tank);
            GD.Print($"[AI] 电脑玩家 {tank.PlayerId} 已开始行动");
        }
    }

    private void ScheduleEndRound(float delay)
    {
        _endRoundAt = NowSeconds() + delay;
        _endRoundScheduled = true;
    }

    /// <summary>一局结束：先结算最终存活，再切换地图。只有活到切图前一刻的坦克才算存活。</summary>
    private void AwardSurvivals()
    {
        if (!IsServer) return;
        bool changed = false;
        foreach (TankController tank in _tanks.Values)
        {
            if (tank == null || !tank.IsAlive || tank.RoundId != _roundId) continue;
            changed |= ChangeStats(tank.PlayerId, 0, 0, 1);
        }
        if (changed) BroadcastRoster();
    }

    private int CountAliveTanks()
    {
        int count = 0;
        foreach (TankController tank in _tanks.Values)
        {
            if (tank.IsAlive && tank.RoundId == _roundId) count++;
        }
        return count;
    }

    private void ClearRoundWorld()
    {
        foreach (TankController tank in _tanks.Values)
        {
            tank.MarkDestroyed();
            DetachAndFree(tank);
        }
        _tanks.Clear();

        foreach (BulletController bullet in _bullets.Values)
        {
            bullet.MarkRemoved();
            DetachAndFree(bullet);
        }
        _bullets.Clear();

        // 清理可能刚被命中、已移出字典但还挂在场景里的节点。
        if (_world != null)
        {
            foreach (Node child in _world.GetChildren())
            {
                if (child is TankController || child is BulletController)
                {
                    child.QueueFree();
                    _world.RemoveChild(child);
                }
            }
        }

        Map?.ClearWalls();
    }

    private void DetachAndFree(Node node)
    {
        if (node == null || !IsInstanceValid(node)) return;
        node.QueueFree();
        if (node.IsInsideTree()) node.GetParent()?.RemoveChild(node);
    }

    // ======================== 坦克与子弹的本地创建 ========================

    private TankController CreateTankLocal(int roundId, ulong playerId, string name, bool isBot, Vector2 position, float rotation, float turretAngle, int ammo)
    {
        _tankScene ??= GD.Load<PackedScene>(TankScenePath);
        TankController tank = _tankScene.Instantiate<TankController>();
        tank.Name = $"Tank_{playerId}";
        tank.Configure(this, roundId, playerId, name, isBot, position, rotation, turretAngle, ammo);
        _world.AddChild(tank);
        _tanks[playerId] = tank;
        return tank;
    }

    private BulletController CreateBulletLocal(int roundId, int netId, ulong shooterId, Vector2 position, Vector2 velocity)
    {
        _bulletScene ??= GD.Load<PackedScene>(BulletScenePath);
        BulletController bullet = _bulletScene.Instantiate<CommonBulletController>();
        bullet.Name = $"Bullet_{netId}";
        bullet.Configure(this, roundId, netId, shooterId, position, velocity);
        _world.AddChild(bullet);
        _bullets[netId] = bullet;
        return bullet;
    }

    /// <summary>服务器生成一颗子弹并广播给所有就绪客户端。</summary>
    public bool SpawnBullet(TankController shooter, Vector2 position, Vector2 velocity)
    {
        if (!IsServer || !_inRound || shooter == null || shooter.RoundId != _roundId) return false;

        int netId = _nextBulletNetId++;
        CreateBulletLocal(_roundId, netId, shooter.PlayerId, position, velocity);
        SendToReady(nameof(BulletSpawnRpc), _roundId, netId, unchecked((long)shooter.PlayerId), position, velocity);
        return true;
    }

    /// <summary>服务器移除子弹（命中或到寿命）并通知客户端。</summary>
    public void DespawnBullet(BulletController bullet)
    {
        if (!IsServer || bullet == null) return;
        if (!_bullets.Remove(bullet.NetId)) return;

        int roundId = bullet.RoundId;
        int netId = bullet.NetId;
        bullet.MarkRemoved();
        bullet.Hide();
        bullet.QueueFree();
        SendToReady(nameof(BulletRemoveRpc), roundId, netId);
    }

    private void RemoveBulletLocal(int netId, bool immediate)
    {
        if (!_bullets.TryGetValue(netId, out BulletController bullet)) return;
        _bullets.Remove(netId);
        bullet.MarkRemoved();
        if (immediate) DetachAndFree(bullet);
        else bullet.QueueFree();
    }

    private void RemoveTankAndNotify(ulong playerId, bool playEffect)
    {
        if (!_tanks.TryGetValue(playerId, out TankController tank)) return;
        _tanks.Remove(playerId);

        int roundId = tank.RoundId;
        Vector2 position = tank.GlobalPosition;
        tank.MarkDestroyed();
        DetachAndFree(tank);

        if (!IsServer) return;
        if (playEffect)
        {
            ExplosionEffect.Spawn(_world, position);
            SendToReady(nameof(TankDestroyedRpc), roundId, unchecked((long)playerId), position);
        }
        else
        {
            SendToReady(nameof(TankRemovedRpc), roundId, unchecked((long)playerId));
        }
    }

    // ======================== 服务器权威：命中判定 ========================

    /// <summary>子弹命中坦克：记击杀 / 死亡、播放爆炸、移除坦克和子弹，必要时预约 2 秒后重开。</summary>
    public void OnBulletHitTank(BulletController bullet, TankController tank)
    {
        if (!IsServer || !_inRound || bullet == null || tank == null) return;
        if (bullet.RoundId != _roundId || tank.RoundId != _roundId) return;
        if (!bullet.IsAlive || !tank.IsAlive) return;
        if (!_bullets.ContainsKey(bullet.NetId) || !_tanks.ContainsKey(tank.PlayerId)) return;

        GD.Print($"[Game] 子弹 {bullet.NetId}（射手 {bullet.ShooterId}）命中坦克 {tank.PlayerId}（位置 {bullet.GlobalPosition.Snapped(new Vector2(0.01f, 0.01f))}，坦克朝向 {tank.Rotation:F2}，炮塔 {tank.TurretAngle:F2}）");
        // 击杀记给射手；自己打中自己不算击杀。不管是死在谁手里，被击中的坦克都记一次死亡。
        bool changed = false;
        if (bullet.ShooterId != ulong.MaxValue && bullet.ShooterId != tank.PlayerId)
            changed |= ChangeStats(bullet.ShooterId, 1, 0, 0);
        changed |= ChangeStats(tank.PlayerId, 0, 1, 0);
        if (changed) BroadcastRoster();

        bool shouldSchedule = CountAliveTanks() <= 2;

        int roundId = _roundId;
        int bulletNetId = bullet.NetId;
        ulong victimId = tank.PlayerId;
        Vector2 position = tank.GlobalPosition;

        // 移除子弹。OnBulletHitTank 在子弹的 _PhysicsProcess 里调用，这里只标记 + QueueFree，不立刻改动物理空间。
        _bullets.Remove(bulletNetId);
        bullet.MarkRemoved();
        bullet.Hide();
        bullet.QueueFree();
        SendToReady(nameof(BulletRemoveRpc), roundId, bulletNetId);

        // 移除坦克并在所有端播放爆炸特效。
        _tanks.Remove(victimId);
        tank.MarkDestroyed();
        tank.Hide();
        tank.QueueFree();
        ExplosionEffect.Spawn(_world, position);
        SendToReady(nameof(TankDestroyedRpc), roundId, unchecked((long)victimId), position);

        if (shouldSchedule) ScheduleEndRound(EndRoundDelay);
    }

    // ======================== 服务器：广播状态 ========================

    public void BroadcastTankSnapshot(TankController tank)
    {
        if (!IsServer || !_inRound || tank == null || tank.RoundId != _roundId) return;
        SendToReady(nameof(TankSnapshotRpc), tank.RoundId, unchecked((long)tank.PlayerId),
            tank.GlobalPosition, tank.Rotation, unchecked((long)tank.AuthoritativeTick));
    }

    public void BroadcastTurretAngle(TankController tank)
    {
        if (!IsServer || !_inRound || tank == null || tank.RoundId != _roundId) return;
        SendToReady(nameof(TurretAngleRpc), tank.RoundId, unchecked((long)tank.PlayerId), tank.TurretAngle);
    }

    public void BroadcastAmmo(TankController tank)
    {
        if (!IsServer || tank == null || tank.RoundId != _roundId) return;
        SendToReady(nameof(AmmoRpc), tank.RoundId, unchecked((long)tank.PlayerId), tank.Ammo);
    }

    private void SendBulletSnapshots()
    {
        if (!IsServer || !_inRound) return;

        var snapshots = new List<GamePayloadCodec.BulletSnapshot>(_bullets.Count);
        foreach (BulletController bullet in _bullets.Values)
        {
            if (!bullet.IsAlive || bullet.RoundId != _roundId) continue;
            snapshots.Add(new GamePayloadCodec.BulletSnapshot
            {
                NetId = bullet.NetId,
                Position = bullet.GlobalPosition,
                Velocity = bullet.Velocity,
            });
        }
        if (snapshots.Count == 0) return;

        byte[] payload = GamePayloadCodec.EncodeBulletSnapshots(snapshots);
        SendToReady(nameof(BulletSnapshotsRpc), _roundId, payload);
    }

    private void SendToReady(string method, params Variant[] args)
    {
        if (!IsServer) return;
        foreach (long peer in Multiplayer.GetPeers())
        {
            if (_notReadyPeers.Contains(peer)) continue;
            RpcId(peer, method, args);
        }
    }

    // ======================== 客户端请求（发往服务器） ========================

    public void RequestFire()
    {
        if (IsServer) return;
        RpcId(1, nameof(RequestFireRpc));
    }

    public void RequestMoveIncrement(ulong tick, Vector2 worldDelta, float rotDelta)
    {
        if (IsServer) return;
        RpcId(1, nameof(RequestMoveRpc), unchecked((long)tick), worldDelta, rotDelta);
    }

    public void RequestTurret(float direction)
    {
        if (IsServer) return;
        RpcId(1, nameof(RequestTurretRpc), direction);
    }

    private bool TryResolveSenderTank(out TankController tank)
    {
        tank = null;
        long sender = Multiplayer.GetRemoteSenderId();
        if (_notReadyPeers.Contains(sender)) return false;
        if (!_peerToPlayerId.TryGetValue(sender, out ulong playerId)) return false;
        if (!_tanks.TryGetValue(playerId, out tank)) return false;
        return tank.IsAlive && !tank.IsBot && tank.RoundId == _roundId;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ClientReadyRpc()
    {
        if (!IsServer) return;
        long peerId = Multiplayer.GetRemoteSenderId();
        if (!_peerToPlayerId.ContainsKey(peerId)) return;

        _notReadyPeers.Remove(peerId);
        byte[] payload = BuildFullStatePayload();
        RpcId(peerId, nameof(FullStateRpc), payload);
        GD.Print($"[Game] 客户端 {peerId} 已就绪，发送完整状态（开局={_gameStarted}，局号={_roundId}）");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestFireRpc()
    {
        if (!IsServer) return;
        if (!TryResolveSenderTank(out TankController tank)) return;
        tank.TryFire();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestMoveRpc(long tickRaw, Vector2 worldDelta, float rotDelta)
    {
        if (!IsServer) return;
        if (!TryResolveSenderTank(out TankController tank)) return;
        tank.ServerReceiveIncrement(unchecked((ulong)tickRaw), worldDelta, rotDelta);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestTurretRpc(float direction)
    {
        if (!IsServer) return;
        if (!TryResolveSenderTank(out TankController tank)) return;
        float dt = 1f / Mathf.Max(1, Engine.PhysicsTicksPerSecond);
        tank.ServerApplyTurretDirection(direction, dt);
    }

    // ======================== 服务器 → 客户端 RPC ========================

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RosterRpc(byte[] payload)
    {
        if (IsServer) return;
        _roster.Clear();
        _roster.AddRange(GamePayloadCodec.DecodeRoster(payload));
        RosterReady = true;
        RosterChanged?.Invoke();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RoundStartRpc(byte[] payload)
    {
        if (IsServer) return;
        ApplyRoundPayload(payload, serverSide: false);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void FullStateRpc(byte[] payload)
    {
        if (IsServer) return;
        ApplyFullState(payload);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void TankRemovedRpc(int roundId, long playerIdRaw)
    {
        if (IsServer || !_inRound || roundId != _roundId) return;
        ulong playerId = unchecked((ulong)playerIdRaw);
        if (!_tanks.TryGetValue(playerId, out TankController tank)) return;
        _tanks.Remove(playerId);
        tank.MarkDestroyed();
        DetachAndFree(tank);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void TankDestroyedRpc(int roundId, long playerIdRaw, Vector2 position)
    {
        if (IsServer || !_inRound || roundId != _roundId) return;
        ulong playerId = unchecked((ulong)playerIdRaw);
        if (_tanks.TryGetValue(playerId, out TankController tank))
        {
            _tanks.Remove(playerId);
            tank.MarkDestroyed();
            DetachAndFree(tank);
        }
        ExplosionEffect.Spawn(_world, position);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BulletSpawnRpc(int roundId, int netId, long shooterIdRaw, Vector2 position, Vector2 velocity)
    {
        if (IsServer || !_inRound || roundId != _roundId) return;
        if (_bullets.ContainsKey(netId)) return;
        CreateBulletLocal(roundId, netId, unchecked((ulong)shooterIdRaw), position, velocity);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BulletRemoveRpc(int roundId, int netId)
    {
        if (IsServer) return;
        RemoveBulletLocal(netId, immediate: true);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void TankSnapshotRpc(int roundId, long playerIdRaw, Vector2 position, float rotation, long tickRaw)
    {
        if (IsServer || !_inRound || roundId != _roundId) return;
        ulong playerId = unchecked((ulong)playerIdRaw);
        if (!_tanks.TryGetValue(playerId, out TankController tank) || !tank.IsAlive) return;
        tank.ApplyTankSnapshot(position, rotation, unchecked((ulong)tickRaw));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void BulletSnapshotsRpc(int roundId, byte[] payload)
    {
        if (IsServer || !_inRound || roundId != _roundId) return;
        foreach (GamePayloadCodec.BulletSnapshot snapshot in GamePayloadCodec.DecodeBulletSnapshots(payload))
        {
            if (_bullets.TryGetValue(snapshot.NetId, out BulletController bullet) && bullet.IsAlive)
                bullet.ApplyServerSnapshot(snapshot.Position, snapshot.Velocity);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void TurretAngleRpc(int roundId, long playerIdRaw, float angle)
    {
        if (IsServer || !_inRound || roundId != _roundId) return;
        ulong playerId = unchecked((ulong)playerIdRaw);
        if (_tanks.TryGetValue(playerId, out TankController tank))
            tank.ApplyTurretAngleFromServer(angle);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void AmmoRpc(int roundId, long playerIdRaw, int ammo)
    {
        if (IsServer || !_inRound || roundId != _roundId) return;
        ulong playerId = unchecked((ulong)playerIdRaw);
        if (_tanks.TryGetValue(playerId, out TankController tank))
            tank.SetAmmoFromServer(ammo);
    }

    // ======================== 中途加入：完整状态快照 ========================

    private byte[] BuildFullStatePayload()
    {
        var state = new FullStateInfo
        {
            RosterPayload = GamePayloadCodec.EncodeRoster(_roster),
            GameStarted = _gameStarted,
            RoundId = _roundId,
            InRound = _inRound && _gameStarted,
        };

        if (state.InRound)
        {
            state.MapPayload = MapCodec.Encode(Map.CurrentMap);

            var tanks = new List<TankStateInfo>();
            foreach (TankController tank in _tanks.Values)
            {
                if (!tank.IsAlive || tank.RoundId != _roundId) continue;
                tanks.Add(new TankStateInfo
                {
                    PlayerId = tank.PlayerId,
                    Name = tank.PlayerName,
                    IsBot = tank.IsBot,
                    Position = tank.GlobalPosition,
                    Rotation = tank.Rotation,
                    TurretAngle = tank.TurretAngle,
                    Ammo = tank.Ammo,
                });
            }
            state.Tanks = tanks.ToArray();

            var bullets = new List<BulletStateInfo>();
            foreach (BulletController bullet in _bullets.Values)
            {
                if (!bullet.IsAlive || bullet.RoundId != _roundId) continue;
                bullets.Add(new BulletStateInfo
                {
                    NetId = bullet.NetId,
                    ShooterId = bullet.ShooterId,
                    Position = bullet.GlobalPosition,
                    Velocity = bullet.Velocity,
                });
            }
            state.Bullets = bullets.ToArray();
        }

        return GamePayloadCodec.EncodeFullState(state);
    }

    private void ApplyFullState(byte[] payload)
    {
        FullStateInfo state = GamePayloadCodec.DecodeFullState(payload);

        ClearRoundWorld();
        _roster.Clear();
        _roster.AddRange(GamePayloadCodec.DecodeRoster(state.RosterPayload));
        RosterReady = true;
        _gameStarted = state.GameStarted;
        _inRound = state.InRound && state.GameStarted;
        _roundId = state.RoundId;
        _endRoundScheduled = false;

        if (_inRound)
        {
            MapDataContainer map = MapCodec.Decode(state.MapPayload);
            Map.BuildWallsFromMap(map);
            foreach (TankStateInfo tank in state.Tanks)
            {
                CreateTankLocal(_roundId, tank.PlayerId, tank.Name, tank.IsBot, tank.Position, tank.Rotation, tank.TurretAngle, tank.Ammo);
            }
            foreach (BulletStateInfo bullet in state.Bullets)
            {
                CreateBulletLocal(_roundId, bullet.NetId, bullet.ShooterId, bullet.Position, bullet.Velocity);
            }
            _lobbyOpen = false;
            FitCamera();
        }
        else
        {
            _lobbyOpen = true;
        }

        RosterChanged?.Invoke();
        UpdateOverlayState();
        GD.Print($"[Game] 收到完整状态：玩家 {_roster.Count} 名，开局={_gameStarted}，局号={_roundId}，坦克 {_tanks.Count} 辆，子弹 {_bullets.Count} 颗");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsServer || !_inRound) return;
        _bulletSnapshotTimer += (float)delta;
        if (_bulletSnapshotTimer < BulletSnapshotInterval) return;
        _bulletSnapshotTimer = 0f;
        SendBulletSnapshots();
    }
}
