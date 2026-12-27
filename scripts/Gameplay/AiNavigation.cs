using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>服务器端 A* 导航：直接使用 MapGenerator 生成的格子数据。</summary>
public class AiNavigation
{
    private struct Node
    {
        public Vector2I Cell;
        public float G;
        public float F;
    }

    private static readonly (Vector2I Delta, BlockDirection Dir)[] Directions =
    {
        (new Vector2I(0, -1), BlockDirection.Up),
        (new Vector2I(0, 1), BlockDirection.Down),
        (new Vector2I(-1, 0), BlockDirection.Left),
        (new Vector2I(1, 0), BlockDirection.Right),
    };

    private readonly MapGenerator _mapGenerator;
    private readonly List<Vector2> _path = new();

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
        MapDataContainer map = _mapGenerator.CurrentMap;
        if (map == null) return false;

        Vector2I start = _mapGenerator.WorldToCell(from);
        Vector2I goal = _mapGenerator.WorldToCell(to);
        if (start == goal) return true;

        int width = map.XCount;
        int height = map.YCount;
        int total = width * height;
        var gScore = new Dictionary<Vector2I, float>(total);
        var cameFrom = new Dictionary<Vector2I, Vector2I>(total);
        var closed = new HashSet<Vector2I>();
        var open = new List<Node>();

        gScore[start] = 0f;
        open.Add(new Node { Cell = start, G = 0f, F = Heuristic(start, goal) });
        Vector2I best = start;
        float bestH = Heuristic(start, goal);

        while (open.Count > 0)
        {
            int bestIndex = 0;
            for (int i = 1; i < open.Count; i++)
            {
                if (open[i].F < open[bestIndex].F) bestIndex = i;
            }
            Node current = open[bestIndex];
            open.RemoveAt(bestIndex);

            if (current.Cell == goal)
            {
                best = goal;
                bestH = 0f;
                break;
            }
            if (!closed.Add(current.Cell)) continue;

            float h = Heuristic(current.Cell, goal);
            if (h < bestH)
            {
                bestH = h;
                best = current.Cell;
            }

            foreach ((Vector2I delta, BlockDirection dir) in Directions)
            {
                Vector2I next = current.Cell + delta;
                if (next.X < 0 || next.X >= width || next.Y < 0 || next.Y >= height) continue;
                if (map.GetData(current.Cell, dir)) continue;
                if (closed.Contains(next)) continue;

                float tentative = current.G + 1f;
                if (gScore.TryGetValue(next, out float old) && tentative >= old) continue;

                gScore[next] = tentative;
                cameFrom[next] = current.Cell;
                open.Add(new Node { Cell = next, G = tentative, F = tentative + Heuristic(next, goal) });
            }
        }

        // 目标不可达时走到离目标最近的位置。
        var cells = new List<Vector2I>();
        Vector2I cursor = best;
        int guard = 0;
        while (cursor != start && guard++ < total)
        {
            cells.Add(cursor);
            if (!cameFrom.TryGetValue(cursor, out cursor)) break;
        }
        cells.Reverse();
        foreach (Vector2I cell in cells) _path.Add(_mapGenerator.CellCenter(cell));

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

    private static float Heuristic(Vector2I a, Vector2I b)
    {
        return Mathf.Abs(a.X - b.X) + Mathf.Abs(a.Y - b.Y);
    }
}
