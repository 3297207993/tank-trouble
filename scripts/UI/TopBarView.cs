using Godot;

namespace TankTrouble;

/// <summary>游戏内右上角的两个图标按钮：玩家列表（大厅）和计分板。对应原项目 HostTopCanvasManager + Canvas。</summary>
public partial class TopBarView : Control
{
    private GameController _game;
    private TextureButton _userButton;
    private TextureButton _scoreButton;

    public void Init(GameController game)
    {
        _game = game;
        Name = "TopBar";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // Panel 宽 1000、右上角对齐，两个 100×100 的按钮分别位于距右 50 和 150 的位置（对应场景里的 x=950 / 850）。
        // 战场背景是白色：原本偏白的“用户”图标直接放上去几乎看不见，这里按贴图亮度做深色 / 琥珀色调色。
        _userButton = MakeIconButton("UserButton", "res://assets/ui/icon_users.png", -150f, new Color(0.42f, 0.50f, 0.64f, 0.92f));
        _userButton.Pressed += () => _game.ShowLobby(true);
        AddChild(_userButton);

        _scoreButton = MakeIconButton("ScoreButton", "res://assets/ui/icon_score.png", -250f, new Color(0.24f, 0.28f, 0.34f, 0.92f));
        _scoreButton.Pressed += () => _game.ShowScoreboard(true);
        AddChild(_scoreButton);

        Visible = false;
    }

    private static TextureButton MakeIconButton(string name, string texturePath, float offsetLeftFromRight, Color normalTint)
    {
        Color hoverTint = new(0.95f, 0.71f, 0.27f, 1f);
        Color pressedTint = new(0.84f, 0.61f, 0.20f, 1f);
        var button = new TextureButton
        {
            Name = name,
            TextureNormal = UiKit.LoadTexture(texturePath),
            IgnoreTextureSize = true,
            StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            Modulate = normalTint,
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = offsetLeftFromRight,
            OffsetRight = offsetLeftFromRight + 100f,
            OffsetTop = 0f,
            OffsetBottom = 100f,
        };
        button.MouseEntered += () => button.Modulate = hoverTint;
        button.MouseExited += () => button.Modulate = normalTint;
        button.ButtonDown += () => button.Modulate = pressedTint;
        button.ButtonUp += () => button.Modulate = hoverTint;
        return button;
    }
}
