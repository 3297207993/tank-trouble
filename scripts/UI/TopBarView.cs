using Godot;

namespace TankTrouble;

/// <summary>
/// 游戏内右上角的两个图标按钮：玩家列表（大厅）和计分板。
/// 按钮节点定义在 scenes/ui/TopBar.tscn，本脚本只负责点击与悬停调色。
/// </summary>
public partial class TopBarView : Control
{
    private static readonly Color HoverTint = new(0.95f, 0.71f, 0.27f, 1f);
    private static readonly Color PressedTint = new(0.84f, 0.61f, 0.20f, 1f);

    // 战场背景是白色：原本偏白的“用户”图标直接放上去几乎看不见，所以按贴图亮度做深色 / 琥珀色调色。
    private static readonly Color UserNormalTint = new(0.42f, 0.50f, 0.64f, 0.92f);
    private static readonly Color ScoreNormalTint = new(0.24f, 0.28f, 0.34f, 0.92f);

    private GameController _game;
    private TextureButton _userButton;
    private TextureButton _scoreButton;

    public override void _Ready()
    {
        _userButton = GetNode<TextureButton>("%UserButton");
        _scoreButton = GetNode<TextureButton>("%ScoreButton");
        _userButton.TooltipText = Localization.Get("topbar.lobby");
        _scoreButton.TooltipText = Localization.Get("topbar.scoreboard");

        _userButton.Pressed += () => _game?.ShowLobby(true);
        _scoreButton.Pressed += () => _game?.ShowScoreboard(true);
        HookHoverTint(_userButton, UserNormalTint);
        HookHoverTint(_scoreButton, ScoreNormalTint);
        Visible = false;
    }

    public void Init(GameController game)
    {
        _game = game;
    }

    private static void HookHoverTint(TextureButton button, Color normalTint)
    {
        button.Modulate = normalTint;
        button.MouseEntered += () => button.Modulate = HoverTint;
        button.MouseExited += () => button.Modulate = normalTint;
        button.ButtonDown += () => button.Modulate = PressedTint;
        button.ButtonUp += () => button.Modulate = HoverTint;
    }
}
