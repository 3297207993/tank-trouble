using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 服务器端导航：使用 Godot 内置 AStar2D，按 MapGenerator 的格子数据构建格子图。
/// 格子之间存在墙就不连接；路径平滑（传 clear 回调）和路点消费仍由这里处理。
/// </summary>
public class AiNavigation
{
    private readonly MapGenerator _mapGenerator;
    private readonly List<Vector2> _path = new();

    private AStar2D _graph;
    private MapDataContainer _graphMap;
    private int _graphWidth;
    private int _graphHeight;

    public AiNavigation(MapGenerator mapGenerator)
    {
        _mapGenerator = mapGenerator;
    }

    public bool HasPath => _path.Count > 0;
    public IReadOnlyList<Vector2> Points => _path;

    public void Clear() => _path.Clear();

    public Vector2 CurrentWaypoint(Vector2 position, float reachDistance)
    {
        while (_path.Count > 0 && position.DistanceTo(_path[0]) <= reachDistance)
            _path.RemoveAt(0);
        return _path.Count > 0 ? _path[0] : position;
    }

    /// <summary>
    /// 重新寻路。clear 用来把折线拉直，传 null 则保留原始格子路径。
    /// </summary>
    public bool Repath(Vector2 from, Vector2 to, Func<Vector2, Vector2, bool> clear = null)
    {
        _path.Clear();
        MapDataContainer map = _mapGenerator?.CurrentMap;
        if (map == null) return false;

        Vector2I start = _mapGenerator.WorldToCell(from);
        Vector2I goal = _mapGenerator.WorldToCell(to);
        if (start == goal) return true;

        EnsureGraph(map);
        long startId = CellId(start, map.XCount);
        long goalId = CellId(goal, map.XCount);
        if (_graph == null || !_graph.HasPoint(startId) || !_graph.HasPoint(goalId)) return false;

        // allow_partial_path = true：目标被墙封死时走到离目标最近的可达格子，与原逻辑一致。
        Vector2[] points = _graph.GetPointPath(startId, goalId, true);
        // AStar2D 返回的路径包含起点，这里跳过起点，保持外部“路点从下一格开始”的接口约定。
        for (int i = 1; i < points.Length; i++)
            _path.Add(points[i]);

        if (clear != null && _path.Count > 0)
        {
            for (int i = _path.Count - 1; i >= 0; i--)
            {
                if (!clear(from, _path[i])) continue;
                _path.RemoveRange(0, i);
                break;
            }
        }
        return _path.Count > 0;
    }

    private void EnsureGraph(MapDataContainer map)
    {
        if (_graph != null && ReferenceEquals(_graphMap, map)
            && _graphWidth == map.XCount && _graphHeight == map.YCount)
            return;

        _graphMap = map;
        _graphWidth = map.XCount;
        _graphHeight = map.YCount;
        _graph = new AStar2D();

        for (int y = 0; y < _graphHeight; y++)
        {
            for (int x = 0; x < _graphWidth; x++)
            {
                long id = CellId(x, y, _graphWidth);
                _graph.AddPoint(id, _mapGenerator.CellCenter(new Vector2I(x, y)));
            }
        }

        for (int y = 0; y < _graphHeight; y++)
        {
            for (int x = 0; x < _graphWidth; x++)
            {
                var cell = new Vector2I(x, y);
                long id = CellId(x, y, _graphWidth);
                if (x + 1 < _graphWidth && !map.GetData(cell, BlockDirection.Right))
                    _graph.ConnectPoints(id, CellId(x + 1, y, _graphWidth));
                if (y + 1 < _graphHeight && !map.GetData(cell, BlockDirection.Down))
                    _graph.ConnectPoints(id, CellId(x, y + 1, _graphWidth));
            }
        }
    }

    private static long CellId(Vector2I cell, int width) => CellId(cell.X, cell.Y, width);

    private static long CellId(int x, int y, int width) => (long)y * width + x;
}
