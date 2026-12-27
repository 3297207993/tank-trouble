using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 服务器端的电脑玩家：感知、决策、导航、瞄准全部在服务器上跑。
/// 2D 全图可见，没有“看不见”的情况：直接锁定最近的敌方坦克，不再巡逻、记忆或听枪声。
/// 规则内尽可能强：瞬时反应、零瞄准误差、提前量射击；仍然受墙、转向速度、弹药和子弹飞行时间限制。
/// </summary>
public partial class AiTankController : Node
{
    private const float PerceptionInterval = 0.08f;
    private const float PathInterval = 0.35f;
    private const float DodgeCheckInterval = 0.06f;
    private const float DodgeHorizon = 1.15f;
    private const float DodgeRadius = 0.9f;
    private const float PreferredMinRange = 3.5f;
    private const float PreferredMaxRange = 8.5f;
    private const float FireCooldown = 1.0f;
    private const float AimTolerance = 0.7f;
    private const float MaxInterceptTime = 2.6f;
    private const float TankRadius = 0.75f;
    private const float PathClearance = 0.95f;
    private const float MoveProbe = 0.7f;
    private const float BulletSpawnOffset = 1.2f;
    private const float StuckCheckInterval = 0.5f;

    private MapGenerator _mapGenerator;
    private MapDataContainer _map;
    private TankController _tank;
    private Node2D _turret;
    private AiNavigation _navigation;
    private readonly RandomNumberGenerator _rng = new();

    private TankController _target;
    private Vector2 _targetPosition;
    private Vector2 _targetVelocity;
    private float _lastTargetSampleTime;
    private bool _targetShotClear;

    private TimeGate _perceiveLimit;
    private TimeGate _pathLimit;
    private TimeGate _fireLimit;
    private TimeGate _dodgeCheckLimit;
    private TimeGate _strafeLimit;
    private int _strafeSign = 1;

    private Vector2 _pathGoal;
    private bool _hasPathGoal;

    private Timed<Vector2> _dodge;
    private TimeGate _unstuckHold;
    private TimeGate _stuckCheckLimit;
    private Vector2 _stuckCheckPosition;
    private bool _wantsToMove;
    private bool _tryingToMove;

    private bool _initialized;
    private float _debugTimer;

    /// <summary>排查 AI 行为时打开（E2E 脚本的 --ai-debug 参数），每秒打印一次决策依据。</summary>
    public static bool DebugLogging;

    private CircleShape2D _moveShape;
    private CircleShape2D _clearShape;
    private PhysicsShapeQueryParameters2D _shapeQuery;
    private Rid _selfRid;

    private float Now => _tank != null && _tank.Game != null ? (float)_tank.Game.NowSeconds() : 0f;

    public void Initialize(MapGenerator generator, TankController ownerTank)
    {
        _mapGenerator = generator;
        _map = generator != null ? generator.CurrentMap : null;
        _tank = ownerTank;
        _turret = ownerTank?.GetNodeOrNull<Node2D>("TurretPivot");
        _navigation = new AiNavigation(generator);
        _rng.Randomize();

        if (generator == null || ownerTank == null || ownerTank.Game == null || !ownerTank.Game.IsServer || _turret == null)
        {
            SetPhysicsProcess(false);
            return;
        }

        _selfRid = _tank.GetRid();
        _moveShape = new CircleShape2D { Radius = TankRadius };
        _clearShape = new CircleShape2D { Radius = PathClearance };
        _shapeQuery = new PhysicsShapeQueryParameters2D
        {
            CollideWithBodies = true,
            CollideWithAreas = false,
            CollisionMask = 3,
        };

        float now = Now;
        _stuckCheckPosition = _tank.GlobalPosition;
        _stuckCheckLimit.Set(now, StuckCheckInterval);
        _strafeLimit.Set(now, _rng.RandfRange(0.5f, 1.2f));
        _initialized = true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_initialized || _tank == null || _turret == null || !_tank.IsAlive) return;
        if (_tank.Game == null || !_tank.Game.IsServer) return;

        if (_map == null)
        {
            _map = _mapGenerator.CurrentMap;
            if (_map == null) return;
        }

        float now = Now;
        UpdateTarget(now);
        UpdateBulletThreat(now);

        Vector2 moveDirection;
        bool wantsToMove;
        if (_dodge.TryGet(now, out moveDirection))
        {
            wantsToMove = moveDirection.LengthSquared() > 0.0001f;
        }
        else
        {
            wantsToMove = DecideMovement(now, out moveDirection);
        }
        _wantsToMove = wantsToMove;

        if (wantsToMove) DriveToward(moveDirection);
        else _tank.ApplyDrive(0f, 0f);

        Aim(now);
        CheckStuck(now);

        if (DebugLogging)
        {
            _debugTimer += (float)delta;
            if (_debugTimer >= 1f)
            {
                _debugTimer = 0f;
                LogDebugState(now);
            }
        }
    }

    private void LogDebugState(float now)
    {
        string targetInfo = "none";
        if (_target != null && _target.IsAlive)
        {
            Vector2 muzzle = _turret.GlobalPosition;
            Vector2 spawn = muzzle + _tank.TurretForward * BulletSpawnOffset;
            bool solved = SolveIntercept(spawn, _target.GlobalPosition, _targetVelocity, _tank.BulletSpeed, out Vector2 predicted, out float tt);
            float errDeg = solved ? Mathf.RadToDeg(MathUtil.SignedAngle(_tank.TurretForward, (predicted - muzzle).Normalized())) : -1f;
            bool pathClear = solved && IsShotPathClear(muzzle, predicted, _target);
            targetInfo = $"target={_target.PlayerId} dist={_tank.GlobalPosition.DistanceTo(_target.GlobalPosition):F2} clear={_targetShotClear} " +
                         $"solved={solved} tt={tt:F2} errDeg={errDeg:F2} pathClear={pathClear} muzzleSafe={MuzzleSafe()} fireDue={_fireLimit.IsDue(now)}";
        }
        GD.Print($"[AI-DBG] {_tank.PlayerId}: {targetInfo} ammo={_tank.Ammo} wantsMove={_wantsToMove} trying={_tryingToMove} " +
                 $"pos={_tank.GlobalPosition.Snapped(new Vector2(0.1f, 0.1f))} rot={_tank.Rotation:F2} turret={_tank.TurretAngle:F2} path={_navigation.Points.Count}");
    }

    // 全图可见：直接锁定最近的敌方坦克，不再做视线筛选、记忆和巡逻。
    private void UpdateTarget(float now)
    {
        if (!_perceiveLimit.TryPass(now, PerceptionInterval)) return;

        // 最近且能打到的目标优先；都被墙挡住时退而求其次选最近的。
        TankController best = null;
        bool bestClear = false;
        float bestDistance = float.MaxValue;
        foreach (TankController candidate in _tank.Game.Tanks.Values)
        {
            if (candidate == null || candidate == _tank || !candidate.IsAlive || candidate.RoundId != _tank.RoundId) continue;

            float distance = _tank.GlobalPosition.DistanceTo(candidate.GlobalPosition);
            bool clear = IsShotPathClear(_turret.GlobalPosition, candidate.GlobalPosition, candidate);
            if (clear == bestClear)
            {
                if (distance >= bestDistance) continue;
            }
            else if (!clear)
            {
                // 已经有一个能打到的目标，忽略被挡住的。
                continue;
            }
            best = candidate;
            bestClear = clear;
            bestDistance = distance;
        }

        if (best != null)
        {
            if (best != _target)
            {
                _target = best;
                _targetPosition = best.GlobalPosition;
                _targetVelocity = Vector2.Zero;
                _lastTargetSampleTime = now;
            }
            else
            {
                float dt = Mathf.Max(0.001f, now - _lastTargetSampleTime);
                Vector2 instantVelocity = (best.GlobalPosition - _targetPosition) / dt;
                // 限制异常值，避免开局瞬移或重生时算错提前量。
                if (instantVelocity.LengthSquared() > 36f) instantVelocity = instantVelocity.Normalized() * 6f;
                _targetVelocity = _targetVelocity.Lerp(instantVelocity, 0.65f);
                _lastTargetSampleTime = now;
            }
            _targetPosition = best.GlobalPosition;
            // 移动决策每帧都要用，和感知一起缓存，避免每帧重复射线。
            _targetShotClear = bestClear;
        }
        else
        {
            _target = null;
            _targetVelocity = Vector2.Zero;
            _targetShotClear = false;
        }
    }

    // 场上子弹都可见（只在服务器），直接判断子弹沿当前方向的直线路径是否会经过自己。
    private void UpdateBulletThreat(float now)
    {
        if (!_dodgeCheckLimit.TryPass(now, DodgeCheckInterval)) return;

        Vector2 me = _tank.GlobalPosition;
        float bestImpact = float.MaxValue;
        Vector2 bestDirection = Vector2.Zero;
        Vector2 bestBulletPos = Vector2.Zero;

        foreach (BulletController bullet in _tank.Game.Bullets.Values)
        {
            if (bullet == null || !bullet.IsAlive || bullet.RoundId != _tank.RoundId) continue;

            Vector2 pos = bullet.GlobalPosition;
            if (pos.DistanceTo(me) > 22f) continue;
            Vector2 vel = bullet.Velocity;
            float speed = vel.Length();
            if (speed < 0.5f) continue;

            Vector2 dir = vel / speed;
            float along = (me - pos).Dot(dir);
            // 已经飞过自己的子弹不算威胁，否则会在身边来回抽搐。
            if (along <= 0f) continue;
            float impactTime = along / speed;
            if (impactTime > DodgeHorizon) continue;
            Vector2 nearest = pos + dir * along;
            if (nearest.DistanceTo(me) > DodgeRadius) continue;

            if (impactTime < bestImpact)
            {
                bestImpact = impactTime;
                bestDirection = dir;
                bestBulletPos = pos;
            }
        }

        if (bestImpact >= float.MaxValue) return;

        Vector2 perp = new(-bestDirection.Y, bestDirection.X);
        float side = (me - bestBulletPos).Dot(perp);
        Vector2 forward = (-_tank.GlobalTransform.Y).Normalized();
        if (Mathf.Abs(side) < 0.05f) side = forward.Dot(perp);
        float sign = side >= 0f ? 1f : -1f;

        Vector2 candidate = perp * sign;
        if (!CanMove(candidate))
        {
            candidate = -candidate;
            if (!CanMove(candidate)) return;
        }
        _dodge.Set(now, 0.3f, candidate);
    }

    private bool DecideMovement(float now, out Vector2 direction)
    {
        direction = Vector2.Zero;
        if (_target == null || !_target.IsAlive) return false;

        Vector2 targetPos = _target.GlobalPosition;
        Vector2 toTarget = targetPos - _tank.GlobalPosition;
        float distance = toTarget.Length();
        if (distance < 0.01f) return false;
        Vector2 dirTo = toTarget / distance;

        // 没子弹时以脱离为主，等 30 秒的补给。
        if (_tank.Ammo <= 0)
        {
            Vector2 away = -dirTo;
            if (CanMove(away)) { direction = away; return true; }
            return FollowPath(now, _tank.GlobalPosition + away * 6f, out direction);
        }

        // 隔着墙时先绕过去：侧向绕圈只适合双方能互相射击的情况。
        if (!_targetShotClear)
        {
            return FollowPath(now, targetPos, out direction);
        }

        if (distance > PreferredMaxRange)
        {
            if (CanMove(dirTo)) { direction = dirTo; return true; }
            return FollowPath(now, targetPos, out direction);
        }

        if (distance < PreferredMinRange)
        {
            if (CanMove(-dirTo)) { direction = -dirTo; return true; }
        }

        // 侧向绕圈：保持炮塔独立瞄准的同时让对手更难预判。
        if (_strafeLimit.IsDue(now))
        {
            _strafeSign = -_strafeSign;
            _strafeLimit.Set(now, _rng.RandfRange(0.7f, 1.4f));
        }
        Vector2 perp = new Vector2(-dirTo.Y, dirTo.X) * _strafeSign;
        if (CanMove(perp)) { direction = perp; return true; }
        perp = -perp;
        if (CanMove(perp)) { _strafeSign = -_strafeSign; direction = perp; return true; }
        if (CanMove(dirTo)) { direction = dirTo; return true; }
        return FollowPath(now, targetPos, out direction);
    }

    private bool FollowPath(float now, Vector2 goal, out Vector2 direction)
    {
        direction = Vector2.Zero;
        bool goalChanged = !_hasPathGoal || (_pathGoal - goal).LengthSquared() > 1.5f;
        if (_pathLimit.IsDue(now) || goalChanged)
        {
            _navigation.Repath(_tank.GlobalPosition, goal, IsClearForTank);
            _pathLimit.Set(now, PathInterval);
            _pathGoal = goal;
            _hasPathGoal = true;
        }
        if (!_navigation.HasPath) return false;

        Vector2 waypoint = _navigation.CurrentWaypoint(_tank.GlobalPosition, 0.45f);
        Vector2 delta = waypoint - _tank.GlobalPosition;
        if (delta.LengthSquared() < 0.01f) return false;
        direction = delta.Normalized();
        return true;
    }

    private void DriveToward(Vector2 direction)
    {
        if (direction.LengthSquared() < 0.0001f) return;
        direction = direction.Normalized();

        Vector2 forward = (-_tank.GlobalTransform.Y).Normalized();
        // MathUtil.SignedAngle 以画面顺时针为正；TankController.ApplyDrive 的 steer 以左转为正，所以这里取反。
        float signedDeg = Mathf.RadToDeg(MathUtil.SignedAngle(forward, direction));
        float abs = Mathf.Abs(signedDeg);
        float throttle = abs < 45f ? 1f : abs < 95f ? 0.5f : 0f;
        float steer = Mathf.Clamp(-signedDeg / 12f, -1f, 1f);
        _tryingToMove = throttle > 0f;
        _tank.ApplyDrive(throttle, steer);
    }

    // 瞄准与开火：用子弹速度解算目标的提前量命中点，把炮塔转过去；
    // 角度误差、弹道是否被挡、炮口安全和冷却都满足时才开火。
    private void Aim(float now)
    {
        if (_target != null && _target.IsAlive)
        {
            Vector2 muzzle = _turret.GlobalPosition;
            // 子弹实际生成在炮口前 1.2，提前量必须从生成点算，否则目标横移会打偏。
            Vector2 spawn = muzzle + _tank.TurretForward * BulletSpawnOffset;
            if (SolveIntercept(spawn, _target.GlobalPosition, _targetVelocity, _tank.BulletSpeed, out Vector2 predicted, out float travelTime)
                && travelTime <= MaxInterceptTime)
            {
                Vector2 aimDirection = predicted - muzzle;
                _tank.AimTurretTowards(aimDirection);

                if (_fireLimit.IsDue(now) && _tank.Ammo > 0
                    && Mathf.Abs(Mathf.RadToDeg(MathUtil.SignedAngle(_tank.TurretForward, aimDirection))) <= AimTolerance
                    && IsShotPathClear(muzzle, predicted, _target)
                    && MuzzleSafe())
                {
                    if (_tank.TryFire())
                    {
                        if (DebugLogging)
                        {
                            GD.Print($"[AI-FIRE] {_tank.PlayerId} -> {_target.PlayerId} t={now:F2} tt={travelTime:F2} " +
                                     $"pos={_tank.GlobalPosition.Snapped(new Vector2(0.01f, 0.01f))} targetPos={_target.GlobalPosition.Snapped(new Vector2(0.01f, 0.01f))} " +
                                     $"targetVel={_targetVelocity.Snapped(new Vector2(0.01f, 0.01f))} spawn={spawn.Snapped(new Vector2(0.01f, 0.01f))} " +
                                     $"predicted={predicted.Snapped(new Vector2(0.01f, 0.01f))} aim={aimDirection.Snapped(new Vector2(0.01f, 0.01f))} " +
                                     $"turretForward={_tank.TurretForward.Snapped(new Vector2(0.01f, 0.01f))} turretAngle={_tank.TurretAngle:F2}");
                        }
                        _fireLimit.Set(now, FireCooldown);
                    }
                }
                return;
            }

            // 解不出提前量时先跟住当前位置，等距离合适再开火。
            _tank.AimTurretTowards(_target.GlobalPosition - muzzle);
            return;
        }

        if (_wantsToMove)
        {
            _tank.AimTurretTowards(-_tank.GlobalTransform.Y);
        }
    }

    public static bool SolveIntercept(Vector2 muzzle, Vector2 targetPos, Vector2 targetVel, float bulletSpeed, out Vector2 point, out float time)
    {
        Vector2 d = targetPos - muzzle;
        if (bulletSpeed <= 0f) { point = targetPos; time = 0f; return false; }
        float a = targetVel.Dot(targetVel) - bulletSpeed * bulletSpeed;
        float b = 2f * d.Dot(targetVel);
        float c = d.Dot(d);

        float t;
        if (Mathf.Abs(a) < 0.0001f)
        {
            if (Mathf.Abs(b) < 0.0001f) { point = targetPos; time = 0f; return false; }
            t = -c / b;
        }
        else
        {
            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f) { point = targetPos; time = 0f; return false; }
            float sqrt = Mathf.Sqrt(discriminant);
            float t1 = (-b - sqrt) / (2f * a);
            float t2 = (-b + sqrt) / (2f * a);
            t = Mathf.Min(t1, t2) > 0f ? Mathf.Min(t1, t2) : Mathf.Max(t1, t2);
        }

        if (t <= 0f) { point = targetPos; time = 0f; return false; }
        point = targetPos + targetVel * t;
        time = t;
        return true;
    }

    // 检查炮塔到预测命中点的直线是否被墙或别的坦克挡住。
    private bool IsShotPathClear(Vector2 from, Vector2 to, TankController expected)
    {
        Vector2 delta = to - from;
        float distance = delta.Length();
        if (distance < 0.01f) return true;

        // 留出目标自身半径，避免把目标身后的墙误判成挡路。
        float checkDistance = Mathf.Max(0.1f, distance - 0.6f);
        var exclude = new Godot.Collections.Array<Rid> { _selfRid };
        PhysicsRayQueryParameters2D query = PhysicsRayQueryParameters2D.Create(from, from + delta / distance * checkDistance, 3, exclude);
        Godot.Collections.Dictionary hit = _tank.GetWorld2D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0) return true;

        if (!hit.TryGetValue("collider", out Variant colliderValue)) return true;
        GodotObject collider = colliderValue.AsGodotObject();
        return collider is TankController other && other == expected;
    }

    // 子弹生成点最多在炮口前 1.2；离墙太近时子弹会贴在墙上，满弹反弹可能打死自己。
    private bool MuzzleSafe()
    {
        Vector2 origin = _turret.GlobalPosition;
        Vector2 forward = _tank.TurretForward;
        // 只看墙：射线到 1.45 处有墙就认为贴墙；原项目用 0.18 半径圆形投射，这里用略保守的直线近似。
        PhysicsRayQueryParameters2D query = PhysicsRayQueryParameters2D.Create(origin, origin + forward * 1.45f, 1);
        Godot.Collections.Dictionary hit = _tank.GetWorld2D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0;
    }

    private bool CanMove(Vector2 direction)
    {
        if (direction.LengthSquared() < 0.0001f) return false;
        direction = direction.Normalized();

        _shapeQuery.Shape = _moveShape;
        _shapeQuery.Transform = new Transform2D(0f, _tank.GlobalPosition);
        _shapeQuery.Motion = direction * MoveProbe;
        _shapeQuery.Exclude = new Godot.Collections.Array<Rid> { _selfRid };
        float[] fractions = _tank.GetWorld2D().DirectSpaceState.CastMotion(_shapeQuery);
        return fractions.Length < 2 || fractions[1] >= 1f;
    }

    private bool IsClearForTank(Vector2 from, Vector2 to)
    {
        Vector2 delta = to - from;
        float distance = delta.Length();
        if (distance < 0.01f) return true;

        _shapeQuery.Shape = _clearShape;
        _shapeQuery.Transform = new Transform2D(0f, from);
        _shapeQuery.Motion = delta;
        _shapeQuery.Exclude = new Godot.Collections.Array<Rid> { _selfRid };
        float[] fractions = _tank.GetWorld2D().DirectSpaceState.CastMotion(_shapeQuery);
        return fractions.Length < 2 || fractions[1] >= 1f;
    }

    // 每 0.5 秒采样一次位置，位移太小说明被墙或别的坦克卡住：
    // 丢弃当前路径并朝随机方向侧移一小段时间，换条路继续追。
    private void CheckStuck(float now)
    {
        if (!_stuckCheckLimit.TryPass(now, StuckCheckInterval)) return;
        float moved = _tank.GlobalPosition.DistanceTo(_stuckCheckPosition);

        if (_tryingToMove && moved < 0.2f && _unstuckHold.IsDue(now))
        {
            _navigation.Clear();
            _unstuckHold.Set(now, 0.45f);
            Vector2 candidate = Vector2.FromAngle(_rng.RandfRange(0f, Mathf.Tau));
            if (!CanMove(candidate)) candidate = -candidate;
            _dodge.Set(now, 0.45f, candidate);
        }

        _stuckCheckPosition = _tank.GlobalPosition;
    }
}
