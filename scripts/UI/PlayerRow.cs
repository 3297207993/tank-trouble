using System;
using Godot;

namespace TankTrouble;

/// <summary>
/// 大厅玩家列表的一行，场景定义在 scenes/ui/PlayerRow.tscn。
/// 负责展示名字、身份标签、ID / 电脑标记和踢出按钮。
/// </summary>
public partial class PlayerRow : PanelContainer
{
    public event Action<ulong> KickRequested;

    private Label _nameLabel;
    private Label _roleLabel;
    private PanelContainer _roleBadge;
    private Label _idLabel;
    private Button _kickButton;
    private ulong _clientId;

    public override void _Ready()
    {
        _nameLabel = GetNode<Label>("%NameLabel");
        _roleLabel = GetNode<Label>("%RoleLabel");
        _roleBadge = GetNode<PanelContainer>("%RoleBadge");
        _idLabel = GetNode<Label>("%IdLabel");
        _kickButton = GetNode<Button>("%Kick");
        _kickButton.Pressed += OnKickPressed;
    }

    public void Bind(PlayerData data, bool isServer, ulong localPlayerId)
    {
        _clientId = data.ClientId;
        bool isLocal = localPlayerId == data.ClientId;
        bool isHost = data.ClientId == 1;

        ThemeTypeVariation = isLocal ? "RowPanelLocal" : "RowPanel";

        string playerName = string.IsNullOrEmpty(data.Name) ? Localization.Get("lobby.bot") : data.Name;
        // 昵称最长 64 字节；大厅里最多显示约 10 个字符，超出用省略号（完整名字放在悬浮提示里）。
        _nameLabel.Text = playerName.Length > 10 ? playerName.Substring(0, 9) + "…" : playerName;
        _nameLabel.TooltipText = playerName;

        string roleText = isHost
            ? Localization.Get("lobby.roleHost")
            : (isLocal ? Localization.Get("lobby.roleYou") : string.Empty);
        _roleLabel.Text = roleText;
        _roleBadge.Visible = roleText.Length > 0;

        _idLabel.Text = data.IsBot ? Localization.Get("lobby.bot") : "ID: " + data.ClientId;

        _kickButton.Text = Localization.Get("lobby.kick");
        _kickButton.Visible = isServer;
        _kickButton.Disabled = isLocal;
    }

    private void OnKickPressed()
    {
        KickRequested?.Invoke(_clientId);
    }
}
