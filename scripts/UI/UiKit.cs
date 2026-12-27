using Godot;

namespace TankTrouble;

/// <summary>
/// 界面公共样式与控件工厂：把原项目 TankTheme.uss 的深蓝面板 + 暖白文字 + 琥珀强调色
/// 翻译成 Godot 的 StyleBoxFlat / Theme 覆盖。所有界面统一从这里取颜色、字体和按钮样式。
/// </summary>
public static class UiKit
{
    // ---- 调色板（取自 TankTheme.uss） ----
    public static readonly Color Text = new(244f / 255f, 239f / 255f, 228f / 255f);
    public static readonly Color TextSoft = new(244f / 255f, 239f / 255f, 228f / 255f, 0.85f);
    public static readonly Color TextMuted = new(244f / 255f, 239f / 255f, 228f / 255f, 0.55f);
    public static readonly Color TextFaint = new(244f / 255f, 239f / 255f, 228f / 255f, 0.45f);
    public static readonly Color Amber = new(242f / 255f, 181f / 255f, 68f / 255f);
    public static readonly Color AmberLight = new(250f / 255f, 205f / 255f, 120f / 255f);
    public static readonly Color AmberPressed = new(214f / 255f, 155f / 255f, 50f / 255f);
    public static readonly Color AmberButtonHover = new(250f / 255f, 193f / 255f, 88f / 255f);
    public static readonly Color Danger = new(240f / 255f, 138f / 255f, 118f / 255f);
    public static readonly Color DangerPressed = new(0.93f, 0.41f, 0.35f);
    public static readonly Color CardDark = new(13f / 255f, 23f / 255f, 39f / 255f);
    public static readonly Color CardGlass = new(13f / 255f, 23f / 255f, 39f / 255f, 0.82f);
    public static readonly Color White005 = new(1f, 1f, 1f, 0.05f);
    public static readonly Color White006 = new(1f, 1f, 1f, 0.06f);
    public static readonly Color White010 = new(1f, 1f, 1f, 0.10f);
    public static readonly Color White012 = new(1f, 1f, 1f, 0.12f);
    public static readonly Color White016 = new(1f, 1f, 1f, 0.16f);
    public static readonly Color White022 = new(1f, 1f, 1f, 0.22f);
    public static readonly Color AmberLow = new(242f / 255f, 181f / 255f, 68f / 255f, 0.10f);
    public static readonly Color AmberMed = new(242f / 255f, 181f / 255f, 68f / 255f, 0.16f);
    public static readonly Color Silver = new(199f / 255f, 204f / 255f, 214f / 255f);
    public static readonly Color Bronze = new(204f / 255f, 140f / 255f, 89f / 255f);
    public static readonly Color Green = new(134f / 255f, 203f / 255f, 157f / 255f);

    private static Font _font;
    private static Theme _theme;
    private static Texture2D _hoverBg;
    private static Texture2D _grabber;
    private static Texture2D _grabberHover;

    public static Font Font
    {
        get
        {
            if (_font == null && ResourceLoader.Exists("res://assets/fonts/STKAITI.ttf"))
                _font = GD.Load<Font>("res://assets/fonts/STKAITI.ttf");
            return _font;
        }
    }

    public static Theme CreateTheme()
    {
        if (_theme == null)
        {
            _theme = new Theme { DefaultFont = Font, DefaultFontSize = 20 };
        }
        return _theme;
    }

    public static Texture2D LoadTexture(string path)
    {
        return ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
    }

    // ======================== StyleBox 工厂 ========================

    public static StyleBoxFlat Box(Color bg, int radius = 0, Color? border = null, int borderWidth = 0, int padH = 0, int padV = 0)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border ?? Colors.Transparent,
            BorderWidthLeft = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
        };
        return sb;
    }

    public static StyleBoxFlat Box(Color bg, int radius, Color border, int borderWidth, int padLeft, int padTop, int padRight, int padBottom)
    {
        StyleBoxFlat sb = Box(bg, radius, border, borderWidth, 0, 0);
        sb.ContentMarginLeft = padLeft;
        sb.ContentMarginTop = padTop;
        sb.ContentMarginRight = padRight;
        sb.ContentMarginBottom = padBottom;
        return sb;
    }

    // ======================== 文本 ========================

    public static Label Label(string text, int fontSize, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    public static void SetLabel(Label label, int fontSize, Color color)
    {
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
    }

    // ======================== 按钮 ========================

    public enum ButtonKind
    {
        Primary,
        Ghost,
        Danger,
    }

    /// <summary>创建标准按钮（对应 .tk-btn 及 primary / ghost / danger 变体）。</summary>
    public static Button Button(string text, ButtonKind kind, int fontSize, int width = 0, int height = 52, int radius = 10)
    {
        var button = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(width, height),
        };
        button.AddThemeFontSizeOverride("font_size", fontSize);
        ApplyButtonKind(button, kind);
        var focus = new StyleBoxEmpty();
        button.AddThemeStyleboxOverride("focus", focus);
        return button;
    }

    public static void ApplyButtonKind(Button button, ButtonKind kind)
    {
        Color border;
        Color font;
        Color fontHover;
        Color fontPressed;
        Color fontDisabled;

        switch (kind)
        {
            case ButtonKind.Primary:
                border = new Color(1f, 214f / 255f, 140f / 255f, 0.85f);
                font = new Color(38f / 255f, 32f / 255f, 22f / 255f);
                fontHover = font;
                fontPressed = font;
                fontDisabled = new Color(Text.R, Text.G, Text.B, 0.30f);
                button.AddThemeStyleboxOverride("normal", Box(Amber, 10, border, 1));
                button.AddThemeStyleboxOverride("hover", Box(AmberButtonHover, 10, border, 1));
                button.AddThemeStyleboxOverride("pressed", Box(AmberPressed, 10, border, 1));
                button.AddThemeStyleboxOverride("disabled", Box(White006, 10, White010, 1));
                break;

            case ButtonKind.Danger:
                border = new Color(240f / 255f, 138f / 255f, 118f / 255f, 0.45f);
                font = Danger;
                fontHover = new Color(1f, 245f / 255f, 240f / 255f);
                fontPressed = fontHover;
                fontDisabled = new Color(Text.R, Text.G, Text.B, 0.22f);
                button.AddThemeStyleboxOverride("normal", Box(new Color(213f / 255f, 0f, 2f / 255f, 0.10f), 10, border, 1));
                button.AddThemeStyleboxOverride("hover", Box(new Color(213f / 255f, 0f, 2f / 255f, 0.85f), 10, new Color(1f, 160f / 255f, 140f / 255f, 0.9f), 1));
                button.AddThemeStyleboxOverride("pressed", Box(new Color(170f / 255f, 0f, 2f / 255f, 1f), 10, border, 1));
                button.AddThemeStyleboxOverride("disabled", Box(new Color(1f, 1f, 1f, 0.04f), 10, new Color(1f, 1f, 1f, 0.08f), 1));
                break;

            default:
                border = White022;
                font = new Color(Text.R, Text.G, Text.B, 0.90f);
                fontHover = font;
                fontPressed = font;
                fontDisabled = new Color(Text.R, Text.G, Text.B, 0.30f);
                button.AddThemeStyleboxOverride("normal", Box(new Color(1f, 1f, 1f, 0.04f), 10, border, 1));
                button.AddThemeStyleboxOverride("hover", Box(White012, 10, border, 1));
                button.AddThemeStyleboxOverride("pressed", Box(new Color(1f, 1f, 1f, 0.20f), 10, border, 1));
                button.AddThemeStyleboxOverride("disabled", Box(new Color(1f, 1f, 1f, 0.03f), 10, White010, 1));
                break;
        }

        button.AddThemeColorOverride("font_color", font);
        button.AddThemeColorOverride("font_hover_color", fontHover);
        button.AddThemeColorOverride("font_pressed_color", fontPressed);
        button.AddThemeColorOverride("font_disabled_color", fontDisabled);
        button.AddThemeColorOverride("font_focus_color", font);
    }

    /// <summary>主菜单左下角的文字链接按钮：无底板无边框，悬停时显示左浓右淡的横向渐变贴图。</summary>
    public static Button LinkButton(string text, int fontSize, int width, int height, Color color, Color hoverColor, Color pressedColor, bool withHoverTexture)
    {
        var button = new Button
        {
            Text = text,
            Alignment = HorizontalAlignment.Left,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(width, height),
        };
        button.AddThemeFontSizeOverride("font_size", fontSize);

        var normal = new StyleBoxEmpty { ContentMarginLeft = 16 };
        StyleBox hover;
        if (withHoverTexture)
        {
            _hoverBg ??= LoadTexture("res://assets/ui/start_hover_bg.png");
            hover = new StyleBoxTexture { Texture = _hoverBg, ContentMarginLeft = 16 };
        }
        else
        {
            hover = new StyleBoxEmpty { ContentMarginLeft = 16 };
        }
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty { ContentMarginLeft = 16 });
        button.AddThemeStyleboxOverride("disabled", new StyleBoxEmpty { ContentMarginLeft = 16 });
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        button.AddThemeColorOverride("font_color", color);
        button.AddThemeColorOverride("font_hover_color", hoverColor);
        button.AddThemeColorOverride("font_pressed_color", pressedColor);
        button.AddThemeColorOverride("font_focus_color", color);
        button.AddThemeColorOverride("font_disabled_color", color);
        return button;
    }

    // ======================== 布局辅助 ========================

    public static HBoxContainer HBox(int separation = 0)
    {
        var box = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", separation);
        return box;
    }

    public static VBoxContainer VBox(int separation = 0)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", separation);
        return box;
    }

    public static Control Spacer(bool horizontal = true, bool vertical = false)
    {
        return new Control
        {
            SizeFlagsHorizontal = horizontal ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill,
            SizeFlagsVertical = vertical ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    public static Control FixedSize(Control control, float width, float height)
    {
        control.CustomMinimumSize = new Vector2(width, height);
        return control;
    }

    /// <summary>用 MarginContainer 包一层，给单个控件加上外边距。</summary>
    public static MarginContainer Margin(Control child, int left = 0, int top = 0, int right = 0, int bottom = 0)
    {
        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", left);
        margin.AddThemeConstantOverride("margin_top", top);
        margin.AddThemeConstantOverride("margin_right", right);
        margin.AddThemeConstantOverride("margin_bottom", bottom);
        margin.AddChild(child);
        return margin;
    }

    public static void Fill(Control control)
    {
        control.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    /// <summary>生成 HSlider 的圆形滑块图标。</summary>
    public static Texture2D MakeDotTexture(int size, Color color)
    {
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        float center = (size - 1) * 0.5f;
        float radius = size * 0.5f - 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = new Vector2(x - center, y - center).Length();
                float alpha = Mathf.Clamp(radius - dist + 0.5f, 0f, 1f);
                image.SetPixel(x, y, new Color(color.R, color.G, color.B, color.A * alpha));
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    public static Texture2D Grabber => _grabber ??= MakeDotTexture(16, Amber);
    public static Texture2D GrabberHover => _grabberHover ??= MakeDotTexture(16, AmberLight);
}
