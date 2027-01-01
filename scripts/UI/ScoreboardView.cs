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
    private Label _liveLabel;
    private Label _roundLabel;
    private Label _leaderCaption;
    private Label _leaderName;
    private Label _leaderKills;
    private Label _headRank;
    private Label _headPlayer;
    private Label _headKills;
    private Label _headDeaths;
    private Label _headSurvivals;
    private Label _tabHint;
    private Label _closeHint;
    private ScrollContainer _listScroll;
    private VBoxContainer _listBox;
    private MarginContainer _headerFrameMargin;
    private Button _closeButton;
    private TacticalBackdrop _backdrop;
    private PackedScene _scoreRowScene;

    public bool IsOpen { get; private set; }

    public override void _Ready()
    {
        _title = GetNode<Label>("%Title");
        _subtitle = GetNode<Label>("%Subtitle");
        _liveLabel = GetNode<Label>("%LiveLabel");
        _roundLabel = GetNode<Label>("%RoundLabel");
        _leaderCaption = GetNode<Label>("%LeaderCaption");
        _leaderName = GetNode<Label>("%LeaderName");
        _leaderKills = GetNode<Label>("%LeaderKills");
        _headRank = GetNode<Label>("%HeadRank");
        _headPlayer = GetNode<Label>("%HeadPlayer");
        _headKills = GetNode<Label>("%HeadKills");
        _headDeaths = GetNode<Label>("%HeadDeaths");
        _headSurvivals = GetNode<Label>("%HeadSurvivals");
        _tabHint = GetNode<Label>("%TabHint");
        _closeHint = GetNode<Label>("%CloseHint");
        _listScroll = GetNode<ScrollContainer>("%ListScroll");
        _listBox = GetNode<VBoxContainer>("%ListBox");
        _headerFrameMargin = GetNode<MarginContainer>("%HeaderFrameMargin");
        _listScroll.Resized += SyncHeaderAlignment;
        _listBox.Resized += SyncHeaderAlignment;
        _listScroll.GetVScrollBar().VisibilityChanged += SyncHeaderAlignment;
        _closeButton = GetNode<Button>("%Close");
        _backdrop = GetNodeOrNull<TacticalBackdrop>("Backdrop");
        _scoreRowScene = GD.Load<PackedScene>("res://scenes/ui/ScoreRow.tscn");

        _backdrop?.SetDimmed(true);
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
        _liveLabel.Text = Localization.Get("score.liveSync");
        _leaderCaption.Text = Localization.Get("score.leaderTag");
        _headRank.Text = Localization.Get("score.rank");
        _headPlayer.Text = Localization.Get("score.player");
        _headKills.Text = Localization.Get("score.kills");
        _headDeaths.Text = Localization.Get("score.deaths");
        _headSurvivals.Text = Localization.Get("score.survivals");
        _closeButton.Text = Localization.Get("score.close");
        _tabHint.Text = Localization.Get("score.tabHint");
        _closeHint.Text = Localization.Get("score.escHint");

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

        _roundLabel.Text = Localization.Format("score.round", Mathf.Max(1, _game.RoundId));
        if (ranking.Count > 0)
        {
            PlayerData leader = ranking[0];
            _leaderName.Text = DisplayName(leader);
            _leaderName.TooltipText = _leaderName.Text;
            _leaderKills.Text = Localization.Format("score.leaderKills", leader.Kills);
        }
        else
        {
            _leaderName.Text = "—";
            _leaderKills.Text = "0";
        }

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

        // 行高 58 + 间距 6；最多露出约 4.3 行，其余在列表内部滚动。
        _listScroll.CustomMinimumSize = new Vector2(0f, Mathf.Clamp(ranking.Count * 64f - 6f, 58f, 278f));
        SyncHeaderAlignment();
        Callable.From(SyncHeaderAlignment).CallDeferred();
    }

    /// <summary>让表头与 ScrollContainer 内的列表拥有完全一致的左右边界（含内边距与滚动条占位）。</summary>
    private void SyncHeaderAlignment()
    {
        if (_headerFrameMargin == null || _listBox == null || !IsInsideTree()) return;
        Rect2 headerOuter = _headerFrameMargin.GetGlobalRect();
        Rect2 listRect = _listBox.GetGlobalRect();
        if (headerOuter.Size.X < 10f || listRect.Size.X < 10f) return;

        int leftMargin = Mathf.Max(0, Mathf.RoundToInt(listRect.Position.X - headerOuter.Position.X));
        int rightMargin = Mathf.Max(0, Mathf.RoundToInt(headerOuter.End.X - listRect.End.X));
        _headerFrameMargin.AddThemeConstantOverride("margin_left", leftMargin);
        _headerFrameMargin.AddThemeConstantOverride("margin_right", rightMargin);
    }

    private static string DisplayName(PlayerData data)
    {
        return string.IsNullOrEmpty(data.Name)
            ? Localization.Format("score.playerFallback", data.ClientId)
            : data.Name;
    }
}
