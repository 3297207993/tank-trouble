using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>子弹的运动与反射：圆在墙之间做完全弹性反弹，纯数学实现，服务器与客户端共用。</summary>
public static class BulletBallistics
{
    public const float Radius = 0.15f;

    /// <summary>
    /// 推进一帧：按速度移动并处理所有墙体反射。大 dt 时拆成小步，避免高速穿透薄墙。
    /// </summary>
    public static void Step(ref Vector2 pos, ref Vector2 vel, float delta, IReadOnlyList<WallRect> walls)
    {
        if (delta <= 0f) return;
        float speed = vel.Length();
        int steps = Math.Max(1, Mathf.CeilToInt(speed * delta / (Radius * 0.8f)));
        float stepDelta = delta / steps;
        for (int i = 0; i < steps; i++)
        {
            pos += vel * stepDelta;
            WallGeometry.ResolveCircleWalls(walls, ref pos, ref vel, Radius);
        }
    }
}
