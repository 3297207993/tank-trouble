using System;
using Godot;

namespace TankTrouble;

/// <summary>
/// 加入房间界面里“附近的房间”的一行，场景定义在 scenes/ui/RoomRow.tscn。
/// 点击时通过 Selected 事件把房间交给 JoinRoomView 回填表单。
/// </summary>
public partial class RoomRow : Button
{
    public event Action<DiscoveredRoom> Selected;

    private Label _roomName;
    private Label _hostName;
    private Label _playersLabel;
    private Label _stateLabel;
    private DiscoveredRoom _room;

    public override void _Ready()
    {
        _roomName = GetNode<Label>("%RoomName");
        _hostName = GetNode<Label>("%HostName");
        _playersLabel = GetNode<Label>("%PlayersLabel");
        _stateLabel = GetNode<Label>("%StateLabel");
        Pressed += OnPressed;
    }

    public void Bind(DiscoveredRoom room, bool english)
    {
        _room = room;
        bool inGame = room.Info.InGame;

        _roomName.Text = string.IsNullOrEmpty(room.Info.RoomName)
            ? Localization.Get("join.unnamedRoom")
            : room.Info.RoomName;
        _hostName.Text = string.IsNullOrEmpty(room.Info.HostName)
            ? Localization.Get("join.unknownHost")
            : room.Info.HostName;
        _hostName.CustomMinimumSize = new Vector2(english ? 130f : 140f, 0f);

        _playersLabel.Text = Localization.FormatCount("join.roomPlayers", room.Info.Players);
        _playersLabel.CustomMinimumSize = new Vector2(english ? 92f : 64f, 0f);

        _stateLabel.Text = Localization.Get(inGame ? "join.roomInGame" : "join.roomLobby");
        _stateLabel.CustomMinimumSize = new Vector2(english ? 84f : 64f, 0f);

        // 已经开局的房间压暗一些，大厅里的房间更显眼。
        Modulate = inGame ? new Color(1f, 1f, 1f, 0.55f) : Colors.White;
    }

    private void OnPressed()
    {
        if (_room != null) Selected?.Invoke(_room);
    }
}
