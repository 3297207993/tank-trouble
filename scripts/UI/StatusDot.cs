using Godot;

namespace TankTrouble;

/// <summary>带柔光外环的状态指示灯；通过 Control.Modulate 着色。</summary>
public partial class StatusDot : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 center = Size * 0.5f;
        DrawCircle(center, 7f, new Color(1f, 1f, 1f, 0.09f));
        DrawCircle(center, 4.6f, new Color(1f, 1f, 1f, 0.20f));
        DrawCircle(center, 2.6f, Colors.White);
    }
}
