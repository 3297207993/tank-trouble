using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 计分板：显示所有玩家的击杀 / 死亡 / 最终存活，按击杀从高到低排列。
/// 对应原项目 ScoreViewManager + ScoreView.uxml + ScoreItem.uxml。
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

    public bool IsOpen { get; private set; }

    public void Init(GameController game)
    {
        _game = game;
        Name = "Scoreboard";
        Theme = UiKit.CreateTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        BuildUi();
        Visible = false;
        _game.RosterChanged += OnRosterChanged;
    }

    public override void _ExitTree()
    {
        if (_game != null) _game.RosterChanged -= OnRosterChanged;
    }

    private void BuildUi()
    {
        var scrim = new ColorRect
        {
            Name = "Scrim",
            Color = new Color(4f / 255f, 8f / 255f, 14f / 255f, 0.70f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        AddChild(scrim);
        UiKit.Fill(scrim);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(center);
        UiKit.Fill(center);

        var board = new PanelContainer
        {
            Name = "Board",
            CustomMinimumSize = new Vector2(780f, 0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
        };
        board.AddThemeStyleboxOverride("panel", UiKit.Box(UiKit.CardDark, 18, new Color(1f, 1f, 1f, 0.10f), 1, 30, 28, 30, 22));
        center.AddChild(UiKit.Margin(board, 24, 24, 24, 24));

        var body = UiKit.VBox(0);
        board.AddChild(body);

        _title = UiKit.Label("", 44, UiKit.Text);
        body.AddChild(_title);

        _subtitle = UiKit.Label("", 19, UiKit.TextMuted);
        _subtitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(UiKit.Margin(_subtitle, 0, 2, 0, 18));

        // ---- 表头：列宽和行共用同一组数值保证对齐 ----
        var head = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var headStyle = UiKit.Box(Colors.Transparent, 0, new Color(1f, 1f, 1f, 0.10f), 0, 16, 0, 16, 8);
        headStyle.BorderWidthBottom = 1;
        head.AddThemeStyleboxOverride("panel", headStyle);
        var headRow = UiKit.HBox(0);
        _headRank = MakeHeadCell("", 80f, HorizontalAlignment.Center, expand: false);
        _headPlayer = MakeHeadCell("", 0f, HorizontalAlignment.Left, expand: true);
        _headKills = MakeHeadCell("", 92f, HorizontalAlignment.Right, expand: false);
        _headDeaths = MakeHeadCell("", 92f, HorizontalAlignment.Right, expand: false);
        _headSurvivals = MakeHeadCell("", 92f, HorizontalAlignment.Right, expand: false);
        headRow.AddChild(_headRank);
        headRow.AddChild(_headPlayer);
        headRow.AddChild(_headKills);
        headRow.AddChild(_headDeaths);
        headRow.AddChild(_headSurvivals);
        head.AddChild(headRow);
        body.AddChild(UiKit.Margin(head, 0, 0, 0, 8));

        // ---- 排名列表 ----
        _listBox = UiKit.VBox(6);
        _listScroll = new ScrollContainer
        {
            Name = "List",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            CustomMinimumSize = new Vector2(0f, 120f),
        };
        _listScroll.AddChild(_listBox);
        body.AddChild(_listScroll);

        _closeButton = UiKit.Button("", UiKit.ButtonKind.Ghost, 26, 160, 46);
        _closeButton.Name = "Close";
        _closeButton.Pressed += () => _game.ShowScoreboard(false);
        var closeCenter = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        closeCenter.AddChild(_closeButton);
        body.AddChild(UiKit.Margin(closeCenter, 0, 16, 0, 0));
    }

    private static Label MakeHeadCell(string text, float width, HorizontalAlignment align, bool expand)
    {
        Label label = UiKit.Label(text, 20, UiKit.TextFaint, align);
        if (expand) label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        else label.CustomMinimumSize = new Vector2(width, 0f);
        return label;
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
            _listBox.AddChild(BuildRow(ranking[i], i + 1));

        _listScroll.CustomMinimumSize = new Vector2(0f, Mathf.Clamp(ranking.Count * 66f - 6f, 120f, 300f));
    }

    private Control BuildRow(PlayerData data, int rank)
    {
        bool isLocal = _game.IsLocalPlayer(data.ClientId);

        var row = new PanelContainer
        {
            Name = "ScoreRow",
            CustomMinimumSize = new Vector2(0f, 60f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        row.AddThemeStyleboxOverride("panel", UiKit.Box(isLocal ? UiKit.AmberMed : UiKit.White005, 10, null, 0, 16, 0));

        var content = UiKit.HBox(0);
        row.AddChild(content);

        // 名次：前三名分别用琥珀 / 银 / 铜色，其余为半透明暖白。
        Color rankColor = rank switch
        {
            1 => UiKit.Amber,
            2 => UiKit.Silver,
            3 => UiKit.Bronze,
            _ => UiKit.TextMuted,
        };
        Label rankLabel = UiKit.Label(rank.ToString(), 30, rankColor, HorizontalAlignment.Center);
        rankLabel.CustomMinimumSize = new Vector2(80f, 0f);
        content.AddChild(rankLabel);

        string playerName = string.IsNullOrEmpty(data.Name)
            ? Localization.Format("score.playerFallback", data.ClientId)
            : data.Name;
        Label nameLabel = UiKit.Label(playerName, 30, new Color(235f / 255f, 235f / 255f, 235f / 255f));
        nameLabel.ClipText = true;
        nameLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        nameLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        content.AddChild(nameLabel);

        content.AddChild(MakeStat(data.Kills.ToString(), UiKit.Amber));
        content.AddChild(MakeStat(data.Deaths.ToString(), UiKit.TextMuted));
        content.AddChild(MakeStat(data.Survivals.ToString(), UiKit.Green));
        return row;
    }

    private static Label MakeStat(string text, Color color)
    {
        Label label = UiKit.Label(text, 28, color, HorizontalAlignment.Right);
        label.CustomMinimumSize = new Vector2(92f, 0f);
        return label;
    }
}
