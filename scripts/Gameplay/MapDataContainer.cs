using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>格子四个方向。Godot 的 y 轴向下：Up 是 y-1，Down 是 y+1。</summary>
public enum BlockDirection
{
    Up,
    Down,
    Left,
    Right,
}

/// <summary>
/// 地图格子数据：墙存在“边”上，相邻两格共享一堵墙时只存一份。
///
/// 坐标系（y 向下）：
///   data[2x]     ：第 x 条竖边（格子 (x-1,y) 和 (x,y) 之间），长度 yCount
///   data[2x + 1] ：第 x 条横边（格子 (x,y-1) 和 (x,y) 之间），长度 yCount + 1
///
///           data[2x]        data[2x+2]
///             │                │
///     ── data[2x+1][y] ────────┼──────   ← (x,y) 的上边
///             │      (x,y)     │
///     ── data[2x+1][y+1] ──────┼──────   ← (x,y) 的下边
///             │                │
/// </summary>
public class MapDataContainer
{
    private readonly bool[][] _data;

    public MapDataContainer(int xCount, int yCount)
    {
        if (xCount <= 0 || yCount <= 0) throw new ArgumentOutOfRangeException(nameof(xCount), "地图尺寸必须为正数");
        _data = new bool[xCount * 2 + 1][];
        for (int i = 0; i < xCount * 2 + 1; i++)
        {
            _data[i] = i % 2 == 0 ? new bool[yCount] : new bool[yCount + 1];
        }
    }

    public MapDataContainer(Vector2I size) : this(size.X, size.Y)
    {
    }

    public int DataCount => (XCount + 1) * YCount + XCount * (YCount + 1);

    public int XCount => (_data.Length - 1) / 2;

    public int YCount => _data[0].Length;

    public Vector2I Size => new(XCount, YCount);

    public int GetCount(bool value)
    {
        int count = 0;
        for (int i = 0; i < _data.Length; i++)
        {
            for (int j = 0; j < _data[i].Length; j++)
            {
                if (_data[i][j] == value) count++;
            }
        }
        return count;
    }

    public bool GetData(Vector2I pos, BlockDirection dir)
    {
        return dir switch
        {
            BlockDirection.Up => _data[pos.X * 2 + 1][pos.Y],
            BlockDirection.Down => _data[pos.X * 2 + 1][pos.Y + 1],
            BlockDirection.Left => _data[pos.X * 2][pos.Y],
            BlockDirection.Right => _data[pos.X * 2 + 2][pos.Y],
            _ => false,
        };
    }

    public void SetData(Vector2I pos, BlockDirection dir, bool value)
    {
        switch (dir)
        {
            case BlockDirection.Up:
                _data[pos.X * 2 + 1][pos.Y] = value;
                break;
            case BlockDirection.Down:
                _data[pos.X * 2 + 1][pos.Y + 1] = value;
                break;
            case BlockDirection.Left:
                _data[pos.X * 2][pos.Y] = value;
                break;
            case BlockDirection.Right:
                _data[pos.X * 2 + 2][pos.Y] = value;
                break;
        }
    }

    public bool IsConnected(Vector2I pos1, Vector2I pos2)
    {
        var grid = new bool[XCount][];
        for (int i = 0; i < XCount; i++) grid[i] = new bool[YCount];

        var queue = new Queue<Vector2I>();
        queue.Enqueue(pos1);
        grid[pos1.X][pos1.Y] = true;
        while (queue.Count > 0)
        {
            Vector2I cur = queue.Dequeue();
            if (cur == pos2) return true;

            // 上
            if (cur.Y - 1 >= 0 && !GetData(cur, BlockDirection.Up) && !grid[cur.X][cur.Y - 1])
            {
                grid[cur.X][cur.Y - 1] = true;
                queue.Enqueue(new Vector2I(cur.X, cur.Y - 1));
            }
            // 下
            if (cur.Y + 1 < YCount && !GetData(cur, BlockDirection.Down) && !grid[cur.X][cur.Y + 1])
            {
                grid[cur.X][cur.Y + 1] = true;
                queue.Enqueue(new Vector2I(cur.X, cur.Y + 1));
            }
            // 左
            if (cur.X - 1 >= 0 && !GetData(cur, BlockDirection.Left) && !grid[cur.X - 1][cur.Y])
            {
                grid[cur.X - 1][cur.Y] = true;
                queue.Enqueue(new Vector2I(cur.X - 1, cur.Y));
            }
            // 右
            if (cur.X + 1 < XCount && !GetData(cur, BlockDirection.Right) && !grid[cur.X + 1][cur.Y])
            {
                grid[cur.X + 1][cur.Y] = true;
                queue.Enqueue(new Vector2I(cur.X + 1, cur.Y));
            }
        }
        return false;
    }

    /// <summary>对每个槽位应用回调，并用返回值覆盖原值。</summary>
    public void ForEach(Func<bool, bool> callBack)
    {
        for (int i = 0; i < _data.Length; i++)
        {
            for (int j = 0; j < _data[i].Length; j++)
            {
                _data[i][j] = callBack(_data[i][j]);
            }
        }
    }

    /// <summary>地图四周全部设为墙，保证坦克不会跑出地图，子弹射线也总能打到墙。</summary>
    public void SealBorders()
    {
        for (int x = 0; x < XCount; x++)
        {
            SetData(new Vector2I(x, 0), BlockDirection.Up, true);
            SetData(new Vector2I(x, YCount - 1), BlockDirection.Down, true);
        }
        for (int y = 0; y < YCount; y++)
        {
            SetData(new Vector2I(0, y), BlockDirection.Left, true);
            SetData(new Vector2I(XCount - 1, y), BlockDirection.Right, true);
        }
    }

    /// <summary>按行访问底层边数组，供地图编码等工具使用。</summary>
    internal bool[] GetRow(int row) => _data[row];
}
