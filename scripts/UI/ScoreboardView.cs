using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 计分板：界面布局定义在 scenes/ui/Scoreboard.tscn，计分行来自 scenes/ui/ScoreRow.tscn。
/// 按击杀降序、存活降序、死亡升序、玩家 id 升序排列。
/// </summary>
public partial class ScoreboardView : Control
{
    private GameController _game;
    private Label _title;
    private Label _subtitle;
    private Label _headRank;
    private Label _headPlayer;
    private Label _headKills;
    private Label _headDeaths;
    private Label _headSurvivals;
    private ScrollContainer _listScroll;
    private VBoxContainer _listBox;
    private Button _closeButton;
    private PackedScene _scoreRowScene;

    public bool IsOpen { get; private set; }

    public override void _Ready()
    {
        _title = GetNode<Label>("%Title");
        _subtitle = GetNode<Label>("%Subtitle");
        _headRank = GetNode<Label>("%HeadRank");
        _headPlayer = GetNode<Label>("%HeadPlayer");
        _headKills = GetNode<Label>("%HeadKills");
        _headDeaths = GetNode<Label>("%HeadDeaths");
        _headSurvivals = GetNode<Label>("%HeadSurvivals");
        _listScroll = GetNode<ScrollContainer>("%ListScroll");
        _listBox = GetNode<VBoxContainer>("%ListBox");
        _closeButton = GetNode<Button>("%Close");
        _scoreRowScene = GD.Load<PackedScene>("res://scenes/ui/ScoreRow.tscn");

        _closeButton.Pressed += () => _game?.ShowScoreboard(false);
        Visible = false;
    }

    public void Init(GameController game)
    {
        _game = game;
        _game.RosterChanged += OnRosterChanged;
    }

    public override void _ExitTree()
    {
        if (_game != null) _game.RosterChanged -= OnRosterChanged;
    }

    public void ShowBoard(bool show)
    {
        IsOpen = show;
        Visible = show;
        if (show) RefreshRanking();
    }

    private void OnRosterChanged()
    {
        RefreshRanking();
    }

    public void RefreshRanking()
    {
        if (_game == null || _listBox == null) return;

        _title.Text = Localization.Get("score.title");
        _subtitle.Text = Localization.Get("score.subtitle");
        _headRank.Text = Localization.Get("score.rank");
        _headPlayer.Text = Localization.Get("score.player");
        _headKills.Text = Localization.Get("score.kills");
        _headDeaths.Text = Localization.Get("score.deaths");
        _headSurvivals.Text = Localization.Get("score.survivals");
        _closeButton.Text = Localization.Get("score.close");

        var ranking = new List<PlayerData>(_game.Roster);
        ranking.Sort((a, b) =>
        {
            // 先比击杀，再比最终存活，死亡少的靠前，最后按 clientId 稳定排序。
            int byKills = b.Kills.CompareTo(a.Kills);
            if (byKills != 0) return byKills;
            int bySurvivals = b.Survivals.CompareTo(a.Survivals);
            if (bySurvivals != 0) return bySurvivals;
            int byDeaths = a.Deaths.CompareTo(b.Deaths);
            return byDeaths != 0 ? byDeaths : a.ClientId.CompareTo(b.ClientId);
        });

        foreach (Node child in _listBox.GetChildren())
        {
            _listBox.RemoveChild(child);
            child.QueueFree();
        }

        for (int i = 0; i < ranking.Count; i++)
        {
            var row = _scoreRowScene.Instantiate<ScoreRow>();
            _listBox.AddChild(row);
            row.Bind(ranking[i], i + 1, _game.IsLocalPlayer(ranking[i].ClientId));
        }

        _listScroll.CustomMinimumSize = new Vector2(0f, Mathf.Clamp(ranking.Count * 66f - 6f, 120f, 300f));
    }
}
