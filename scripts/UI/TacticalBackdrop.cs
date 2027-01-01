using Godot;

namespace TankTrouble;

/// <summary>
/// 战术界面背景纹理：细网格、主网格、雷达同心环与屏幕边缘刻度。
/// 纯矢量绘制，随窗口尺寸自适应；压暗模式下降低存在感以免干扰战局。
/// </summary>
public partial class TacticalBackdrop : Control
{
    [Export] public float GridSpacing { get; set; } = 40f;

    private bool _dimmed;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
    }

    public void SetDimmed(bool dimmed)
    {
        if (_dimmed == dimmed) return;
        _dimmed = dimmed;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X < 2f || size.Y < 2f) return;

        float visibility = _dimmed ? 0.5f : 1f;
        float step = Mathf.Max(20f, GridSpacing);
        Color minor = new(0.46f, 0.66f, 0.86f, 0.032f * visibility);
        Color major = new(0.95f, 0.71f, 0.27f, 0.042f * visibility);

        int column = 0;
        for (float x = 0f; x <= size.X; x += step, column++)
        {
            DrawLine(new Vector2(x, 0f), new Vector2(x, size.Y), column % 4 == 0 ? major : minor, 1f);
        }

        int row = 0;
        for (float y = 0f; y <= size.Y; y += step, row++)
        {
            DrawLine(new Vector2(0f, y), new Vector2(size.X, y), row % 4 == 0 ? major : minor, 1f);
        }

        float baseRadius = Mathf.Min(size.X, size.Y);
        DrawRadar(new Vector2(size.X * 0.89f, size.Y * 0.19f), baseRadius * 0.30f, visibility);
        DrawRadar(new Vector2(size.X * 0.08f, size.Y * 0.85f), baseRadius * 0.22f, visibility * 0.8f);

        DrawEdgeBrackets(size, visibility);
        DrawRulers(size, visibility);
    }

    private void DrawRadar(Vector2 center, float radius, float visibility)
    {
        Color ring = new(0.95f, 0.71f, 0.27f, 0.055f * visibility);
        Color axis = new(0.45f, 0.75f, 0.88f, 0.04f * visibility);

        DrawArc(center, radius, 0f, Mathf.Tau, 96, ring, 1f, true);
        DrawArc(center, radius * 0.66f, 0f, Mathf.Tau, 72, ring, 1f, true);
        DrawArc(center, radius * 0.33f, 0f, Mathf.Tau, 48, ring, 1f, true);
        DrawLine(center + new Vector2(-radius, 0f), center + new Vector2(radius, 0f), axis, 1f);
        DrawLine(center + new Vector2(0f, -radius), center + new Vector2(0f, radius), axis, 1f);

        // 雷达右上象限的一小段扫描弧，作为静态装饰。
        Color sweep = new(0.95f, 0.71f, 0.27f, 0.11f * visibility);
        DrawArc(center, radius * 0.82f, -0.62f, -0.12f, 20, sweep, 2f, true);
    }

    private static Color BracketColor(float visibility) => new(0.95f, 0.71f, 0.27f, 0.34f * visibility);

    private void DrawEdgeBrackets(Vector2 size, float visibility)
    {
        const float inset = 18f;
        const float length = 34f;
        Color c = BracketColor(visibility);

        DrawLine(new Vector2(inset, inset), new Vector2(inset + length, inset), c, 2f, true);
        DrawLine(new Vector2(inset, inset), new Vector2(inset, inset + length), c, 2f, true);

        DrawLine(new Vector2(size.X - inset - length, inset), new Vector2(size.X - inset, inset), c, 2f, true);
        DrawLine(new Vector2(size.X - inset, inset), new Vector2(size.X - inset, inset + length), c, 2f, true);

        DrawLine(new Vector2(inset, size.Y - inset - length), new Vector2(inset, size.Y - inset), c, 2f, true);
        DrawLine(new Vector2(inset, size.Y - inset), new Vector2(inset + length, size.Y - inset), c, 2f, true);

        DrawLine(new Vector2(size.X - inset, size.Y - inset - length), new Vector2(size.X - inset, size.Y - inset), c, 2f, true);
        DrawLine(new Vector2(size.X - inset - length, size.Y - inset), new Vector2(size.X - inset, size.Y - inset), c, 2f, true);
    }

    private void DrawRulers(Vector2 size, float visibility)
    {
        Color tick = new(0.95f, 0.71f, 0.27f, 0.13f * visibility);
        int index = 0;
        for (float x = 32f; x < size.X - 32f; x += 24f, index++)
        {
            float h = index % 5 == 0 ? 8f : 3f;
            DrawLine(new Vector2(x, 0f), new Vector2(x, h), tick, 1f);
            DrawLine(new Vector2(x, size.Y - h), new Vector2(x, size.Y), tick, 1f);
        }
    }
}
