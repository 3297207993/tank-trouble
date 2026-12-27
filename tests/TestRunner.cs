using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Godot;

namespace TankTrouble;

/// <summary>
/// 无头自动化测试：对应原项目 Assets/Tests 下的 EditMode / PlayMode 用例。
/// 运行方式：Godot --headless --path . res://tests/TestRunner.tscn
/// 退出码 0 表示全部通过。
/// </summary>
public partial class TestRunner : Node
{
    private const string TestSettingsPath = "user://settings.test.cfg";

    private int _passed;
    private int _failed;
    private int _skipped;
    private readonly List<string> _failures = new();
    private readonly StringBuilder _output = new();

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;

        // 用独立设置文件跑测试，避免改动玩家真实设置。
        if (FileAccess.FileExists(TestSettingsPath)) DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(TestSettingsPath));
        SettingsStore.UsePath(TestSettingsPath);
        ReloadSettingsStatics();

        Run("TimeGate", TestTimeGate);
        Run("Timed<T>", TestTimed);
        Run("MathUtil", TestMathUtil);

        Run("MapDataContainer", TestMapDataContainer);
        Run("MapCodec", TestMapCodec);
        Run("WallGeometry", TestWallGeometry);
        Run("MapGenerator 坐标", TestMapGeneratorCoordinates);
        Run("MapGenerator 生成", TestMapGeneratorGenerate);
        Run("AiNavigation", TestAiNavigation);
        Run("AI 提前量解算", TestSolveIntercept);

        Run("DiscoveryProtocol", TestDiscoveryProtocol);
        Run("ServerAddress", TestServerAddress);
        Run("GamePayloadCodec", TestGamePayloadCodec);

        Run("InputBindings", TestInputBindings);
        Run("SoundSettings", TestSoundSettings);
        Run("DisplaySettings", TestDisplaySettings);

        Run("TankController 基础", TestTankControllerBasics);
        Run("TankNameTag", TestTankNameTag);
        Run("子弹初速度与弹道", TestBulletLaunchAndBallistics);

        await RunAsync("SelfDestroy", TestSelfDestroyAsync);

        // 清理测试设置文件。
        SettingsStore.UsePath("user://settings.cfg");
        if (FileAccess.FileExists(TestSettingsPath)) DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(TestSettingsPath));

        WriteLine(string.Empty);
        WriteLine($"===== TEST SUMMARY: {_passed} passed, {_failed} failed, {_skipped} skipped =====");
        foreach (string failure in _failures) WriteLine("  FAILED: " + failure);
        Console.Out.Write(_output.ToString());
        Console.Out.Flush();
        GetTree().Quit(_failed > 0 ? 1 : 0);
    }

    private static void ReloadSettingsStatics()
    {
        InputBindings.ReloadFromStorage();
        SoundSettings.ReloadFromStorage();
        DisplaySettings.ReloadFromStorage();
        Localization.ReloadFromStorage();
    }

    // ======================== 测试框架 ========================

    private void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            WriteLine($"[PASS] {name}");
        }
        catch (SkipException e)
        {
            _skipped++;
            WriteLine($"[SKIP] {name}: {e.Message}");
        }
        catch (Exception e)
        {
            _failed++;
            _failures.Add($"{name}: {e.Message}");
            WriteLine($"[FAIL] {name}: {e.Message}");
        }
    }

    private async Task RunAsync(string name, Func<Task> test)
    {
        try
        {
            await test();
            _passed++;
            WriteLine($"[PASS] {name}");
        }
        catch (SkipException e)
        {
            _skipped++;
            WriteLine($"[SKIP] {name}: {e.Message}");
        }
        catch (Exception e)
        {
            _failed++;
            _failures.Add($"{name}: {e.Message}");
            WriteLine($"[FAIL] {name}: {e.Message}");
        }
    }

    private void WriteLine(string line) => _output.AppendLine(line);

    private sealed class SkipException : Exception
    {
        public SkipException(string message) : base(message) { }
    }

    private static void True(bool condition, string message = "")
    {
        if (!condition) throw new Exception("expected true. " + message);
    }

    private static void False(bool condition, string message = "")
    {
        if (condition) throw new Exception("expected false. " + message);
    }

    private static void Eq<T>(T expected, T actual, string message = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"expected <{expected}> but was <{actual}>. {message}");
    }

    private static void Near(float expected, float actual, float epsilon = 1e-4f, string message = "")
    {
        if (Mathf.Abs(expected - actual) > epsilon)
            throw new Exception($"expected {expected} ± {epsilon} but was {actual}. {message}");
    }

    private static void Near(Vector2 expected, Vector2 actual, float epsilon = 1e-3f, string message = "")
    {
        if (expected.DistanceTo(actual) > epsilon)
            throw new Exception($"expected {expected} ± {epsilon} but was {actual}. {message}");
    }

    private static void Skip(string message) => throw new SkipException(message);

    private void TestMathUtil()
    {
        Vector2 forward = Vector2.Up; // Godot 场景里坦克朝向本地 -Y
        Near(Mathf.Pi * 0.5f, MathUtil.SignedAngle(forward, Vector2.Right), 0.0001f, "向右转应为正（顺时针）");
        Near(-Mathf.Pi * 0.5f, MathUtil.SignedAngle(forward, Vector2.Left), 0.0001f, "向左转应为负（逆时针）");
        Near(Mathf.Pi * 0.25f, MathUtil.SignedAngle(forward, new Vector2(1f, -1f)), 0.0001f, "右前方 45 度");
        Near(-Mathf.Pi * 0.25f, MathUtil.SignedAngle(forward, new Vector2(-1f, -1f)), 0.0001f, "左前方 45 度");
        Near(0f, MathUtil.SignedAngle(forward, Vector2.Zero), 0.0001f, "零向量返回 0");
    }

    // ======================== TimeGate / Timed ========================

    private void TestTimeGate()
    {
        var gate = new TimeGate();
        True(gate.IsDue(0f));
        False(gate.HasTimeLeft(0f));

        gate = new TimeGate();
        gate.Set(10f, 2f);
        False(gate.IsDue(11.99f));
        True(gate.HasTimeLeft(11.99f));
        True(gate.IsDue(12f));
        False(gate.HasTimeLeft(12f));

        gate = new TimeGate();
        gate.Set(5f);
        True(gate.IsDue(5f));

        gate = new TimeGate();
        gate.Set(10f, 100f);
        gate.Set(20f, 1f);
        True(gate.IsDue(21f));

        gate = new TimeGate();
        True(gate.TryPass(0f, 1f));
        False(gate.TryPass(0.5f, 1f));
        True(gate.TryPass(1f, 1f));
        False(gate.TryPass(1.5f, 1f));

        gate = new TimeGate();
        gate.Set(10f, 5f);
        False(gate.TryPass(11f, 100f));
        True(gate.TryPass(15f, 100f));
    }

    private void TestTimed()
    {
        var timed = new Timed<int>();
        False(timed.TryGet(0f, out int value));
        Eq(0, value);

        var text = new Timed<string>();
        text.Set(2f, 3f, "hello");
        True(text.TryGet(4.9f, out string s));
        Eq("hello", s);
        False(text.TryGet(5f, out s));
        Eq(null, s);

        timed = new Timed<int>();
        timed.Set(0f, 10f, 1);
        timed.Set(1f, 2f, 2);
        True(timed.TryGet(2.9f, out value));
        Eq(2, value);
        False(timed.TryGet(3f, out _));

        timed = new Timed<int>();
        True(timed.SetIfDue(0f, 5f, 1));
        False(timed.SetIfDue(1f, 5f, 2));
        True(timed.TryGet(1f, out value));
        Eq(1, value);
        True(timed.SetIfDue(5f, 5f, 3));
        True(timed.TryGet(5f, out value));
        Eq(3, value);

        timed = new Timed<int>();
        int calls = 0;
        True(timed.SetIfDue(0f, 5f, () => { calls++; return 7; }));
        False(timed.SetIfDue(1f, 5f, () => { calls++; return 8; }));
        Eq(1, calls);
        True(timed.TryGet(1f, out value));
        Eq(7, value);

        timed = new Timed<int>();
        timed.Set(0f, 100f, () => 1);
        timed.Set(0f, 100f, () => 2);
        True(timed.TryGet(0f, out value));
        Eq(2, value);
    }

    // ======================== MapDataContainer / MapCodec ========================

    private void TestMapDataContainer()
    {
        var map = new MapDataContainer(4, 3);
        Eq(4, map.XCount);
        Eq(3, map.YCount);
        Eq(new Vector2I(4, 3), map.Size);
        Eq(0, new MapDataContainer(5, 4).GetCount(true));

        map = new MapDataContainer(4, 4);
        var cell = new Vector2I(2, 2);
        foreach (BlockDirection direction in new[] { BlockDirection.Up, BlockDirection.Down, BlockDirection.Left, BlockDirection.Right })
        {
            map.SetData(cell, direction, true);
            True(map.GetData(cell, direction), $"{direction} 写入后应读到 true");
            map.SetData(cell, direction, false);
            False(map.GetData(cell, direction), $"{direction} 覆盖后应读到 false");
        }

        map = new MapDataContainer(3, 3);
        map.SetData(new Vector2I(1, 1), BlockDirection.Right, true);
        True(map.GetData(new Vector2I(2, 1), BlockDirection.Left), "右墙与右侧格子的左墙是同一堵");
        map.SetData(new Vector2I(1, 1), BlockDirection.Up, true);
        True(map.GetData(new Vector2I(1, 0), BlockDirection.Down), "上墙与上方格子的下墙是同一堵");

        map = new MapDataContainer(3, 3);
        map.SetData(new Vector2I(0, 0), BlockDirection.Left, true);
        map.SetData(new Vector2I(0, 0), BlockDirection.Down, true);
        map.SetData(new Vector2I(2, 2), BlockDirection.Right, true);
        map.SetData(new Vector2I(2, 2), BlockDirection.Up, true);
        True(map.GetData(new Vector2I(0, 0), BlockDirection.Left));
        True(map.GetData(new Vector2I(2, 2), BlockDirection.Up));

        map = new MapDataContainer(3, 2);
        map.SetData(new Vector2I(0, 0), BlockDirection.Right, true);
        map.SetData(new Vector2I(0, 0), BlockDirection.Up, true);
        map.SetData(new Vector2I(1, 1), BlockDirection.Left, true);
        map.SetData(new Vector2I(2, 0), BlockDirection.Down, true);
        Eq(4, map.GetCount(true));
        True(map.GetCount(false) > 0);

        map = new MapDataContainer(2, 2);
        map.ForEach(_ => true);
        Eq(0, map.GetCount(false));
        map.ForEach(_ => false);
        Eq(0, map.GetCount(true));

        map = new MapDataContainer(2, 2);
        map.SetData(new Vector2I(0, 0), BlockDirection.Right, true);
        int trueSeen = 0;
        map.ForEach(v => { if (v) trueSeen++; return v; });
        Eq(1, trueSeen);

        map = new MapDataContainer(4, 4);
        True(map.IsConnected(new Vector2I(0, 0), new Vector2I(3, 3)));
        True(map.IsConnected(new Vector2I(3, 3), new Vector2I(0, 0)));
        True(new MapDataContainer(3, 3).IsConnected(new Vector2I(1, 1), new Vector2I(1, 1)));

        map = new MapDataContainer(2, 2);
        map.SetData(new Vector2I(0, 0), BlockDirection.Right, true);
        True(map.IsConnected(new Vector2I(0, 0), new Vector2I(1, 0)), "墙可以绕过去");

        map = new MapDataContainer(3, 3);
        var sealedCell = new Vector2I(1, 1);
        map.SetData(sealedCell, BlockDirection.Up, true);
        map.SetData(sealedCell, BlockDirection.Down, true);
        map.SetData(sealedCell, BlockDirection.Left, true);
        map.SetData(sealedCell, BlockDirection.Right, true);
        False(map.IsConnected(sealedCell, new Vector2I(0, 0)));
        False(map.IsConnected(new Vector2I(0, 0), sealedCell));

        map = new MapDataContainer(3, 3);
        for (int y = 0; y < map.YCount; y++) map.SetData(new Vector2I(1, y), BlockDirection.Right, true);
        False(map.IsConnected(new Vector2I(0, 0), new Vector2I(2, 0)));
    }

    private void TestMapCodec()
    {
        var rng = new RandomNumberGenerator { Seed = 4242 };
        for (int round = 0; round < 10; round++)
        {
            var map = new MapDataContainer(rng.RandiRange(1, 19), rng.RandiRange(1, 19));
            map.ForEach(_ => rng.RandiRange(0, 2) == 0);
            MapDataContainer decoded = MapCodec.Decode(MapCodec.Encode(map));
            Eq(map.Size, decoded.Size);
            Eq(map.GetCount(true), decoded.GetCount(true));
            Eq(map.DataCount, decoded.DataCount);
            for (int x = 0; x < map.XCount; x++)
            {
                for (int y = 0; y < map.YCount; y++)
                {
                    var cell = new Vector2I(x, y);
                    foreach (BlockDirection dir in new[] { BlockDirection.Up, BlockDirection.Down, BlockDirection.Left, BlockDirection.Right })
                        Eq(map.GetData(cell, dir), decoded.GetData(cell, dir), $"cell {cell} {dir}");
                }
            }
        }
    }

    // ======================== 墙体几何 / 子弹反射 ========================

    private void TestWallGeometry()
    {
        var map = new MapDataContainer(2, 2);
        map.SealBorders();
        List<WallRect> rects = WallGeometry.BuildWallRects(map, 3f);
        // 2×2 封闭地图只有四周外墙：左右各 2 段竖墙（4 段），上下各 2 段横墙（4 段），内部没有墙。
        int vertical = rects.Count(r => !r.IsHorizontal);
        int horizontal = rects.Count(r => r.IsHorizontal);
        Eq(4, vertical);
        Eq(4, horizontal);
        Eq(8, rects.Count);

        // 右墙（x=6? 这里用 1×1 地图的右边界 x=3）反射：子弹从右墙左侧撞上去，水平速度反向。
        var one = new MapDataContainer(1, 1);
        one.SealBorders();
        List<WallRect> walls = WallGeometry.BuildWallRects(one, 3f);
        Vector2 pos = new(2.5f, 1.5f);
        Vector2 vel = new(6f, 0f);
        BulletBallistics.Step(ref pos, ref vel, 0.2f, walls);
        Near(new Vector2(-6f, 0f), vel, 0.001f, "水平速度应反向且大小不变");
        True(pos.X <= 3f - 0.1f - 0.15f + 0.001f, $"子弹不应嵌进墙里：x={pos.X}");

        // 45° 斜射到上墙（y=0? 这里取左上角内壁）：两个分量都应反向。
        pos = new Vector2(1.5f, 0.3f);
        vel = new Vector2(3f, -6f);
        for (int i = 0; i < 20; i++) BulletBallistics.Step(ref pos, ref vel, 1f / 60f, walls);
        True(pos.X >= 0.25f && pos.X <= 2.75f && pos.Y >= 0.25f && pos.Y <= 2.75f, $"子弹应留在封闭地图内 pos={pos}");
        Near(6.708f, vel.Length(), 0.05f, "完全弹性反射应保持速度大小");

        // 圆与旋转矩形（坦克碰撞体）相交判定。
        var tankTransform = new Transform2D(Mathf.Pi / 2f, new Vector2(5f, 5f));
        Vector2 half = new(0.65f, 0.75f);
        True(WallGeometry.CircleIntersectsOrientedRect(new Vector2(5f, 5.7f), 0.15f, tankTransform, half), "转到 90° 后长边在 x 方向，y+0.7 在范围内");
        False(WallGeometry.CircleIntersectsOrientedRect(new Vector2(5f, 6.2f), 0.15f, tankTransform, half), "y+1.2 在范围外");
        True(WallGeometry.CircleIntersectsOrientedRect(new Vector2(5.8f, 5f), 0.15f, tankTransform, half), "x+0.8 落在长边半宽 0.75+0.15 内");
        False(WallGeometry.CircleIntersectsOrientedRect(new Vector2(6.0f, 5.0f), 0.15f, tankTransform, half), "x+1.0 在范围外");
    }

    // ======================== MapGenerator ========================

    private void TestMapGeneratorCoordinates()
    {
        var generator = new MapGenerator();
        Eq(3f, MapGenerator.CellSize);
        Eq(new Vector2I(100, 100), generator.MapSize);
        Eq(new Vector2(300f, 300f), generator.ScaledMapSize);
        Eq(new Vector2(1.5f, 4.5f), generator.CellCenter(new Vector2I(0, 1)));
        Eq(new Vector2(7.5f, 10.5f), generator.CellCenter(new Vector2I(2, 3)));
        Eq(new Vector2I(0, 0), generator.WorldToCell(new Vector2(-5f, -5f)));
        Eq(new Vector2I(2, 3), generator.WorldToCell(new Vector2(7.4f, 10.9f)));
        Eq(new Vector2I(99, 99), generator.WorldToCell(new Vector2(999f, 999f)));
        for (int x = 0; x < 100; x += 7)
            for (int y = 0; y < 100; y += 7)
            {
                var cell = new Vector2I(x, y);
                Eq(cell, generator.WorldToCell(generator.CellCenter(cell)));
            }
        generator.Free();
    }

    private void TestMapGeneratorGenerate()
    {
        var generator = new MapGenerator();
        foreach (int tankCount in new[] { 1, 2, 3, 6, 16, 25 })
        {
            for (int seed = 1; seed <= 12; seed++)
            {
                var rng = new RandomNumberGenerator { Seed = (ulong)(seed * 7919 + tankCount) };
                MapDataContainer map = generator.GenerateMap(tankCount, out List<Vector2I> cells, rng);

                Eq(tankCount, cells.Count);
                True(map.XCount >= 5 && map.XCount <= 19, $"宽不在 5..19：{map.XCount}");
                True(map.YCount >= 5 && map.YCount <= 19, $"高不在 5..19：{map.YCount}");
                Eq(map.Size, generator.MapSize);
                Eq(cells.Count, cells.Distinct().Count(), "出生格不能重复");
                True(cells.All(c => c.X >= 0 && c.X < map.XCount && c.Y >= 0 && c.Y < map.YCount), "出生格必须在地图内");
                for (int i = 1; i < cells.Count; i++)
                    True(map.IsConnected(cells[i], cells[0]), "所有出生格必须互通");
                for (int x = 0; x < map.XCount; x++)
                {
                    True(map.GetData(new Vector2I(x, 0), BlockDirection.Up), "上边界必须封闭");
                    True(map.GetData(new Vector2I(x, map.YCount - 1), BlockDirection.Down), "下边界必须封闭");
                }
                for (int y = 0; y < map.YCount; y++)
                {
                    True(map.GetData(new Vector2I(0, y), BlockDirection.Left), "左边界必须封闭");
                    True(map.GetData(new Vector2I(map.XCount - 1, y), BlockDirection.Right), "右边界必须封闭");
                }
                True(generator.WallRects.Count >= 2 * (map.XCount + map.YCount), "墙体几何至少包含外边界");
            }
        }
        generator.Free();
    }

    // ======================== AiNavigation / AI 解算 ========================

    private void TestAiNavigation()
    {
        var created = new List<MapGenerator>();
        try
        {
            TestAiNavigationCore(created);
        }
        finally
        {
            foreach (MapGenerator g in created) g.Free();
        }
    }

    private void TestAiNavigationCore(List<MapGenerator> created)
    {
        MapGenerator MakeGenerator(MapDataContainer map)
        {
            var gen = new MapGenerator();
            gen.SetMapForTests(map);
            created.Add(gen);
            return gen;
        }

        var emptyGen = MakeGenerator(new MapDataContainer(2, 2));
        emptyGen.SetMapForTests(null);
        False(new AiNavigation(emptyGen).Repath(Vector2.Zero, new Vector2(6f, 6f)));
        Vector2 Center(MapGenerator gen, int x, int y) => gen.CellCenter(new Vector2I(x, y));

        // 直线走廊：每个格子中心按顺序入路径。
        var gen = MakeGenerator(new MapDataContainer(6, 1));
        var nav = new AiNavigation(gen);
        True(nav.Repath(Center(gen, 0, 0), Center(gen, 5, 0)));
        Eq(5, nav.Points.Count);
        for (int i = 0; i < nav.Points.Count; i++) Near(Center(gen, i + 1, 0), nav.Points[i]);

        // 同格：返回 true，不产生路径。
        gen = MakeGenerator(new MapDataContainer(4, 4));
        nav = new AiNavigation(gen);
        True(nav.Repath(Center(gen, 2, 2), Center(gen, 2, 2)));
        False(nav.HasPath);

        // 墙：绕路但不能穿墙。
        var map = new MapDataContainer(3, 3);
        map.SetData(new Vector2I(1, 1), BlockDirection.Right, true);
        gen = MakeGenerator(map);
        nav = new AiNavigation(gen);
        True(nav.Repath(Center(gen, 0, 1), Center(gen, 2, 1)));
        Near(Center(gen, 2, 1), nav.Points[nav.Points.Count - 1]);
        Vector2 previous = Center(gen, 0, 1);
        foreach (Vector2 point in nav.Points)
        {
            Vector2I a = gen.WorldToCell(previous);
            Vector2I b = gen.WorldToCell(point);
            bool crossedWall = (a == new Vector2I(1, 1) && b == new Vector2I(2, 1)) || (a == new Vector2I(2, 1) && b == new Vector2I(1, 1));
            False(crossedWall, "路径不应穿过 (1,1) 与 (2,1) 之间的墙");
            previous = point;
        }

        // 目标被四面封死：停在离目标最近的格子。
        map = new MapDataContainer(3, 3);
        var target = new Vector2I(2, 2);
        map.SetData(target, BlockDirection.Up, true);
        map.SetData(target, BlockDirection.Down, true);
        map.SetData(target, BlockDirection.Left, true);
        map.SetData(target, BlockDirection.Right, true);
        gen = MakeGenerator(map);
        nav = new AiNavigation(gen);
        True(nav.Repath(Center(gen, 0, 0), Center(gen, 2, 2)));
        Vector2I lastCell = gen.WorldToCell(nav.Points[nav.Points.Count - 1]);
        Eq(1, Mathf.Abs(lastCell.X - target.X) + Mathf.Abs(lastCell.Y - target.Y), "目标不可达时应停在离目标一格的位置");

        // clear 回调把路径拉直到一个可见点。
        gen = MakeGenerator(new MapDataContainer(6, 1));
        nav = new AiNavigation(gen);
        True(nav.Repath(Center(gen, 0, 0), Center(gen, 5, 0), (_, _) => true));
        Eq(1, nav.Points.Count);
        Near(Center(gen, 5, 0), nav.Points[0]);

        // CurrentWaypoint 逐个消费路点。
        nav = new AiNavigation(gen);
        nav.Repath(Center(gen, 0, 0), Center(gen, 5, 0));
        var points = new List<Vector2>(nav.Points);
        Vector2 waypoint = nav.CurrentWaypoint(points[0], 0.5f);
        Near(points[1], waypoint, 0.001f, "已经到达的路点应被丢弃");
        foreach (Vector2 point in points) waypoint = nav.CurrentWaypoint(point, 0.5f);
        Near(points[points.Count - 1], waypoint, 0.001f, "路径走完后返回当前位置");
        False(nav.HasPath);

        // Clear 清空路径。
        nav = new AiNavigation(MakeGenerator(new MapDataContainer(4, 1)));
        gen = MakeGenerator(new MapDataContainer(4, 1));
        nav = new AiNavigation(gen);
        nav.Repath(Center(gen, 0, 0), Center(gen, 3, 0));
        True(nav.HasPath);
        nav.Clear();
        False(nav.HasPath);
        Eq(0, nav.Points.Count);
    }

    private void TestSolveIntercept()
    {
        // 静止目标：t = 距离 / 弹速。
        True(AiTankController.SolveIntercept(Vector2.Zero, new Vector2(12f, 0f), Vector2.Zero, 6f, out Vector2 point, out float time));
        Near(2f, time, 0.001f);
        Near(new Vector2(12f, 0f), point, 0.001f);

        // 匀速移动目标：解出的 t 满足 |d + v t| = s t。
        Vector2 muzzle = new(1f, 1f);
        Vector2 d = new Vector2(10f, 0f) - muzzle;
        Vector2 v = new(0f, 3f);
        True(AiTankController.SolveIntercept(muzzle, new Vector2(10f, 0f), v, 6f, out point, out time));
        True(time > 0f);
        Near(6f * time, (d + v * time).Length(), 0.001f);

        // 没有弹速 / 追不上：返回 false。
        False(AiTankController.SolveIntercept(Vector2.Zero, new Vector2(5f, 0f), Vector2.Zero, 0f, out _, out _));
        False(AiTankController.SolveIntercept(Vector2.Zero, new Vector2(5f, 0f), new Vector2(10f, 0f), 6f, out _, out _));
    }

    // ======================== 发现协议 / 地址 / 报文 ========================

    private void TestDiscoveryProtocol()
    {
        DiscoveryProtocol.RoomInfo Sample(string roomName = "房主的房间", string hostName = "房主") => new()
        {
            RoomId = 0x1122334455667788UL,
            RoomName = roomName,
            HostName = hostName,
            GamePort = 7788,
            Players = 3,
            InGame = true,
        };

        byte[] data = DiscoveryProtocol.EncodeAnnounce(Sample());
        True(DiscoveryProtocol.TryDecode(data, out byte type, out DiscoveryProtocol.RoomInfo room));
        Eq(DiscoveryProtocol.TypeAnnounce, type);
        Eq(0x1122334455667788UL, room.RoomId);
        Eq("房主的房间", room.RoomName);
        Eq("房主", room.HostName);
        Eq((ushort)7788, room.GamePort);
        Eq((byte)3, room.Players);
        True(room.InGame);

        const string longName = "这是一个二十个汉字的玩家名字测试";
        True(Encoding.UTF8.GetByteCount(longName) > 32);
        data = DiscoveryProtocol.EncodeAnnounce(Sample(longName, longName));
        True(DiscoveryProtocol.TryDecode(data, out _, out room));
        Eq(longName, room.RoomName);
        Eq(longName, room.HostName);

        string twenty = new('坦', 20);
        Eq(60, Encoding.UTF8.GetByteCount(twenty));
        data = DiscoveryProtocol.EncodeAnnounce(Sample(twenty, twenty));
        True(DiscoveryProtocol.TryDecode(data, out _, out room));
        Eq(twenty, room.RoomName);
        Eq(twenty, room.HostName);

        string forty = new('你', 40);
        data = DiscoveryProtocol.EncodeAnnounce(Sample(forty, forty));
        True(DiscoveryProtocol.TryDecode(data, out _, out room));
        Eq(new string('你', 21), room.RoomName);
        Eq(new string('你', 21), room.HostName);
        True(Encoding.UTF8.GetByteCount(room.RoomName) <= DiscoveryProtocol.MaxNameBytes);

        data = DiscoveryProtocol.EncodeAnnounce(Sample(string.Empty, string.Empty));
        True(DiscoveryProtocol.TryDecode(data, out _, out room));
        Eq(string.Empty, room.RoomName);
        Eq(string.Empty, room.HostName);

        data = DiscoveryProtocol.EncodeProbe();
        True(DiscoveryProtocol.TryDecode(data, out type, out _));
        Eq(DiscoveryProtocol.TypeProbe, type);

        data = DiscoveryProtocol.EncodeProbe();
        data[0] = (byte)'X';
        False(DiscoveryProtocol.TryDecode(data, out _, out _));
        data = DiscoveryProtocol.EncodeProbe();
        data[4] = 99;
        False(DiscoveryProtocol.TryDecode(data, out _, out _));
        data = DiscoveryProtocol.EncodeProbe();
        data[5] = 99;
        False(DiscoveryProtocol.TryDecode(data, out _, out _));

        data = DiscoveryProtocol.EncodeAnnounce(Sample());
        for (int length = 0; length < data.Length; length++)
            False(DiscoveryProtocol.TryDecode(data, length, out _, out _), $"截断到 {length} 字节的公告包不应该被接受");

        byte[] truncated = DiscoveryProtocol.TruncateUtf8("你好", 4);
        Eq(3, truncated.Length);
        Eq("你", Encoding.UTF8.GetString(truncated));
        True(DiscoveryProtocol.NewRoomId() != 0);
        Eq(64, TextUtil.MaxNameBytes);
        Eq(new string('你', 21), TextUtil.ClampName(new string('你', 40)));
    }

    private void TestServerAddress()
    {
        True(ServerAddress.TryParse("192.168.1.10", out string host, out ushort? port, out _));
        Eq("192.168.1.10", host);
        True(port == null);

        True(ServerAddress.TryParse("example.com", out host, out port, out _));
        Eq("example.com", host);
        True(port == null);

        True(ServerAddress.TryParse("example.com:7788", out host, out port, out _));
        Eq("example.com", host);
        Eq((ushort)7788, port);

        True(ServerAddress.TryParse("http://example.com:7788/path", out host, out port, out _));
        Eq("example.com", host);
        Eq((ushort)7788, port);

        True(ServerAddress.TryParse("ws://example.com", out host, out port, out _));
        Eq("example.com", host);
        True(port == null);

        True(ServerAddress.TryParse("[::1]:7788", out host, out port, out _));
        Eq("::1", host);
        Eq((ushort)7788, port);

        False(ServerAddress.TryParse("", out _, out _, out string error));
        Eq(Localization.Get("address.required"), error);
        False(ServerAddress.TryParse("http://", out _, out _, out _));
        False(ServerAddress.TryParse("[::1", out _, out _, out error));
        Eq(Localization.Get("address.ipv6MissingBracket"), error);
        False(ServerAddress.TryParse("-bad.com", out _, out _, out _));
        False(ServerAddress.TryParse("bad host", out _, out _, out _));

        True(ServerAddress.TryParsePort("", out port, out _));
        True(port == null);
        True(ServerAddress.TryParsePort(" 65535 ", out port, out _));
        Eq((ushort)65535, port);
        False(ServerAddress.TryParsePort("0", out _, out _));
        False(ServerAddress.TryParsePort("65536", out _, out _));
        False(ServerAddress.TryParsePort("abc", out _, out error));
        Eq(Localization.Get("port.invalid"), error);
        Eq("127.0.0.1", ServerAddress.Resolve("127.0.0.1"));
    }

    private void TestGamePayloadCodec()
    {
        var roster = new List<PlayerData>
        {
            new() { ClientId = 1, Name = "房主", Kills = 3, Deaths = 2, Survivals = 1 },
            new() { ClientId = 2, Name = "阿强", Kills = 0, Deaths = 5, Survivals = 7 },
            new() { ClientId = (1UL << 63) + 3, Name = "电脑 1", Kills = 12, Deaths = 1, Survivals = 4, IsBot = true },
        };
        List<PlayerData> decodedRoster = GamePayloadCodec.DecodeRoster(GamePayloadCodec.EncodeRoster(roster));
        Eq(3, decodedRoster.Count);
        for (int i = 0; i < roster.Count; i++)
        {
            Eq(roster[i].ClientId, decodedRoster[i].ClientId);
            Eq(roster[i].Name, decodedRoster[i].Name);
            Eq(roster[i].Kills, decodedRoster[i].Kills);
            Eq(roster[i].Deaths, decodedRoster[i].Deaths);
            Eq(roster[i].Survivals, decodedRoster[i].Survivals);
            Eq(roster[i].IsBot, decodedRoster[i].IsBot);
        }

        var map = new MapDataContainer(5, 6);
        map.SealBorders();
        map.SetData(new Vector2I(2, 2), BlockDirection.Right, true);
        map.SetData(new Vector2I(2, 2), BlockDirection.Down, true);
        var spawns = new List<TankSpawnInfo>
        {
            new() { PlayerId = 1, Name = "房主", IsBot = false, Cell = new Vector2I(0, 0) },
            new() { PlayerId = (1UL << 63), Name = "电脑 1", IsBot = true, Cell = new Vector2I(4, 5) },
        };
        GamePayloadCodec.DecodeRoundStart(GamePayloadCodec.EncodeRoundStart(7, map, spawns), out int roundId, out MapDataContainer decodedMap, out List<TankSpawnInfo> decodedSpawns);
        Eq(7, roundId);
        True(MapCodec.Encode(map).SequenceEqual(MapCodec.Encode(decodedMap)));
        Eq(2, decodedSpawns.Count);
        Eq(1UL, decodedSpawns[0].PlayerId);
        Eq("电脑 1", decodedSpawns[1].Name);
        Eq(true, decodedSpawns[1].IsBot);
        Eq(new Vector2I(4, 5), decodedSpawns[1].Cell);

        var full = new FullStateInfo
        {
            RosterPayload = GamePayloadCodec.EncodeRoster(roster),
            GameStarted = true,
            RoundId = 9,
            InRound = true,
            MapPayload = MapCodec.Encode(map),
            Tanks = new[]
            {
                new TankStateInfo { PlayerId = 1, Name = "房主", IsBot = false, Position = new Vector2(1.5f, 1.5f), Rotation = 0.5f, TurretAngle = -1.25f, Ammo = 3 },
                new TankStateInfo { PlayerId = (1UL << 63), Name = "电脑 1", IsBot = true, Position = new Vector2(13.5f, 16.5f), Rotation = -0.25f, TurretAngle = 2.75f, Ammo = 5 },
            },
            Bullets = new[]
            {
                new BulletStateInfo { NetId = 4, ShooterId = 1, Position = new Vector2(3f, 4f), Velocity = new Vector2(0f, -6f) },
            },
        };
        FullStateInfo decodedFull = GamePayloadCodec.DecodeFullState(GamePayloadCodec.EncodeFullState(full));
        True(decodedFull.GameStarted);
        True(decodedFull.InRound);
        Eq(9, decodedFull.RoundId);
        Eq(roster.Count, GamePayloadCodec.DecodeRoster(decodedFull.RosterPayload).Count);
        Eq(2, decodedFull.Tanks.Length);
        Near(new Vector2(13.5f, 16.5f), decodedFull.Tanks[1].Position);
        Eq((1UL << 63), decodedFull.Tanks[1].PlayerId);
        Near(-1.25f, decodedFull.Tanks[0].TurretAngle);
        Eq(3, decodedFull.Tanks[0].Ammo);
        Eq(1, decodedFull.Bullets.Length);
        Eq(4, decodedFull.Bullets[0].NetId);
        Near(new Vector2(0f, -6f), decodedFull.Bullets[0].Velocity);

        var lobbyOnly = new FullStateInfo { RosterPayload = GamePayloadCodec.EncodeRoster(roster), GameStarted = false, RoundId = 0, InRound = false };
        FullStateInfo decodedLobby = GamePayloadCodec.DecodeFullState(GamePayloadCodec.EncodeFullState(lobbyOnly));
        False(decodedLobby.GameStarted);
        False(decodedLobby.InRound);
        Eq(3, GamePayloadCodec.DecodeRoster(decodedLobby.RosterPayload).Count);

        var snaps = new List<GamePayloadCodec.BulletSnapshot>
        {
            new() { NetId = 1, Position = new Vector2(1.25f, 2.5f), Velocity = new Vector2(3f, -5.196f) },
            new() { NetId = 2, Position = new Vector2(9f, 8f), Velocity = new Vector2(-6f, 0f) },
        };
        List<GamePayloadCodec.BulletSnapshot> decodedSnaps = GamePayloadCodec.DecodeBulletSnapshots(GamePayloadCodec.EncodeBulletSnapshots(snaps));
        Eq(2, decodedSnaps.Count);
        Eq(2, decodedSnaps[1].NetId);
        Near(new Vector2(-6f, 0f), decodedSnaps[1].Velocity);
        Eq(0, GamePayloadCodec.DecodeBulletSnapshots(Array.Empty<byte>()).Count);
    }

    // ======================== 设置 ========================

    private void TestInputBindings()
    {
        InputBindings.ResetToDefaults();
        Eq(BindKey.FromKey(Key.W), InputBindings.GetKey(GameAction.Forward));
        Eq(BindKey.FromKey(Key.S), InputBindings.GetKey(GameAction.Backward));
        Eq(BindKey.FromKey(Key.A), InputBindings.GetKey(GameAction.TurnLeft));
        Eq(BindKey.FromKey(Key.D), InputBindings.GetKey(GameAction.TurnRight));
        Eq(BindKey.FromKey(Key.Comma), InputBindings.GetKey(GameAction.TurretLeft));
        Eq(BindKey.FromKey(Key.Period), InputBindings.GetKey(GameAction.TurretRight));
        Eq(BindKey.FromKey(Key.Space), InputBindings.GetKey(GameAction.Fire));

        InputBindings.ResetToDefaults();
        InputBindings.SetKey(GameAction.TurnLeft, BindKey.FromKey(Key.Q));
        Eq(BindKey.FromKey(Key.Q), InputBindings.GetKey(GameAction.TurnLeft));
        Eq(BindKey.FromKey(Key.D), InputBindings.GetKey(GameAction.TurnRight));
        Eq(BindKey.FromKey(Key.W), InputBindings.GetKey(GameAction.Forward));

        InputBindings.ResetToDefaults();
        InputBindings.SetKey(GameAction.Forward, BindKey.FromKey(Key.S));
        Eq(BindKey.FromKey(Key.S), InputBindings.GetKey(GameAction.Forward));
        Eq(BindKey.FromKey(Key.W), InputBindings.GetKey(GameAction.Backward));

        InputBindings.ResetToDefaults();
        InputBindings.SetKey(GameAction.Fire, BindKey.FromKey(Key.Escape));
        Eq(BindKey.FromKey(Key.Space), InputBindings.GetKey(GameAction.Fire));
        InputBindings.SetKey(GameAction.Fire, BindKey.None);
        Eq(BindKey.FromKey(Key.Space), InputBindings.GetKey(GameAction.Fire));
        False(InputBindings.IsBindable(Key.Escape));
        False(InputBindings.IsBindable(Key.None));

        // 鼠标键也能绑定并持久化。
        InputBindings.SetKey(GameAction.Fire, BindKey.FromMouse(MouseButton.Left));
        Eq(BindKey.FromMouse(MouseButton.Left), InputBindings.GetKey(GameAction.Fire));
        InputBindings.ReloadFromStorage();
        Eq(BindKey.FromMouse(MouseButton.Left), InputBindings.GetKey(GameAction.Fire));
        False(BindKey.FromMouse(MouseButton.WheelUp).IsBindable);

        True(BindKey.TryParse("Key:Q", out BindKey parsed));
        Eq(BindKey.FromKey(Key.Q), parsed);
        True(BindKey.TryParse("Mouse:Right", out parsed));
        Eq(BindKey.FromMouse(MouseButton.Right), parsed);
        False(BindKey.TryParse("Key:Escape", out _));
        False(BindKey.TryParse("garbage", out _));

        InputBindings.ResetToDefaults();
        InputBindings.SetKey(GameAction.Forward, BindKey.FromKey(Key.I));
        InputBindings.SetKey(GameAction.Fire, BindKey.FromKey(Key.F));
        InputBindings.ResetToDefaults();
        foreach (GameAction action in InputBindings.Actions)
            Eq(InputBindings.GetDefaultKey(action), InputBindings.GetKey(action));
    }

    private void TestSoundSettings()
    {
        int saved = SoundSettings.VolumePercent;
        SoundSettings.ResetToDefaults();
        Eq(100, SoundSettings.VolumePercent);
        Near(1f, SoundSettings.Volume, 1e-4f);

        SoundSettings.SetVolumePercent(40);
        Eq(40, SoundSettings.VolumePercent);
        Near(0.4f, SoundSettings.Volume, 1e-4f);
        Near(Mathf.LinearToDb(0.4f), AudioServer.GetBusVolumeDb(0), 0.01f, "主音量应写入 Master 总线");

        SoundSettings.SetVolumePercent(150);
        Eq(100, SoundSettings.VolumePercent);
        Near(1f, SoundSettings.Volume, 1e-4f);
        SoundSettings.SetVolumePercent(-20);
        Eq(0, SoundSettings.VolumePercent);
        Near(0f, SoundSettings.Volume, 1e-4f);

        SoundSettings.ResetToDefaults();
        Eq(100, SoundSettings.VolumePercent);
        Near(0f, AudioServer.GetBusVolumeDb(0), 0.01f, "恢复默认后 Master 总线应为 0 dB");

        SoundSettings.SetVolumePercent(25);
        SoundSettings.ReloadFromStorage();
        Eq(25, SoundSettings.VolumePercent);
        SoundSettings.SetVolumePercent(saved);
    }

    private void TestDisplaySettings()
    {
        bool savedFullscreen = DisplaySettings.Fullscreen;
        DisplayResolution savedResolution = DisplaySettings.Resolution;
        DisplaySettings.ResetToDefaults();

        List<DisplayResolution> list = DisplaySettings.BuildAvailableList(new[]
        {
            new DisplayResolution(1920, 1080),
            new DisplayResolution(1280, 720),
            new DisplayResolution(1920, 1080),
            new DisplayResolution(0, 0),
            new DisplayResolution(1366, 768),
        }, new DisplayResolution(1600, 900));
        Eq(4, list.Count);
        Eq(new DisplayResolution(1280, 720), list[0]);
        Eq(new DisplayResolution(1366, 768), list[1]);
        Eq(new DisplayResolution(1600, 900), list[2]);
        Eq(new DisplayResolution(1920, 1080), list[3]);

        List<DisplayResolution> single = DisplaySettings.BuildAvailableList(Array.Empty<DisplayResolution>(), new DisplayResolution(1600, 900));
        Eq(1, single.Count);
        Eq(new DisplayResolution(1600, 900), single[0]);

        var options = new List<DisplayResolution>
        {
            new(1280, 720), new(1600, 900), new(1920, 1080),
        };
        Eq(2, DisplaySettings.FindClosestIndex(options, new DisplayResolution(1900, 1000)));
        Eq(0, DisplaySettings.FindClosestIndex(options, new DisplayResolution(1024, 768)));
        Eq(-1, DisplaySettings.FindClosestIndex(new List<DisplayResolution>(), new DisplayResolution(1920, 1080)));

        var available = new List<DisplayResolution>(DisplaySettings.AvailableResolutions);
        True(available.Count >= 1, "至少包含当前分辨率");
        True(available.Contains(DisplaySettings.Resolution), "可选列表应包含当前分辨率");
        Eq(available.Count, available.Distinct().Count(), "可选分辨率不能重复");
        for (int i = 1; i < available.Count; i++)
        {
            True(available[i - 1].Width < available[i].Width ||
                 (available[i - 1].Width == available[i].Width && available[i - 1].Height < available[i].Height),
                "分辨率应按宽高从小到大排序");
        }

        DisplaySettings.SetFullscreen(true);
        True(DisplaySettings.Fullscreen);
        DisplaySettings.SetFullscreen(false);
        False(DisplaySettings.Fullscreen);

        DisplayResolution before = DisplaySettings.Resolution;
        DisplaySettings.SetResolution(new DisplayResolution(0, 0));
        DisplaySettings.SetResolution(new DisplayResolution(-1, 720));
        DisplaySettings.SetResolution(new DisplayResolution(99999, 99999));
        Eq(before, DisplaySettings.Resolution);

        if (available.Count >= 2)
        {
            DisplayResolution target = available[0].Equals(DisplaySettings.Resolution) ? available[1] : available[0];
            DisplaySettings.SetResolution(target);
            Eq(target, DisplaySettings.Resolution);
        }
        else
        {
            _skipped++;
        }

        DisplaySettings.SetFullscreen(true);
        if (available.Count > 1)
        {
            DisplayResolution other = available[^1].Equals(DisplaySettings.Resolution) ? available[0] : available[^1];
            DisplaySettings.SetResolution(other);
        }
        DisplaySettings.ResetToDefaults();
        False(DisplaySettings.Fullscreen);
        int expectedIndex = DisplaySettings.FindClosestIndex(available, new DisplayResolution(1920, 1080));
        Eq(available.Count > 0 ? available[expectedIndex] : new DisplayResolution(1920, 1080), DisplaySettings.Resolution);

        // 恢复并验证持久化。
        DisplaySettings.SetFullscreen(savedFullscreen);
        DisplaySettings.SetResolution(savedResolution);
        DisplaySettings.ReloadFromStorage();
        Eq(savedFullscreen, DisplaySettings.Fullscreen);
    }

    // ======================== 坦克 / 名称标签 / 子弹 ========================

    private void TestTankControllerBasics()
    {
        var tank = new TankController();
        var spawned = new TankController();
        var bullet = new CommonBulletController();
        try
        {
            Eq(5, tank.Ammo);
            Near(6f, tank.BulletSpeed);
            Near(6f, bullet.BulletSpeed);
            Near(30f, bullet.BulletLifeTime);

            // 生成前（Configure 阶段）就能写入名字，随开局数据同步给客户端。
            spawned.Configure(null, 0, 0, "阿强", false, Vector2.Zero, 0f, 0f, 5);
            Eq("阿强", spawned.PlayerName);
            Eq(5, spawned.Ammo);
            spawned.Configure(null, 0, 1, new string('你', 40), false, Vector2.Zero, 0f, 0f, 5);
            Eq(new string('你', 21), spawned.PlayerName);
        }
        finally
        {
            tank.Free();
            spawned.Free();
            bullet.Free();
        }
    }

    private void TestTankNameTag()
    {
        // Godot 的 y 轴向下：坦克在 (3,4)，标签在下方意味着 y 更大。
        Near(new Vector2(3f, 5.15f), TankController.ComputeNameTagPosition(new Vector2(3f, 4f), 1.15f), 0.0001f);
        Near(new Vector2(0f, TankController.NameTagOffsetY), TankController.ComputeNameTagPosition(Vector2.Zero), 0.0001f);
        Near(1.05f, TankController.NameTagOffsetY, 0.0001f);
    }

    private void TestBulletLaunchAndBallistics()
    {
        Vector2 v = CommonBulletController.LaunchVelocityForRotation(0f);
        Near(6f, v.Length(), 0.001f);
        True(v.Normalized().Dot(Vector2.Up) > 0.99f, "朝上发射");

        v = CommonBulletController.LaunchVelocityForRotation(Mathf.Pi / 2f);
        True(v.Normalized().Dot(Vector2.Right) > 0.99f, "旋转 90° 后朝右发射");

        v = CommonBulletController.LaunchVelocityForRotation(-Mathf.Pi / 2f);
        True(v.Normalized().Dot(Vector2.Left) > 0.99f, "旋转 -90° 后朝左发射");

        // 无墙时匀速直线运动。
        Vector2 pos = new(1f, 2f);
        Vector2 vel = new(6f, 0f);
        for (int i = 0; i < 60; i++) BulletBallistics.Step(ref pos, ref vel, 1f / 60f, Array.Empty<WallRect>());
        Near(new Vector2(7f, 2f), pos, 0.01f);
        Near(new Vector2(6f, 0f), vel, 0.001f);

        // 速度方向与炮塔朝向一致的简单几何：地图中一堵竖墙在 x=3、y∈[0,3]。
        var walls = new List<WallRect> { new(new Vector2(3f, 1.5f), new Vector2(0.1f, 1.5f)) };
        pos = new Vector2(2.4f, 1.5f);
        vel = new Vector2(6f, 0f);
        BulletBallistics.Step(ref pos, ref vel, 0.1f, walls);
        Near(new Vector2(-6f, 0f), vel, 0.001f);
        True(pos.X <= 3f - 0.1f - 0.15f + 0.001f);
    }

    private async Task TestSelfDestroyAsync()
    {
        var effect = new SelfDestroy { DestroyTime = 0.1f };
        AddChild(effect);
        await ToSignal(GetTree().CreateTimer(0.3f), SceneTreeTimer.SignalName.Timeout);
        True(!IsInstanceValid(effect), "SelfDestroy 到点后应已销毁");
    }
}
