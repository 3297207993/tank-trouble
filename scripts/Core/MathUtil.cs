using Godot;

namespace TankTrouble;

/// <summary>角度相关的纯数学辅助。</summary>
public static class MathUtil
{
    /// <summary>
    /// 从 from 转到 to 的有符号夹角（弧度，范围 -PI..PI）。正方向与 Godot 的 Rotation 增加方向一致（画面顺时针）。
    /// 相当于 Unity 的 Vector3.SignedAngle 在 Godot y 轴向下坐标系里的对应版本。
    /// </summary>
    public static float SignedAngle(Vector2 from, Vector2 to)
    {
        if (from.LengthSquared() < 1e-12f || to.LengthSquared() < 1e-12f) return 0f;
        float angle = from.AngleTo(to);
        return from.Cross(to) >= 0f ? angle : -angle;
    }
}
