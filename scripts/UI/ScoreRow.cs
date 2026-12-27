using Godot;

namespace TankTrouble;

/// <summary>
/// 计分板的一行，场景定义在 scenes/ui/ScoreRow.tscn。
/// 列宽与表头保持一致，前三名和本机玩家通过主题变体高亮。
/// </summary>
public partial class ScoreRow : PanelContainer
{
    private Label _rankLabel;
    private Label _nameLabel;
    private Label _killsLabel;
    private Label _deathsLabel;
    private Label _survivalsLabel;

    public override void _Ready()
    {
        _rankLabel = GetNode<Label>("%RankLabel");
        _nameLabel = GetNode<Label>("%NameLabel");
        _killsLabel = GetNode<Label>("%KillsLabel");
        _deathsLabel = GetNode<Label>("%DeathsLabel");
        _survivalsLabel = GetNode<Label>("%SurvivalsLabel");
    }

    public void Bind(PlayerData data, int rank, bool isLocalPlayer)
    {
        ThemeTypeVariation = isLocalPlayer ? "RowPanelLocal" : "RowPanel";

        _rankLabel.Text = rank.ToString();
        _rankLabel.ThemeTypeVariation = rank switch
        {
            1 => "Rank1Label",
            2 => "Rank2Label",
            3 => "Rank3Label",
            _ => "RankLabel",
        };

        _nameLabel.Text = string.IsNullOrEmpty(data.Name)
            ? Localization.Format("score.playerFallback", data.ClientId)
            : data.Name;
        _killsLabel.Text = data.Kills.ToString();
        _deathsLabel.Text = data.Deaths.ToString();
        _survivalsLabel.Text = data.Survivals.ToString();
    }
}
