using Godot;

namespace TankTrouble;

/// <summary>房间席位的斜切分段指示条。</summary>
public partial class CapacityMeter : Control
{
    [Export] public int SegmentCount { get; set; } = 12;
    [Export] public Color ActiveColor { get; set; } = new(0.95f, 0.71f, 0.27f, 1f);
    [Export] public Color InactiveColor { get; set; } = new(1f, 1f, 1f, 0.08f);

    private float _ratio;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
    }

    public void SetFill(float ratio, Color? activeColor = null)
    {
        _ratio = Mathf.Clamp(ratio, 0f, 1f);
        if (activeColor.HasValue) ActiveColor = activeColor.Value;
        QueueRedraw();
    }

    public override void _Draw()
    {
        int count = Mathf.Max(1, SegmentCount);
        const float gap = 4f;
        float width = Size.X;
        float height = Size.Y;
        if (width < 8f || height < 2f) return;

        float segmentWidth = (width - gap * (count - 1)) / count;
        int litSegments = _ratio <= 0f ? 0 : Mathf.Clamp(Mathf.CeilToInt(_ratio * count), 1, count);

        for (int i = 0; i < count; i++)
        {
            float x = i * (segmentWidth + gap);
            const float skew = 2.5f;
            Vector2[] points =
            {
                new Vector2(x + skew, 0f),
                new Vector2(x + segmentWidth, 0f),
                new Vector2(x + segmentWidth - skew, height),
                new Vector2(x, height),
            };
            Color c = i < litSegments ? ActiveColor : InactiveColor;
            DrawColoredPolygon(points, c);
        }
    }
}
