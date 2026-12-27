using Godot;

namespace TankTrouble;

/// <summary>
/// 子弹基类：统一处理发射、命中判定、到点销毁和网络快照校正。
/// 服务器模拟位置并判定命中，客户端用同一套弹道数学本地推进、由服务器快照校正。
/// </summary>
public abstract partial class BulletController : Node2D
{
    /// <summary>由服务器在生成时写入，用于命中时给射手记击杀（只在服务器使用）。</summary>
    public ulong ShooterId { get; protected set; } = ulong.MaxValue;

    public int NetId { get; protected set; }
    public int RoundId { get; protected set; }
    public Vector2 Velocity { get; protected set; }
    public bool IsAlive { get; protected set; } = true;

    /// <summary>子弹初速度，坦克用它解算射击提前量。由具体子弹类型提供。</summary>
    public abstract float BulletSpeed { get; }

    /// <summary>子弹存活时间，到点自动销毁。由具体子弹类型提供。</summary>
    public abstract float BulletLifeTime { get; }

    protected GameController Game;
    protected float LifeTimeElapsed;

    private static readonly Color DefaultBulletColor = new(0.1006f, 0.1006f, 0.1006f);

    /// <summary>AddChild 之前调用，写入服务器分配的编号、射手、出生位置与初速度。</summary>
    public void Configure(GameController game, int roundId, int netId, ulong shooterId, Vector2 position, Vector2 velocity)
    {
        Game = game;
        RoundId = roundId;
        NetId = netId;
        ShooterId = shooterId;
        Position = position;
        Velocity = velocity;
        IsAlive = true;
    }

    public override void _Ready()
    {
        ZIndex = 4;
        AddToGroup("Bullet");
        QueueRedraw();
    }

    public override void _Draw()
    {
        // 原项目是 0.3 缩放的深色圆形 Sprite（半径 0.15）。
        DrawCircle(Vector2.Zero, BulletBallistics.Radius, GetBulletColor());
    }

    protected virtual Color GetBulletColor() => DefaultBulletColor;

    /// <summary>发射：沿自身朝向（本地 -Y 轴）给出初速度。</summary>
    protected virtual void Launch()
    {
        // 初速度已在 Configure 中由服务器写入。
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsAlive || Game == null) return;
        float dt = (float)delta;
        LifeTimeElapsed += dt;

        // 本地推进 + 墙面完全弹性反射；客户端之后会被服务器快照校正。
        Vector2 pos = GlobalPosition;
        Vector2 vel = Velocity;
        BulletBallistics.Step(ref pos, ref vel, dt, Game.Map.WallRects);
        GlobalPosition = pos;
        Velocity = vel;

        if (!Game.IsServer) return;

        // 服务器判定：到寿命自毁。
        if (LifeTimeElapsed >= BulletLifeTime)
        {
            DestroySelf();
            return;
        }

        // 服务器判定：命中任意坦克（包括射手自己）即销毁，由 GameController 结算战绩。
        Vector2 halfExtents = new(TankController.BodyWidth * 0.5f, TankController.BodyLength * 0.5f);
        foreach (TankController tank in Game.Tanks.Values)
        {
            if (!tank.IsAlive || tank.RoundId != RoundId) continue;
            if (!WallGeometry.CircleIntersectsOrientedRect(pos, BulletBallistics.Radius, tank.GlobalTransform, halfExtents)) continue;
            Game.OnBulletHitTank(this, tank);
            return;
        }
    }

    /// <summary>客户端收到服务器的权威位置/速度快照。</summary>
    public void ApplyServerSnapshot(Vector2 position, Vector2 velocity)
    {
        if (!IsAlive) return;
        GlobalPosition = position;
        Velocity = velocity;
    }

    /// <summary>命中判定：默认撞到坦克就销毁。</summary>
    public virtual bool ShouldDestroyOnHit(TankController tank) => true;

    /// <summary>销毁子弹：只有服务器能真正移除；客户端等待服务器的销毁广播。</summary>
    protected virtual void DestroySelf()
    {
        if (Game == null || !Game.IsServer) return;
        Game.DespawnBullet(this);
    }

    public void MarkRemoved()
    {
        IsAlive = false;
        SetPhysicsProcess(false);
        SetProcess(false);
    }
}
