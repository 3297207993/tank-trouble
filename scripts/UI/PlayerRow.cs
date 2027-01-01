using System;
using Godot;

namespace TankTrouble;

/// <summary>
/// 大厅玩家列表的一行，场景定义在 scenes/ui/PlayerRow.tscn。
/// 负责展示身份头像、名字、角色徽章、编号和踢出按钮。
/// </summary>
public partial class PlayerRow : PanelContainer
{
    private static readonly Color AccentGold = new(0.95f, 0.71f, 0.27f, 0.95f);
    private static readonly Color AccentCyan = new(0.38f, 0.78f, 0.85f, 0.95f);
    private static readonly Color AccentBot = new(0.52f, 0.66f, 0.86f, 0.65f);
    private static readonly Color AccentMember = new(0.75f, 0.82f, 0.92f, 0.22f);

    public event Action<ulong> KickRequested;

    private PanelContainer _avatarPanel;
    private TextureRect _hostIcon;
    private TextureRect _botIcon;
    private TextureRect _userIcon;
    private Label _nameLabel;
    private PanelContainer _roleBadge;
    private Label _roleLabel;
    private Label _idLabel;
    private Button _kickButton;
    private Label _kickPlaceholder;
    private Control _actionSlot;
    private ulong _clientId;
    private Color _accentColor;

    public override void _Ready()
    {
        _avatarPanel = GetNode<PanelContainer>("%AvatarPanel");
        _hostIcon = GetNode<TextureRect>("%HostIcon");
        _botIcon = GetNode<TextureRect>("%BotIcon");
        _userIcon = GetNode<TextureRect>("%UserIcon");
        _nameLabel = GetNode<Label>("%NameLabel");
        _roleLabel = GetNode<Label>("%RoleLabel");
        _roleBadge = GetNode<PanelContainer>("%RoleBadge");
        _idLabel = GetNode<Label>("%IdLabel");
        _kickButton = GetNode<Button>("%Kick");
        _kickPlaceholder = GetNode<Label>("%KickPlaceholder");
        _actionSlot = GetNode<Control>("RowMargin/Content/ActionSlot");
        _kickButton.Pressed += OnKickPressed;
    }

    public void Bind(PlayerData data, bool isServer, ulong localPlayerId)
    {
        _clientId = data.ClientId;
        bool isLocal = localPlayerId == data.ClientId;
        bool isHost = data.ClientId == 1;

        ThemeTypeVariation = isLocal
            ? "LobbyRowLocalPanel"
            : isHost
                ? "LobbyRowHostPanel"
                : "LobbyRowPanel";

        _accentColor = isLocal ? AccentCyan : isHost ? AccentGold : data.IsBot ? AccentBot : AccentMember;

        _hostIcon.Visible = isHost;
        _botIcon.Visible = !isHost && data.IsBot;
        _userIcon.Visible = !isHost && !data.IsBot;
        _avatarPanel.ThemeTypeVariation = isHost
            ? "AvatarHostPanel"
            : isLocal
                ? "AvatarLocalPanel"
                : data.IsBot
                    ? "AvatarBotPanel"
                    : "AvatarMemberPanel";

        string playerName = string.IsNullOrEmpty(data.Name) ? Localization.Get("lobby.bot") : data.Name;
        // 交给 Label 按可用宽度省略号截断，完整名字放在悬浮提示里。
        _nameLabel.Text = playerName;
        _nameLabel.TooltipText = playerName;

        string roleText;
        string rolePanelVariation;
        string roleLabelVariation;
        if (isHost)
        {
            roleText = Localization.Get("lobby.roleHost");
            rolePanelVariation = "LobbyRoleHostPanel";
            roleLabelVariation = "LobbyRoleHostLabel";
        }
        else if (isLocal)
        {
            roleText = Localization.Get("lobby.roleYou");
            rolePanelVariation = "LobbyRoleLocalPanel";
            roleLabelVariation = "LobbyRoleLocalLabel";
        }
        else if (data.IsBot)
        {
            roleText = "AI";
            rolePanelVariation = "LobbyRoleBotPanel";
            roleLabelVariation = "LobbyRoleBotLabel";
        }
        else
        {
            roleText = Localization.Get("lobby.member");
            rolePanelVariation = "LobbyRoleMemberPanel";
            roleLabelVariation = "LobbyRoleMemberLabel";
        }

        _roleLabel.Text = roleText;
        _roleBadge.ThemeTypeVariation = rolePanelVariation;
        _roleLabel.ThemeTypeVariation = roleLabelVariation;
        _roleBadge.Visible = true;

        _idLabel.Text = data.IsBot
            ? $"BOT · {((data.ClientId & 0xFFUL) + 1UL):00}"
            : $"ID · {data.ClientId:00}";

        _kickButton.Text = Localization.Get("lobby.kick");
        bool showKick = isServer && !isLocal;
        _kickButton.Visible = showKick;
        _kickButton.Disabled = !showKick;
        // 房主本人行显示短横线而不是一枚永远禁用的红按钮；客户端隐藏整列操作栏，让编号列靠右对齐。
        _kickPlaceholder.Visible = isServer && !showKick;
        _actionSlot.Visible = isServer;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Size.Y <= 20f) return;
        DrawRect(new Rect2(0f, 11f, 3f, Size.Y - 22f), _accentColor);
    }

    private void OnKickPressed()
    {
        KickRequested?.Invoke(_clientId);
    }
}
