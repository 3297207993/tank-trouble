using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>一堵墙的轴对齐矩形（世界坐标），也是子弹反射和建墙节点共用的几何数据。</summary>
public readonly struct WallRect
{
    public readonly Vector2 Center;
    public readonly Vector2 HalfExtents;

    public WallRect(Vector2 center, Vector2 halfExtents)
    {
        Center = center;
        HalfExtents = halfExtents;
    }

    public bool IsHorizontal => HalfExtents.X > HalfExtents.Y;
}

/// <summary>地图格子数据到墙体矩形、子弹圆形碰撞的纯几何工具。</summary>
public static class WallGeometry
{
    public const float WallThickness = 0.2f;

    /// <summary>
    /// 把地图的每条墙边变成 0.2 × 3 的碰撞矩形。相邻格子共享的边只生成一次，四条外边界也包含在内。
    /// </summary>
    public static List<WallRect> BuildWallRects(MapDataContainer map, float cellSize)
    {
        var rects = new List<WallRect>();
        if (map == null) return rects;

        float halfThick = WallThickness * 0.5f;
        float halfLen = cellSize * 0.5f;

        // 竖边：格子之间的竖墙（x = 0..XCount）
        for (int vx = 0; vx <= map.XCount; vx++)
        {
            for (int y = 0; y < map.YCount; y++)
            {
                bool wall = vx == 0
                    ? map.GetData(new Vector2I(0, y), BlockDirection.Left)
                    : vx == map.XCount
                        ? map.GetData(new Vector2I(map.XCount - 1, y), BlockDirection.Right)
                        : map.GetData(new Vector2I(vx, y), BlockDirection.Left);
                if (!wall) continue;

                rects.Add(new WallRect(
                    new Vector2(vx * cellSize, (y + 0.5f) * cellSize),
                    new Vector2(halfThick, halfLen)));
            }
        }

        // 横边：格子之间的横墙（y = 0..YCount）
        for (int hy = 0; hy <= map.YCount; hy++)
        {
            for (int x = 0; x < map.XCount; x++)
            {
                bool wall = hy == 0
                    ? map.GetData(new Vector2I(x, 0), BlockDirection.Up)
                    : hy == map.YCount
                        ? map.GetData(new Vector2I(x, map.YCount - 1), BlockDirection.Down)
                        : map.GetData(new Vector2I(x, hy), BlockDirection.Up);
                if (!wall) continue;

                rects.Add(new WallRect(
                    new Vector2((x + 0.5f) * cellSize, hy * cellSize),
                    new Vector2(halfLen, halfThick)));
            }
        }

        return rects;
    }

    /// <summary>
    /// 把圆形（子弹）推出墙体并做完全弹性反射（等效于 Unity 里弹力 1 的物理材质）。
    /// 角上连续碰到两面墙时依次反射；迭代几次处理重叠。
    /// </summary>
    public static void ResolveCircleWalls(IReadOnlyList<WallRect> walls, ref Vector2 pos, ref Vector2 vel, float radius)
    {
        if (walls == null) return;

        for (int iteration = 0; iteration < 4; iteration++)
        {
            bool hitAny = false;
            for (int i = 0; i < walls.Count; i++)
            {
                WallRect rect = walls[i];
                float minX = rect.Center.X - rect.HalfExtents.X;
                float maxX = rect.Center.X + rect.HalfExtents.X;
                float minY = rect.Center.Y - rect.HalfExtents.Y;
                float maxY = rect.Center.Y + rect.HalfExtents.Y;

                // 先做快速排除，避免每帧对几百堵墙做开方。
                if (pos.X + radius < minX || pos.X - radius > maxX ||
                    pos.Y + radius < minY || pos.Y - radius > maxY) continue;

                Vector2 closest = new(Mathf.Clamp(pos.X, minX, maxX), Mathf.Clamp(pos.Y, minY, maxY));
                Vector2 diff = pos - closest;
                float distSq = diff.LengthSquared();
                if (distSq >= radius * radius) continue;

                Vector2 normal;
                float penetration;
                if (distSq > 1e-12f)
                {
                    float dist = Mathf.Sqrt(distSq);
                    normal = diff / dist;
                    penetration = radius - dist;
                }
                else
                {
                    // 圆心已经进到墙里：沿最近的那一面推出去。
                    float dx = rect.HalfExtents.X - Mathf.Abs(pos.X - rect.Center.X);
                    float dy = rect.HalfExtents.Y - Mathf.Abs(pos.Y - rect.Center.Y);
                    if (dx < dy)
                    {
                        normal = new Vector2(pos.X < rect.Center.X ? -1f : 1f, 0f);
                        penetration = radius + dx;
                    }
                    else
                    {
                        normal = new Vector2(0f, pos.Y < rect.Center.Y ? -1f : 1f);
                        penetration = radius + dy;
                    }
                }

                pos += normal * penetration;
                float vn = vel.Dot(normal);
                if (vn < 0f) vel -= 2f * vn * normal;
                hitAny = true;
            }

            if (!hitAny) break;
        }
    }

    /// <summary>圆（子弹）与任意朝向矩形（坦克碰撞体）是否相交。</summary>
    public static bool CircleIntersectsOrientedRect(Vector2 circleCenter, float radius, Transform2D rectTransform, Vector2 halfExtents)
    {
        Vector2 local = rectTransform.AffineInverse() * circleCenter;
        Vector2 clamped = new(
            Mathf.Clamp(local.X, -halfExtents.X, halfExtents.X),
            Mathf.Clamp(local.Y, -halfExtents.Y, halfExtents.Y));
        return local.DistanceSquaredTo(clamped) <= radius * radius;
    }
}
