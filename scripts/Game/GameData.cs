using Godot;

namespace TankTrouble;

/// <summary>玩家列表与战绩的一条记录（对应原项目 PlayerListManager.ClientData）。</summary>
public sealed class PlayerData
{
    public ulong ClientId;
    public string Name = string.Empty;
    public int Kills;
    public int Deaths;
    public int Survivals;
    public bool IsBot;

    public PlayerData Clone()
    {
        return new PlayerData
        {
            ClientId = ClientId,
            Name = Name,
            Kills = Kills,
            Deaths = Deaths,
            Survivals = Survivals,
            IsBot = IsBot,
        };
    }
}

/// <summary>开局时一辆坦克的出生信息：身份、名字、出生格。</summary>
public sealed class TankSpawnInfo
{
    public ulong PlayerId;
    public string Name = string.Empty;
    public bool IsBot;
    public Vector2I Cell;
}

/// <summary>中途加入时同步的一辆现有坦克的完整状态。</summary>
public sealed class TankStateInfo
{
    public ulong PlayerId;
    public string Name = string.Empty;
    public bool IsBot;
    public Vector2 Position;
    public float Rotation;
    public float TurretAngle;
    public int Ammo;
}

/// <summary>中途加入时同步的一颗现有子弹的完整状态。</summary>
public sealed class BulletStateInfo
{
    public int NetId;
    public ulong ShooterId;
    public Vector2 Position;
    public Vector2 Velocity;
}

/// <summary>中途加入时服务器发给客户端的完整快照。</summary>
public sealed class FullStateInfo
{
    public byte[] RosterPayload;
    public bool GameStarted;
    public int RoundId;
    public bool InRound;
    public byte[] MapPayload;
    public TankStateInfo[] Tanks = System.Array.Empty<TankStateInfo>();
    public BulletStateInfo[] Bullets = System.Array.Empty<BulletStateInfo>();
}
