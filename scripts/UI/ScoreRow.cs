using Godot;

namespace TankTrouble;

/// <summary>
/// 计分板的一行，场景定义在 scenes/ui/ScoreRow.tscn。
/// 列宽与表头保持一致，前三名、本机玩家与 AI / 你标签通过主题变体高亮。
/// </summary>
public partial class ScoreRow : PanelContainer
{
    private static readonly Color AccentGold = new(0.95f, 0.71f, 0.27f, 1f);
    private static readonly Color AccentSilver = new(0.78f, 0.81f, 0.87f, 1f);
    private static readonly Color AccentBronze = new(0.80f, 0.55f, 0.35f, 1f);
    private static readonly Color AccentCyan = new(0.38f, 0.78f, 0.85f, 1f);

    private PanelContainer _rankBadge;
    private Label _rankLabel;
    private Label _nameLabel;
    private PanelContainer _botBadge;
    private PanelContainer _localBadge;
    private Label _localBadgeLabel;
    private Label _killsLabel;
    private Label _deathsLabel;
    private Label _survivalsLabel;
    private Color _accentColor = new(0f, 0f, 0f, 0f);

    public override void _Ready()
    {
        _rankBadge = GetNode<PanelContainer>("%RankBadge");
        _rankLabel = GetNode<Label>("%RankLabel");
        _nameLabel = GetNode<Label>("%NameLabel");
        _botBadge = GetNode<PanelContainer>("%BotBadge");
        _localBadge = GetNode<PanelContainer>("%LocalBadge");
        _localBadgeLabel = GetNode<Label>("%LocalBadgeLabel");
        _killsLabel = GetNode<Label>("%KillsLabel");
        _deathsLabel = GetNode<Label>("%DeathsLabel");
        _survivalsLabel = GetNode<Label>("%SurvivalsLabel");
    }

    public void Bind(PlayerData data, int rank, bool isLocalPlayer)
    {
        ThemeTypeVariation = isLocalPlayer
            ? "ScoreRowLocalPanel"
            : rank switch
            {
                1 => "ScoreRowFirstPanel",
                2 => "ScoreRowSecondPanel",
                3 => "ScoreRowThirdPanel",
                _ => "ScoreRowPanel",
            };

        _accentColor = isLocalPlayer
            ? AccentCyan
            : rank switch
            {
                1 => AccentGold,
                2 => AccentSilver,
                3 => AccentBronze,
                _ => new Color(0f, 0f, 0f, 0f),
            };

        _rankBadge.ThemeTypeVariation = rank switch
        {
            1 => "RankBadgeGold",
            2 => "RankBadgeSilver",
            3 => "RankBadgeBronze",
            _ => "RankBadgeNormal",
        };

        _rankLabel.Text = rank.ToString("00");
        _rankLabel.ThemeTypeVariation = rank switch
        {
            1 => "Rank1Label",
            2 => "Rank2Label",
            3 => "Rank3Label",
            _ => "RankLabel",
        };

        string name = string.IsNullOrEmpty(data.Name)
            ? Localization.Format("score.playerFallback", data.ClientId)
            : data.Name;
        _nameLabel.Text = name;
        _nameLabel.TooltipText = name;

        _botBadge.Visible = data.IsBot;
        _localBadge.Visible = isLocalPlayer;
        _localBadgeLabel.Text = Localization.Get("lobby.roleYou");

        _killsLabel.Text = data.Kills.ToString();
        _deathsLabel.Text = data.Deaths.ToString();
        _survivalsLabel.Text = data.Survivals.ToString();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_accentColor.A <= 0.001f || Size.Y <= 20f) return;
        DrawRect(new Rect2(0f, 10f, 3f, Size.Y - 20f), _accentColor);
    }
}
