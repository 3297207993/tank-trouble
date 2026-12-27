using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 随机迷宫地图：生成、墙节点与子弹碰撞几何、坐标换算和相机取景。
/// 服务器调用 GenerateMap 生成并把地图数据同步给客户端；客户端用 BuildWallsFromMap 还原同样的墙。
/// </summary>
public partial class MapGenerator : Node2D
{
    public const float MapScale = 3.0f;

    private const string WallTexturePath = "res://assets/art/wall.png";

    public Vector2I MapSize { get; private set; } = new(100, 100);
    public Vector2 ScaledMapSize => new(MapSize.X * MapScale, MapSize.Y * MapScale);

    /// <summary>服务器生成后保留格子数据，电脑玩家用它做 A* 寻路，子弹也用它做墙体反射。</summary>
    public MapDataContainer CurrentMap { get; private set; }

    /// <summary>当前地图所有墙体的碰撞矩形，和视觉上的路障一一对应。</summary>
    public List<WallRect> WallRects { get; private set; } = new();

    /// <summary>所有路障节点的父节点，重置地图时整体清理。</summary>
    public Node2D MapContainer { get; private set; }

    /// <summary>地图生成用的随机数发生器，可在测试里固定种子复现。</summary>
    public RandomNumberGenerator Rng { get; } = new();

    private RectangleShape2D _wallShape;
    private Texture2D _wallTexture;

    public static float CellSize => MapScale;

    public override void _Ready()
    {
        if (MapContainer == null)
        {
            MapContainer = new Node2D { Name = "MapContainer" };
            AddChild(MapContainer);
        }
    }

    /// <summary>测试专用：直接注入一张构造好的地图，并同步格子尺寸与墙体几何。</summary>
    public void SetMapForTests(MapDataContainer mapData)
    {
        if (mapData == null)
        {
            CurrentMap = null;
            MapSize = new Vector2I(100, 100);
            WallRects = new List<WallRect>();
            return;
        }
        CurrentMap = mapData;
        MapSize = mapData.Size;
        WallRects = WallGeometry.BuildWallRects(mapData, MapScale);
    }

    /// <summary>用一张地图替换当前地图数据（服务器生成后或客户端收到同步后调用），不创建节点。</summary>
    public void ApplyMap(MapDataContainer mapData)
    {
        CurrentMap = mapData;
        MapSize = mapData == null ? new Vector2I(100, 100) : mapData.Size;
        WallRects = WallGeometry.BuildWallRects(mapData, MapScale);
    }

    /// <summary>
    /// 生成一张新地图：随机 5..19 边长的封闭回廊迷宫，保证所有坦克出生格互相连通。
    /// 返回地图数据，并通过 tankCells 输出每辆坦克的出生格（顺序与传入的坦克数量一致）。
    /// </summary>
    public MapDataContainer GenerateMap(int tankCount, out List<Vector2I> tankCells, RandomNumberGenerator rng = null)
    {
        rng ??= Rng;

        int width = rng.RandiRange(5, 19);
        int height = rng.RandiRange(5, 19);
        // 人数多于最小 5×5 格子数时扩大地图，避免选不出不重复的出生点（原项目人数上限内不会触发）。
        while (width * height < tankCount && (width < 19 || height < 19))
        {
            if (width <= height && width < 19) width++;
            else if (height < 19) height++;
            else break;
        }

        MapSize = new Vector2I(width, height);
        var mapData = new MapDataContainer(width, height);

        tankCells = new List<Vector2I>(tankCount);
        for (int i = 0; i < tankCount; i++)
        {
            Vector2I pos;
            do
            {
                pos = new Vector2I(rng.RandiRange(0, width - 1), rng.RandiRange(0, height - 1));
            } while (tankCells.Contains(pos));
            tankCells.Add(pos);
        }

        // 先把所有边都设为墙，再不断随机去掉 10% 的墙，直到所有坦克出生格互通。
        mapData.ForEach(_ => true);
        int guard = 0;
        while (!AllTankCellsConnected(mapData, tankCells))
        {
            mapData.ForEach(oldValue => oldValue && rng.RandiRange(0, 99) < 10 ? false : oldValue);
            if (++guard > 5000)
            {
                // 理论上 10% 删墙一定会收敛；这里只做极端情况兜底，避免卡死主线程。
                mapData.ForEach(_ => false);
                break;
            }
        }

        // 让边缘全是路障。
        mapData.SealBorders();
        ApplyMap(mapData);
        return mapData;
    }

    private static bool AllTankCellsConnected(MapDataContainer mapData, List<Vector2I> tankCells)
    {
        // 只要确保 tankCells[0] 和其他位置互通，就说明所有位置互通。
        for (int i = 1; i < tankCells.Count; i++)
        {
            if (!mapData.IsConnected(tankCells[i], tankCells[0])) return false;
        }
        return true;
    }

    /// <summary>按 CurrentMap 与 WallRects 创建（或重建）所有路障节点。</summary>
    public void BuildWalls()
    {
        ClearWalls();
        if (MapContainer == null || CurrentMap == null) return;

        EnsureWallResources();
        if (_wallShape == null) return;

        int index = 0;
        foreach (WallRect rect in WallRects)
        {
            var body = new StaticBody2D
            {
                Name = $"Wall_{index++}",
                Position = rect.Center,
                Rotation = rect.IsHorizontal ? Mathf.Pi / 2f : 0f,
                CollisionLayer = 1,
                CollisionMask = 0,
            };

            var collision = new CollisionShape2D { Shape = _wallShape };
            body.AddChild(collision);

            if (_wallTexture != null)
            {
                // wall.png 是 168×768（PPU 200），对应世界尺寸 0.84×3.84；碰撞体仍是 0.2×3。
                var sprite = new Sprite2D
                {
                    Name = "Sprite",
                    Texture = _wallTexture,
                    Scale = new Vector2(1f / 200f, 1f / 200f),
                };
                body.AddChild(sprite);
            }

            MapContainer.AddChild(body);
        }
    }

    /// <summary>客户端收到同步地图后调用：保存地图数据并创建同样的路障。</summary>
    public void BuildWallsFromMap(MapDataContainer mapData)
    {
        ApplyMap(mapData);
        BuildWalls();
    }

    private void EnsureWallResources()
    {
        _wallShape ??= new RectangleShape2D { Size = new Vector2(WallGeometry.WallThickness, MapScale) };
        if (_wallTexture == null && ResourceLoader.Exists(WallTexturePath))
            _wallTexture = GD.Load<Texture2D>(WallTexturePath);
    }

    public void ClearWalls()
    {
        if (MapContainer == null) return;
        foreach (Node child in MapContainer.GetChildren())
        {
            MapContainer.RemoveChild(child);
            child.QueueFree();
        }
    }

    /// <summary>按地图尺寸调整正交相机：地图居中，长边贴满视口。</summary>
    public void FitCamera(Camera2D camera, Vector2 viewportSize)
    {
        if (camera == null) return;
        Vector2 scaled = ScaledMapSize;
        camera.Position = scaled / 2f;
        float zoom = Mathf.Min(viewportSize.X / scaled.X, viewportSize.Y / scaled.Y);
        camera.Zoom = new Vector2(zoom, zoom);
    }

    public Vector2I WorldToCell(Vector2 world)
    {
        return new Vector2I(
            Mathf.Clamp(Mathf.FloorToInt(world.X / MapScale), 0, Mathf.Max(0, MapSize.X - 1)),
            Mathf.Clamp(Mathf.FloorToInt(world.Y / MapScale), 0, Mathf.Max(0, MapSize.Y - 1)));
    }

    public Vector2 CellCenter(Vector2I cell)
    {
        return new Vector2((cell.X + 0.5f) * MapScale, (cell.Y + 0.5f) * MapScale);
    }
}
