using Godot;

namespace TankTrouble;

/// <summary>
/// 切角战术面板外框：作为 PanelContainer 的第一层子控件绘制在内容后方。
/// 包含投影、双层细描边、四角高亮括号与右侧精密刻度。
/// </summary>
public partial class TacticalFrame : Control
{
    [Export] public Color FillColor { get; set; } = new(0.035f, 0.066f, 0.118f, 0.975f);
    [Export] public Color BorderColor { get; set; } = new(0.95f, 0.71f, 0.27f, 0.30f);
    [Export] public Color AccentColor { get; set; } = new(0.95f, 0.71f, 0.27f, 0.95f);
    [Export] public Color SecondaryAccentColor { get; set; } = new(0.38f, 0.78f, 0.85f, 0.78f);
    [Export] public float CutSize { get; set; } = 14f;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X < 24f || size.Y < 24f) return;

        float cut = Mathf.Clamp(CutSize, 4f, Mathf.Min(size.X, size.Y) * 0.2f);

        // 柔和的分层投影，让面板从战场或底纹上浮起来。
        DrawChamferFill(size, cut + 4f, new Vector2(0f, 12f), 6f, new Color(0f, 0f, 0f, 0.18f));
        DrawChamferFill(size, cut + 2f, new Vector2(0f, 5f), 2f, new Color(0f, 0f, 0f, 0.30f));

        DrawChamferFill(size, cut, Vector2.Zero, 0f, FillColor);
        DrawChamferOutline(size, cut, BorderColor, 1.25f);
        DrawChamferOutline(size, Mathf.Max(2f, cut - 5f), new Color(1f, 1f, 1f, 0.05f), 1f, 5f);

        // 顶部与底部的能量条。
        DrawLine(new Vector2(cut + 12f, 1f), new Vector2(cut + 148f, 1f), AccentColor, 2.5f, true);
        DrawLine(new Vector2(cut + 156f, 1f), new Vector2(cut + 188f, 1f), SecondaryAccentColor, 2.5f, true);
        DrawLine(new Vector2(size.X - cut - 108f, size.Y - 1f), new Vector2(size.X - cut - 12f, size.Y - 1f), SecondaryAccentColor, 2f, true);

        DrawCornerAccents(size, cut);
    }

    private void DrawCornerAccents(Vector2 size, float cut)
    {
        const float inset = 8f;
        Color bright = AccentColor;

        DrawLine(new Vector2(inset + 10f, inset), new Vector2(inset + 48f, inset), bright, 2f, true);
        DrawLine(new Vector2(inset, inset + 10f), new Vector2(inset, inset + 30f), bright, 2f, true);

        DrawLine(new Vector2(size.X - inset - 48f, size.Y - inset), new Vector2(size.X - inset - 10f, size.Y - inset), bright, 2f, true);
        DrawLine(new Vector2(size.X - inset, size.Y - inset - 30f), new Vector2(size.X - inset, size.Y - inset - 10f), bright, 2f, true);
    }

    // DrawChamferOutline 的内层细线与四角括号共同构成框体层次，列表外侧不再放容易被误读为滚动条的刻度。
    private void DrawChamferFill(Vector2 size, float cut, Vector2 offset, float grow, Color color)
    {
        Vector2[] points = BuildPoints(size, cut, offset, grow);
        DrawColoredPolygon(points, color);
    }

    private void DrawChamferOutline(Vector2 size, float cut, Color color, float width, float inset = 0f)
    {
        Vector2[] points = BuildPoints(size, cut, new Vector2(inset, inset), -inset * 2f);
        Vector2[] closed = new Vector2[points.Length + 1];
        for (int i = 0; i < points.Length; i++) closed[i] = points[i];
        closed[^1] = points[0];
        DrawPolyline(closed, color, width, true);
    }

    private static Vector2[] BuildPoints(Vector2 size, float cut, Vector2 offset, float delta)
    {
        Vector2 min = offset;
        Vector2 max = offset + size + new Vector2(delta, delta);
        float w = max.X - min.X;
        float h = max.Y - min.Y;
        float c = Mathf.Clamp(cut, 0f, Mathf.Min(w, h) * 0.4f);

        return new[]
        {
            new Vector2(min.X + c, min.Y),
            new Vector2(max.X - c, min.Y),
            new Vector2(max.X, min.Y + c),
            new Vector2(max.X, max.Y - c),
            new Vector2(max.X - c, max.Y),
            new Vector2(min.X + c, max.Y),
            new Vector2(min.X, max.Y - c),
            new Vector2(min.X, min.Y + c),
        };
    }
}
