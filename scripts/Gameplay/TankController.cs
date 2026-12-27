using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 坦克：车身驾驶、炮塔旋转、开火请求、命中淘汰与网络同步。
/// 车身移动沿用原项目“客户端本地立即响应 + 服务器 20Hz 快照校准”的 FixedNetworkTransform 思路，
/// 在 Godot 里改用 CharacterBody2D 的碰撞移动实现，增量数据通过 GameController 的 RPC 路由。
/// </summary>
public partial class TankController : CharacterBody2D
{
    public const int InitialAmmo = 5;
    public const float MoveSpeed = 5f;
    public const float TurnSpeedDegPerSec = 180f;
    public const float BulletSpeedValue = 6f;
    public const float BulletLifeTimeValue = 30f;
    public const float BulletSpawnOffset = 1.2f;
    public const float SnapshotInterval = 0.05f;
    public const float TurretFallbackInterval = 0.25f;
    public const float NameTagOffsetY = 1.05f;

    public const float BodyWidth = 1.3f;
    public const float BodyLength = 1.5f;

    private static readonly Vector2 BodyHalfExtents = new(BodyWidth * 0.5f, BodyLength * 0.5f);
    private static readonly Color LocalPlayerTint = new(0.9f, 0.9f, 1f);
    private static readonly Color NameTagColor = new(0.07f, 0.1f, 0.17f);
    private const float NameTagScale = 0.01f;
    private const float NameTagMaxWorldWidth = 2.6f;

    private static Texture2D _hullTexture;
    private static Texture2D _turretTexture;
    private static Font _nameFont;

    public GameController Game { get; private set; }
    public ulong PlayerId { get; private set; }
    public string PlayerName { get; private set; } = string.Empty;
    public bool IsBot { get; private set; }
    public int RoundId { get; private set; }
    public int Ammo { get; private set; } = InitialAmmo;
    public bool IsAlive { get; private set; }
    public float BulletSpeed => BulletSpeedValue;
    public ulong AuthoritativeTick => _authoritativeTick;

    /// <summary>本机真人玩家操控的坦克（不是电脑，也不是其他玩家）。</summary>
    public bool IsLocalHuman => !IsBot && Game != null && Game.IsLocalPlayer(PlayerId);

    private Sprite2D _hull;
    private Sprite2D _turretSprite;
    private Node2D _turretPivot;
    private Label _nameTag;
    private CollisionShape2D _collision;
    private bool _ready;

    private float _initialTurretAngle;
    private float _initialRotation;
    private int _initialAmmo = InitialAmmo;

    // ---- FixedNetworkTransform 状态 ----
    private struct MoveIncrement
    {
        public ulong Tick;
        public Vector2 Move;
        public float Rotate;
    }

    private ulong _localTick;
    private ulong _authoritativeTick;
    private bool _shouldUpdate;
    private float _snapshotTimer;
    private readonly LinkedList<MoveIncrement> _pending = new();

    // ---- 开火 / 炮塔同步状态 ----
    private bool _fireHeldLast;
    private bool _turretDirty;
    private float _turretFallbackTimer;
    private float _turretSendTimer;
    private readonly Queue<double> _ammoRefundTimes = new();

    /// <summary>由 GameController 在 AddChild 之前调用，写入身份、出生位置和初始状态。</summary>
    public void Configure(
        GameController game,
        int roundId,
        ulong playerId,
        string playerName,
        bool isBot,
        Vector2 position,
        float rotation,
        float turretAngle,
        int ammo)
    {
        Game = game;
        RoundId = roundId;
        PlayerId = playerId;
        PlayerName = TextUtil.ClampName(playerName ?? string.Empty);
        IsBot = isBot;
        Position = position;
        Rotation = rotation;
        _initialRotation = rotation;
        _initialTurretAngle = turretAngle;
        _initialAmmo = ammo;
        Ammo = ammo;
        IsAlive = true;
    }

    public override void _Ready()
    {
        CollisionLayer = 2;
        CollisionMask = 3; // 墙(1) + 坦克(2)
        MotionMode = MotionModeEnum.Floating;
        SafeMargin = 0.02f;

        var shape = new RectangleShape2D { Size = new Vector2(BodyWidth, BodyLength) };
        _collision = new CollisionShape2D { Name = "Body", Shape = shape };
        AddChild(_collision);

        LoadSharedResources();
        if (_hullTexture != null)
        {
            // 机身贴图车头朝下，旋转 180° 后车头朝坦克的本地正前方（Godot 的 -Y）。
            _hull = new Sprite2D
            {
                Name = "Hull",
                Texture = _hullTexture,
                Scale = new Vector2(0.002f, 0.002f),
                Rotation = Mathf.Pi,
            };
            AddChild(_hull);
        }

        _turretPivot = new Node2D
        {
            Name = "TurretPivot",
            Position = Vector2.Zero,
            Rotation = _initialTurretAngle,
        };
        AddChild(_turretPivot);

        if (_turretTexture != null)
        {
            // 炮塔图炮管朝左，旋转 +90° 后炮管朝本地正前方；缩放 (0.0025, 0.002) 对应原项目 (0.25, 0.2)。
            _turretSprite = new Sprite2D
            {
                Name = "TurretVisual",
                Texture = _turretTexture,
                Scale = new Vector2(0.0025f, 0.002f),
                Rotation = Mathf.Pi / 2f,
            };
            _turretPivot.AddChild(_turretSprite);
        }

        _nameTag = new Label
        {
            Name = "NameTag",
            TopLevel = true,
            ZIndex = 100,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Text = PlayerName,
        };
        ApplyNameTagStyle(PlayerName);
        AddChild(_nameTag);
        _nameTag.TopLevel = true;

        if (IsLocalHuman)
        {
            Color tint = LocalPlayerTint;
            if (_hull != null) _hull.Modulate = tint;
            if (_turretSprite != null) _turretSprite.Modulate = tint;
        }

        _ready = true;
        UpdateNameTagTransform();
    }

    private static void LoadSharedResources()
    {
        if (_hullTexture == null && ResourceLoader.Exists("res://assets/art/tank_hull.png"))
            _hullTexture = GD.Load<Texture2D>("res://assets/art/tank_hull.png");
        if (_turretTexture == null && ResourceLoader.Exists("res://assets/art/tank_turret.png"))
            _turretTexture = GD.Load<Texture2D>("res://assets/art/tank_turret.png");
        if (_nameFont == null && ResourceLoader.Exists("res://assets/fonts/STKAITI.ttf"))
            _nameFont = GD.Load<Font>("res://assets/fonts/STKAITI.ttf");
    }

    private void ApplyNameTagStyle(string text)
    {
        // 对应原项目 TMP 的自动字号 3..6 与加粗（FaceDilate）：名字越长字号越小，保持在坦克下方 2.6 单位内。
        int length = Mathf.Max(1, text.Length);
        float worldFontSize = Mathf.Clamp(NameTagMaxWorldWidth / length, 0.30f, 0.72f);
        int pixelSize = Mathf.Max(1, Mathf.RoundToInt(worldFontSize / NameTagScale));

        _nameTag.LabelSettings = new LabelSettings
        {
            Font = _nameFont,
            FontSize = pixelSize,
            FontColor = NameTagColor,
            OutlineSize = 2,
            OutlineColor = NameTagColor,
        };
        _nameTag.Scale = new Vector2(NameTagScale, NameTagScale);
    }

    /// <summary>名字标签始终水平放在坦克正下方，不随车身旋转。</summary>
    public static Vector2 ComputeNameTagPosition(Vector2 tankPosition, float offsetY = NameTagOffsetY)
    {
        return tankPosition + new Vector2(0f, offsetY);
    }

    private void UpdateNameTagTransform()
    {
        if (_nameTag == null) return;
        Vector2 min = _nameTag.GetMinimumSize();
        _nameTag.Size = new Vector2(Mathf.Max(min.X, 1f), Mathf.Max(min.Y, 1f));
        _nameTag.Rotation = 0f;
        Vector2 worldSize = _nameTag.Size * NameTagScale;
        _nameTag.GlobalPosition = GlobalPosition + new Vector2(-worldSize.X * 0.5f, NameTagOffsetY);
    }

    /// <summary>炮塔当前的世界前向（炮管方向）。</summary>
    public Vector2 TurretForward
    {
        get
        {
            if (_turretPivot == null) return Vector2.Up;
            return (-_turretPivot.GlobalTransform.Y).Normalized();
        }
    }

    public Vector2 TurretWorldPosition => _turretPivot != null ? _turretPivot.GlobalPosition : GlobalPosition;

    public float TurretAngle => _turretPivot != null ? _turretPivot.Rotation : _initialTurretAngle;

    /// <summary>服务器生成坦克的炮口位置：从炮塔中心沿炮管方向前进，最多 1.2 单位，遇到墙或其他坦克提前停下。</summary>
    public Vector2 GetMuzzleSpawnPosition()
    {
        Vector2 dir = TurretForward;
        Vector2 origin = TurretWorldPosition;
        var exclude = new Godot.Collections.Array<Rid> { GetRid() };
        PhysicsRayQueryParameters2D query = PhysicsRayQueryParameters2D.Create(
            origin, origin + dir * BulletSpawnOffset, CollisionMask, exclude);
        Godot.Collections.Dictionary hit = GetWorld2D().DirectSpaceState.IntersectRay(query);
        float distance = BulletSpawnOffset;
        if (hit.Count > 0 && hit.TryGetValue("position", out Variant posValue))
        {
            Vector2 hitPos = posValue.AsVector2();
            distance = Mathf.Min(origin.DistanceTo(hitPos), BulletSpawnOffset);
        }
        return origin + dir * distance;
    }

    // ======================== 输入与驾驶 ========================

    public override void _Process(double delta)
    {
        if (!_ready) return;
        UpdateNameTagTransform();
        if (!IsAlive || !IsLocalHuman) return;

        bool fireHeld = InputBindings.IsHeld(GameAction.Fire);
        if (fireHeld && !_fireHeldLast)
        {
            if (Ammo > 0)
            {
                if (Game.IsServer) TryFire();
                else Game.RequestFire();
            }
        }
        _fireHeldLast = fireHeld;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_ready || !IsAlive) return;
        float dt = (float)delta;

        if (Game.IsServer)
        {
            ProcessAmmoRefunds();
            UpdateServerNetwork(dt);
        }

        if (!IsLocalHuman) return;

        float throttle = 0f;
        if (InputBindings.IsHeld(GameAction.Forward)) throttle += 1f;
        else if (InputBindings.IsHeld(GameAction.Backward)) throttle -= 1f;

        float steer = 0f;
        if (InputBindings.IsHeld(GameAction.TurnLeft)) steer += 1f;
        else if (InputBindings.IsHeld(GameAction.TurnRight)) steer -= 1f;

        if (throttle != 0f || steer != 0f) ApplyDrive(throttle, steer);

        if (InputBindings.IsHeld(GameAction.TurretLeft))
        {
            ApplyTurret(1f, dt);
            if (!Game.IsServer) Game.RequestTurret(1f);
        }
        else if (InputBindings.IsHeld(GameAction.TurretRight))
        {
            ApplyTurret(-1f, dt);
            if (!Game.IsServer) Game.RequestTurret(-1f);
        }
    }

    private void ProcessAmmoRefunds()
    {
        double now = Game.NowSeconds();
        while (_ammoRefundTimes.Count > 0 && _ammoRefundTimes.Peek() <= now)
        {
            _ammoRefundTimes.Dequeue();
            Ammo += 1;
            Game.BroadcastAmmo(this);
        }
    }

    /// <summary>
    /// 本地/服务器通用的驾驶接口。throttle 为前后，steer 为左右，范围 -1..1。
    /// </summary>
    public void ApplyDrive(float throttle, float steer)
    {
        if (!IsAlive) return;
        float dt = (float)GetPhysicsProcessDeltaTime();
        if (dt <= 0f) dt = 1f / 60f;

        if (throttle != 0f)
        {
            // 原项目用 localToWorld * Translate(up * ...)，等价于沿车身正前方移动。
            Vector2 forward = (-GlobalTransform.Y).Normalized();
            AddIncrement(forward * (throttle * MoveSpeed * dt), 0f);
        }
        if (steer != 0f)
        {
            // Unity 的 +Z 旋转在 y 轴向上的画面里是逆时针；Godot y 轴向下，逆时针是负角度。
            AddIncrement(Vector2.Zero, -steer * Mathf.DegToRad(TurnSpeedDegPerSec * dt));
        }
    }

    /// <summary>按 180°/秒把炮塔转向一个世界方向，电脑玩家用它做精确瞄准。</summary>
    public void AimTurretTowards(Vector2 worldDirection)
    {
        if (!IsAlive || _turretPivot == null) return;
        if (worldDirection.LengthSquared() < 0.0001f) return;

        float dt = (float)GetPhysicsProcessDeltaTime();
        if (dt <= 0f) dt = 1f / 60f;

        Vector2 forward = TurretForward;
        // Godot 的 SignedAngleTo 正方向就是增加 Rotation 的方向（画面顺时针），与旋转约定一致。
        float delta = MathUtil.SignedAngle(forward, worldDirection.Normalized());
        float maxStep = Mathf.DegToRad(TurnSpeedDegPerSec * dt);
        float step = Mathf.Clamp(delta, -maxStep, maxStep);
        if (Mathf.Abs(step) < 0.0001f) return;

        _turretPivot.Rotation += step;
        if (Game.IsServer) _turretDirty = true;
    }

    /// <summary>本地/服务器通用的炮塔转向：steer 为 +1 左转、-1 右转。</summary>
    public void ApplyTurret(float steer, float dt = -1f)
    {
        if (!IsAlive || _turretPivot == null || steer == 0f) return;
        if (dt <= 0f)
        {
            dt = (float)GetPhysicsProcessDeltaTime();
            if (dt <= 0f) dt = 1f / 60f;
        }
        _turretPivot.Rotation -= steer * Mathf.DegToRad(TurnSpeedDegPerSec * dt);
        if (Game.IsServer) _turretDirty = true;
    }

    /// <summary>服务器收到客户端发来的炮塔转向请求后调用。</summary>
    public void ServerApplyTurretDirection(float direction, float dt)
    {
        if (!IsAlive) return;
        if (direction > 0f) ApplyTurret(1f, dt);
        else if (direction < 0f) ApplyTurret(-1f, dt);
    }

    /// <summary>客户端收到服务器广播的炮塔角度：本机自己的坦克由本地预测，不走回声。</summary>
    public void ApplyTurretAngleFromServer(float angle)
    {
        if (!IsAlive || _turretPivot == null) return;
        if (IsLocalHuman) return;
        _turretPivot.Rotation = angle;
    }

    public void SetAmmoFromServer(int ammo)
    {
        if (!IsAlive) return;
        Ammo = ammo;
    }

    // ======================== FixedNetworkTransform ========================

    private void AddIncrement(Vector2 worldDelta, float rotDelta)
    {
        _localTick++;
        ApplyIncrement(worldDelta, rotDelta);

        if (Game.IsServer)
        {
            _authoritativeTick = _localTick;
            _shouldUpdate = true;
        }
        else
        {
            _pending.AddLast(new MoveIncrement { Tick = _localTick, Move = worldDelta, Rotate = rotDelta });
            Game.RequestMoveIncrement(_localTick, worldDelta, rotDelta);
        }
    }

    /// <summary>服务器收到客户端上报的增量后调用：叠加到权威状态并更新已确认序号。</summary>
    public void ServerReceiveIncrement(ulong tick, Vector2 worldDelta, float rotDelta)
    {
        if (!IsAlive) return;
        ApplyIncrement(worldDelta, rotDelta);
        _authoritativeTick = tick;
        _shouldUpdate = true;
    }

    private void ApplyIncrement(Vector2 worldDelta, float rotDelta)
    {
        if (worldDelta.LengthSquared() > 0.000001f)
        {
            // 对应原项目刚体被直接改 transform 后的滑动：撞墙后沿墙面滑，而不是完全停住。
            Vector2 remaining = worldDelta;
            for (int i = 0; i < 3; i++)
            {
                KinematicCollision2D collision = MoveAndCollide(remaining, false, 0.001f, true);
                if (collision == null) break;
                Vector2 slid = collision.GetRemainder().Slide(collision.GetNormal());
                if (slid.LengthSquared() < 0.000001f) break;
                remaining = slid;
            }
        }

        if (Mathf.Abs(rotDelta) > 0.000001f)
        {
            // 原地转向不做阻挡检测：贴着墙时 3° 一步的旋转检测会让坦克永久卡死（电脑玩家原地掉头就转不动）。
            // 这里和原项目直接改刚体 transform 的行为一致：转向立即生效，车身与墙的少量重叠由下一次移动时的
            // MoveAndCollide 恢复（recoveryAsCollision）推开。
            Rotation += rotDelta;
        }
    }

    /// <summary>
    /// 客户端收到服务器的权威快照：覆盖车身，去掉已确认的本地增量，再把尚未确认的增量重新叠回去。
    /// </summary>
    public void ApplyTankSnapshot(Vector2 position, float rotation, ulong tick)
    {
        if (!IsAlive) return;
        GlobalPosition = position;
        Rotation = rotation;

        if (!IsLocalHuman) return;

        while (_pending.Count > 0 && _pending.First.Value.Tick <= tick)
            _pending.RemoveFirst();

        foreach (MoveIncrement increment in _pending)
            ApplyIncrement(increment.Move, increment.Rotate);
    }

    private void UpdateServerNetwork(float dt)
    {
        // 20 Hz 快照：有变化才广播。
        _snapshotTimer += dt;
        if (_snapshotTimer >= SnapshotInterval)
        {
            _snapshotTimer = 0f;
            if (_shouldUpdate)
            {
                _shouldUpdate = false;
                Game.BroadcastTankSnapshot(this);
            }
        }

        // 炮塔角度变化时按 20 Hz 广播；另外每 0.25 秒兜底一次，保证中途加入/偶发异常也能拿到正确朝向。
        _turretFallbackTimer += dt;
        _turretSendTimer += dt;
        if (_turretFallbackTimer >= TurretFallbackInterval)
        {
            _turretDirty = false;
            _turretFallbackTimer = 0f;
            _turretSendTimer = 0f;
            Game.BroadcastTurretAngle(this);
        }
        else if (_turretDirty && _turretSendTimer >= SnapshotInterval)
        {
            _turretDirty = false;
            _turretSendTimer = 0f;
            Game.BroadcastTurretAngle(this);
        }
    }

    // ======================== 开火与命中 ========================

    /// <summary>
    /// 服务器端开火。真人通过 GameController 的 RPC 调用，电脑玩家直接调用。
    /// </summary>
    public bool TryFire()
    {
        if (!Game.IsServer || !IsAlive) return false;
        if (Ammo <= 0) return false;

        Vector2 dir = TurretForward;
        Vector2 spawn = GetMuzzleSpawnPosition();
        if (!Game.SpawnBullet(this, spawn, dir * BulletSpeedValue)) return false;

        Ammo -= 1;
        _ammoRefundTimes.Enqueue(Game.NowSeconds() + BulletLifeTimeValue);
        Game.BroadcastAmmo(this);
        return true;
    }

    /// <summary>坦克被子弹命中后由服务器移除；这里只负责停止逻辑，节点销毁由 GameController 处理。</summary>
    public void MarkDestroyed()
    {
        IsAlive = false;
        _pending.Clear();
        SetPhysicsProcess(false);
        SetProcess(false);
    }
}
