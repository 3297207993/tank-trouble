using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace TankTrouble;

/// <summary>
/// 自动化端到端驱动脚本：只有命令行带 `-- --e2e=...` 参数时才生效，平时完全不参与游戏。
/// 支持：
///   --e2e=ui_shots                 截取各界面截图并走一遍开房、加电脑、开局、计分板
///   --e2e=net_host                 房主端联机流程（等待客户端、开局、验证移动/开火/命中/结算/重开）
///   --e2e=net_client               客户端端联机流程（搜房、填表、加入、操作、等待房主离开）
///   --e2e=net_late                 中途加入的客户端（验证完整状态快照）
/// </summary>
public partial class E2EAgent : Node
{
    private string _mode = string.Empty;
    private readonly Dictionary<string, string> _options = new();
    private int _failures;
    private bool _usingTempSettings;
    private const string TempSettingsPath = "user://settings.e2e.cfg";

    public override void _Ready()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--e2e=")) _mode = arg.Substring("--e2e=".Length);
            else if (arg.StartsWith("--"))
            {
                int eq = arg.IndexOf('=');
                if (eq > 2) _options[arg.Substring(2, eq - 2)] = arg.Substring(eq + 1);
                else _options[arg.Substring(2)] = "1";
            }
        }

        if (string.IsNullOrEmpty(_mode))
        {
            SetProcess(false);
            return;
        }

        ProcessMode = ProcessModeEnum.Always;
        GD.Print($"[E2E] mode={_mode}");
        if (_mode == "ui_actions") UseTempSettings();
        _ = Run();
    }

    private async Task Run()
    {
        try
        {
            switch (_mode)
            {
                case "ui_shots": await RunUiShots(); break;
                case "net_host": await RunNetHost(); break;
                case "net_host_late": await RunNetHostLate(); break;
                case "net_host_leave": await RunNetHostLeave(); break;
                case "net_client_leave": await RunNetClientLeave(); break;
                case "net_client": await RunNetClient(); break;
                case "net_late": await RunNetLate(); break;
                case "ai_sim": await RunAiSim(); break;
                case "ui_actions": await RunUiActions(); break;
                default:
                    GD.Print($"[E2E] unknown mode {_mode}");
                    GetTree().Quit(2);
                    break;
            }
        }
        catch (Exception e)
        {
            GD.PrintErr($"[E2E] EXCEPTION {e}");
            GetTree().Quit(99);
        }
    }

    // ======================== 通用工具 ========================

    private void Log(string message) => GD.Print($"[E2E] {message}");

    private void Fail(string message)
    {
        _failures++;
        GD.Print($"[E2E] FAIL: {message}");
    }

    private async Task Wait(float seconds)
    {
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
    }

    private async Task NextFrame()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task<bool> WaitUntil(Func<bool> condition, float timeoutSeconds, string label)
    {
        ulong deadline = Time.GetTicksMsec() + (ulong)(timeoutSeconds * 1000f);
        while (Time.GetTicksMsec() < deadline)
        {
            if (condition()) return true;
            await NextFrame();
        }
        Fail($"timeout waiting for: {label}");
        return false;
    }

    private async Task Shot(string name)
    {
        await NextFrame();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = GetViewport().GetTexture().GetImage();
        if (image == null)
        {
            Fail($"screenshot {name} has no image");
            return;
        }
        string directory = ProjectSettings.GlobalizePath("res://tests/screenshots");
        DirAccess.MakeDirRecursiveAbsolute(directory);
        string path = System.IO.Path.Combine(directory, name + ".png");
        Error error = image.SavePng(path);
        if (error != Error.Ok) Fail($"screenshot {name} save failed: {error}");
        else Log($"screenshot saved: tests/screenshots/{name}.png");
    }

    private async Task ChangeScene(string path)
    {
        // 自动加载节点的 _Ready 执行时 SceneTree 正忙于初始化场景，先让出一帧再切场景。
        await NextFrame();
        Error error = GetTree().ChangeSceneToFile(path);
        if (error != Error.Ok) Fail($"ChangeSceneToFile({path}) -> {error}");
        await NextFrame();
        await NextFrame();
    }

    private static void SetLineEdit(LineEdit input, string text)
    {
        input.Text = text;
        input.EmitSignal(LineEdit.SignalName.TextChanged, text);
    }

    private static void Press(BaseButton button)
    {
        if (button == null)
        {
            GD.Print("[E2E] FAIL: button not found");
            return;
        }
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private void Finish()
    {
        bool pass = _failures == 0;
        Log(pass ? "PASS" : $"FAIL ({_failures} failures)");
        if (_usingTempSettings)
        {
            // 清理测试设置并恢复默认路径，避免影响真实设置。
            SettingsStore.UsePath("user://settings.cfg");
            if (FileAccess.FileExists(TempSettingsPath)) DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(TempSettingsPath));
            _usingTempSettings = false;
        }
        GetTree().Quit(pass ? 0 : 1);
    }

    private void UseTempSettings()
    {
        if (FileAccess.FileExists(TempSettingsPath)) DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(TempSettingsPath));
        SettingsStore.UsePath(TempSettingsPath);
        InputBindings.ReloadFromStorage();
        SoundSettings.ReloadFromStorage();
        DisplaySettings.ReloadFromStorage();
        Localization.ReloadFromStorage();
        _usingTempSettings = true;
    }

    private static T FindNode<T>(Node root, string name) where T : Node => root?.FindChild(name, true, false) as T;

    private async Task SendKey(Key key, bool release = true)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        await NextFrame();
        await NextFrame();
        if (!release) return;
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        await NextFrame();
        await NextFrame();
    }

    private void Check(bool condition, string message)
    {
        if (!condition) Fail(message);
        else Log("ok - " + message);
    }

    // ======================== UI 截图 ========================

    private async Task RunUiShots()
    {
        await Wait(0.6f);
        await Shot("01_main_menu");

        if (GetTree().CurrentScene is MainMenuController menu)
        {
            menu.SettingsPanel.Open();
            await Wait(0.3f);
            await Shot("02_settings");
            menu.SettingsPanel.Close();
        }
        else Fail("main menu scene not loaded");

        await ChangeScene("res://scenes/JoinRoom.tscn");
        await Wait(0.8f);
        await Shot("03_join_room");

        await ChangeScene("res://scenes/HostGame.tscn");
        await Wait(0.9f);
        if (GetTree().CurrentScene is not GameController game)
        {
            Fail("host game scene not loaded");
            Finish();
            return;
        }

        await Shot("04_lobby_host");

        game.AddBot();
        game.AddBot();
        await Wait(0.3f);
        await Shot("05_lobby_bots");

        game.Map.Rng.Seed = 20261227;
        game.RequestStartGame();
        await Wait(0.7f);
        await Shot("06_game_start");

        await Wait(3.2f);
        await Shot("07_game_fight");

        game.ShowScoreboard(true);
        await Wait(0.3f);
        await Shot("08_scoreboard");
        game.ShowScoreboard(false);

        game.ShowLobby(true);
        await Wait(0.3f);
        await Shot("09_lobby_midgame");
        game.ShowLobby(false);
        await Wait(0.3f);
        await Shot("10_game_after");

        Log($"ui flow done: roster={game.Roster.Count} tanks={game.Tanks.Count} bullets={game.Bullets.Count} round={game.RoundId}");
        Finish();
    }

    // ======================== 电脑玩家对战模拟 ========================

    private async Task RunAiSim()
    {
        int bots = _options.TryGetValue("bots", out string b) && int.TryParse(b, out int bn) ? bn : 2;
        float duration = _options.TryGetValue("seconds", out string d) && float.TryParse(d, out float dn) ? dn : 20f;
        ulong seed = _options.TryGetValue("seed", out string sd) && ulong.TryParse(sd, out ulong sv) ? sv : 20261227UL;

        AiTankController.DebugLogging = _options.ContainsKey("ai-debug");
        await ChangeScene("res://scenes/HostGame.tscn");
        await Wait(0.9f);
        if (GetTree().CurrentScene is not GameController game)
        {
            Fail("host scene not loaded");
            Finish();
            return;
        }
        for (int i = 0; i < bots; i++) game.AddBot();
        await Wait(0.2f);
        game.Map.Rng.Seed = seed;
        game.RequestStartGame();
        await Wait(0.4f);
        Log($"ai_sim start: bots={bots} seed={seed} map={game.Map.MapSize} tanks={game.Tanks.Count}");
        int lastRound = game.RoundId;
        for (float t = 1f; t <= duration; t += 1f)
        {
            await Wait(1f);
            Log($"t={t:F0} round={game.RoundId} tanks={game.Tanks.Count} bullets={game.Bullets.Count} " +
                $"roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name}:K{p.Kills}/D{p.Deaths}/S{p.Survivals}"))}] " +
                $"tanksPos=[{string.Join(", ", game.Tanks.Values.Select(tk => $"{tk.PlayerId}:{tk.GlobalPosition.Snapped(new Vector2(0.1f, 0.1f))}/r{tk.Rotation:F1}/t{tk.TurretAngle:F1}/a{tk.Ammo}"))}]");
            if (game.RoundId > lastRound) lastRound = game.RoundId;
        }
        Log($"ai_sim done: rounds played={game.RoundId} tanks={game.Tanks.Count}");
        Finish();
    }

    // ======================== UI 交互动作（真实按钮 / 键鼠事件注入） ========================

    private async Task RunUiActions()
    {
        await Wait(0.5f);
        if (GetTree().CurrentScene is not MainMenuController menu)
        {
            Fail("main menu not loaded");
            Finish();
            return;
        }
        SettingsOverlay settings = menu.SettingsPanel;

        // ---- 打开设置：点击主菜单“设置”按钮 ----
        Press(FindNode<Button>(menu, "Settings"));
        await NextFrame();
        Check(settings.IsOpen, "点击“设置”后设置面板打开");

        // ---- 改绑：前进 -> Q ----
        Press(FindNode<Button>(settings, "Key_Forward"));
        await NextFrame();
        Check(settings.IsCapturing, "点击按键按钮后进入等待新按键状态");
        await SendKey(Key.Q);
        Check(InputBindings.GetKey(GameAction.Forward) == BindKey.FromKey(Key.Q), "按下 Q 后“前进”改绑为 Q");
        Check(!settings.IsCapturing, "改绑完成后退出等待状态");

        // ---- 冲突交换：后退 -> Q，前进应换回 S ----
        Press(FindNode<Button>(settings, "Key_Backward"));
        await NextFrame();
        await SendKey(Key.Q);
        Check(InputBindings.GetKey(GameAction.Backward) == BindKey.FromKey(Key.Q), "把“后退”改绑为已占用的 Q");
        Check(InputBindings.GetKey(GameAction.Forward) == BindKey.FromKey(Key.S), "冲突时两个操作自动交换按键（前进变回 S）");

        // ---- Esc 取消改绑（不关闭设置面板） ----
        Press(FindNode<Button>(settings, "Key_Fire"));
        await NextFrame();
        await SendKey(Key.Escape);
        Check(!settings.IsCapturing, "改绑中按 Esc 取消改绑");
        Check(settings.IsOpen, "Esc 取消改绑时设置面板保持打开");
        Check(InputBindings.GetKey(GameAction.Fire) == BindKey.FromKey(Key.Space), "取消改绑后“开火”仍是空格");

        // ---- 恢复默认：按键 / 音量 / 显示一起恢复 ----
        Press(FindNode<Button>(settings, "ResetSettings"));
        await NextFrame();
        Check(InputBindings.GetKey(GameAction.Forward) == BindKey.FromKey(Key.W) &&
              InputBindings.GetKey(GameAction.Backward) == BindKey.FromKey(Key.S), "恢复默认后按键回到 W / S");

        // ---- 音量滑块 ----
        HSlider slider = FindNode<HSlider>(settings, "VolumeSlider");
        Check(slider != null, "找到音量滑块");
        if (slider != null)
        {
            slider.Value = 40;
            await NextFrame();
            Check(SoundSettings.VolumePercent == 40, "拖动音量滑块到 40 后 SoundSettings 立即更新");
            Check(Mathf.Abs(AudioServer.GetBusVolumeDb(0) - Mathf.LinearToDb(0.4f)) < 0.05f, "Master 总线音量同步");
        }

        // ---- 全屏切换（切过去再切回来） ----
        Press(FindNode<Button>(settings, "FullscreenToggle"));
        await NextFrame();
        await Wait(0.2f);
        Check(DisplaySettings.Fullscreen, "点击显示模式按钮切到全屏");
        Press(FindNode<Button>(settings, "FullscreenToggle"));
        await NextFrame();
        await Wait(0.2f);
        Check(!DisplaySettings.Fullscreen, "再次点击切回窗口模式");

        // ---- 分辨率下拉：展开后选当前项（不改窗口大小）并自动收起 ----
        Button dropdown = FindNode<Button>(settings, "ResolutionDropdown");
        Press(dropdown);
        await NextFrame();
        await NextFrame();
        Check(settings.IsDropdownOpen, "点击分辨率按钮展开下拉列表");
        await Shot("ui_actions_01b_resolution_dropdown");
        DisplayResolution current = DisplaySettings.Resolution;
        Button selectedOption = FindNode<Button>(settings, $"Resolution_{current.Width}x{current.Height}");
        Check(selectedOption != null, $"下拉列表包含当前分辨率 {current}");
        Press(selectedOption);
        await NextFrame();
        Check(!settings.IsDropdownOpen, "选择分辨率后下拉列表自动收起");
        Check(DisplaySettings.Resolution.Equals(current), "选择当前分辨率后设置保持不变");

        // ---- 恢复默认 + 关闭设置 ----
        Press(FindNode<Button>(settings, "ResetSettings"));
        await NextFrame();
        Check(SoundSettings.VolumePercent == 100, "恢复默认后主音量回到 100%");
        Press(FindNode<Button>(settings, "CloseSettings"));
        await NextFrame();
        Check(!settings.IsOpen, "点击返回关闭设置面板");

        // ---- 语言切换 ----
        Press(FindNode<Button>(menu, "Language"));
        await NextFrame();
        Press(FindNode<Button>(menu, "Language_English"));
        await NextFrame();
        Check(Localization.Current == GameLanguage.English, "切换到英文");
        Check(FindNode<Button>(menu, "NewRoom")?.Text == "Create Room", "英文文案立即刷新（Create Room）");
        Press(FindNode<Button>(menu, "Language"));
        await NextFrame();
        Press(FindNode<Button>(menu, "Language_Chinese"));
        await NextFrame();
        Check(Localization.Current == GameLanguage.Chinese, "切回中文");
        Check(FindNode<Button>(menu, "NewRoom")?.Text == "开房间", "中文文案立即刷新（开房间）");
        await Shot("ui_actions_01_menu_after_settings");

        // ---- 点击“开房间”进入 HostGame ----
        PlayerProfile.ClientName = string.Empty;
        Press(FindNode<Button>(menu, "NewRoom"));
        await Wait(0.9f);
        if (GetTree().CurrentScene is not GameController game)
        {
            Fail("NewRoom button did not open HostGame");
            Finish();
            return;
        }
        LobbyView lobby = FindNode<LobbyView>(game, "Lobby");
        Control topBar = FindNode<Control>(game, "TopBar");
        Check(game.IsServer && game.RosterReady && game.Roster.Count == 1, "开房间后成为房主，大厅里有 1 名玩家");
        Check(lobby != null && lobby.Visible, "开局前大厅显示");

        // ---- Esc 开关大厅 ----
        await SendKey(Key.Escape);
        Check(lobby != null && !lobby.Visible, "Esc 关闭大厅");
        Check(topBar != null && topBar.Visible, "关闭大厅后顶部栏显示");
        await SendKey(Key.Escape);
        Check(lobby != null && lobby.Visible, "再按 Esc 重新打开大厅");
        Check(topBar != null && !topBar.Visible, "大厅打开时顶部栏隐藏");

        // ---- 添加电脑（真实按钮） ----
        Button addBot = FindNode<Button>(lobby, "AddBot");
        Button start = FindNode<Button>(lobby, "Start");
        Check(addBot != null && addBot.Visible && !addBot.Disabled, "房主在大厅能看到可用的“添加电脑”按钮");
        Check(start != null && start.Disabled, "人数不足 2 人时“开始”按钮禁用");
        Press(addBot);
        await NextFrame();
        Press(addBot);
        await NextFrame();
        Check(game.Roster.Count == 3, "点击两次“添加电脑”后共 3 名玩家");
        Check(start != null && !start.Disabled, "至少 2 人时“开始”按钮启用");
        await Shot("ui_actions_02_lobby");

        // ---- 踢出一个电脑玩家（真实按钮） ----
        Button kickBot = game.FindChildren("Kick", "Button", true, false).OfType<Button>().FirstOrDefault(b => !b.Disabled);
        Press(kickBot);
        await NextFrame();
        Check(game.Roster.Count == 2 && game.Roster.All(p => p.ClientId != (1UL << 63)), "点击“踢出”移除一名电脑玩家");

        // ---- 开始游戏 ----
        Press(start);
        await Wait(0.4f);
        Check(game.InRound && game.RoundId == 1 && game.Tanks.Count == 2, "点击“开始”后开局：2 辆坦克进入第 1 局");
        Check(topBar != null && topBar.Visible, "开局后顶部栏显示");
        await Shot("ui_actions_03_game");

        // ---- 真实输入链路：按住 A 键，本机坦克应按按键设置原地左转 ----
        TankController hostTank = game.Tanks.Values.FirstOrDefault(t => t.PlayerId == game.LocalPlayerId);
        Check(hostTank != null, "找到本机坦克");
        if (hostTank != null)
        {
            float rotationBefore = hostTank.Rotation;
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.A, PhysicalKeycode = Key.A, Pressed = true });
            await Wait(0.35f);
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.A, PhysicalKeycode = Key.A, Pressed = false });
            await NextFrame();
            await NextFrame();
            Check(hostTank.Rotation < rotationBefore - 0.3f, $"按住 A 键后坦克逆时针左转（{rotationBefore:F2} -> {hostTank.Rotation:F2}）");
        }

        // ---- 顶部栏 / Esc / 计分板互斥 ----
        TextureButton userButton = FindNode<TextureButton>(topBar, "UserButton");
        TextureButton scoreButton = FindNode<TextureButton>(topBar, "ScoreButton");
        Press(userButton);
        await NextFrame();
        Check(lobby.Visible && !topBar.Visible, "顶部栏“玩家列表”按钮打开大厅并隐藏顶部栏");
        Check(addBot != null && !addBot.Visible, "开局后“添加电脑”按钮隐藏");
        await SendKey(Key.Escape);
        Check(!lobby.Visible && topBar.Visible, "对局中按 Esc 关闭大厅并恢复顶部栏");
        Press(scoreButton);
        await NextFrame();
        ScoreboardView scoreboard = FindNode<ScoreboardView>(game, "Scoreboard");
        Check(scoreboard != null && scoreboard.IsOpen && !topBar.Visible, "顶部栏“计分板”按钮打开计分板并隐藏顶部栏");
        await SendKey(Key.Escape);
        Check(scoreboard != null && !scoreboard.IsOpen && topBar.Visible, "计分板打开时按 Esc 优先关闭计分板并恢复顶部栏");

        // ---- 大厅“退出”回到主菜单 ----
        await SendKey(Key.Escape);
        Check(lobby.Visible, "再次按 Esc 打开大厅（对局压暗）");
        Press(FindNode<Button>(lobby, "Quit"));
        await Wait(0.6f);
        Check(GetTree().CurrentScene is MainMenuController, "大厅点击“退出”回到主菜单");
        Finish();
    }

    // ======================== 联机房主 ========================

    private async Task RunNetHost()
    {
        await ChangeScene("res://scenes/HostGame.tscn");
        await Wait(0.9f);
        if (GetTree().CurrentScene is not GameController game || !game.IsServer)
        {
            Fail("host scene not ready");
            Finish();
            return;
        }
        Log($"host listening port={NetworkSession.Instance.GamePort} roster={game.Roster.Count}");

        bool joined = await WaitUntil(() => game.Roster.Count >= 2, 25f, "client join request");
        if (!joined)
        {
            Finish();
            return;
        }
        Log($"client joined: roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name}#{p.ClientId}"))}]");
        await Wait(0.4f);
        await Shot("net_01_host_lobby");

        // 等客户端拿到完整状态并进入“就绪”。
        await Wait(1.2f);

        game.Map.Rng.Seed = 20261227;
        game.RequestStartGame();
        await Wait(0.8f);
        Log($"round started: round={game.RoundId} tanks={game.Tanks.Count} gameStarted={game.GameStarted}");
        if (game.Tanks.Count != 2) Fail($"expected 2 tanks, got {game.Tanks.Count}");

        TankController clientTank = game.Tanks.Values.FirstOrDefault(t => !t.IsBot && t.PlayerId != game.LocalPlayerId);
        if (clientTank == null)
        {
            Fail("client tank missing on host");
            Finish();
            return;
        }
        TankController hostTank = game.Tanks.Values.FirstOrDefault(t => t.PlayerId == game.LocalPlayerId);

        // 客户端可能在房主开始观察前就已经开火（0.35 秒后），所以初始弹药按标准值 5 计。
        int startAmmo = TankController.InitialAmmo;
        // 客户端可能在房主开始观察前就已转过炮塔，所以初始朝向按出生值 0 计。
        float startTurret = 0f;
        Vector2 startPos = clientTank.GlobalPosition;
        bool sawIncrement = false, sawTurret = false, sawAmmoDrop = false, sawBullet = false;
        int maxBullets = 0;
        int despawnedStrayBullets = 0;
        int round1 = game.RoundId;
        int round2 = -1;

        ulong monitorStart = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - monitorStart < 12000)
        {
            await NextFrame();
            if (game.RoundId != round1) break;
            if (!game.Tanks.ContainsKey(clientTank.PlayerId)) break;

            if (clientTank.AuthoritativeTick > 0) sawIncrement = true;
            if (Mathf.Abs(clientTank.TurretAngle - startTurret) > 0.3f) sawTurret = true;
            if (game.Bullets.Count > 0)
            {
                sawBullet = true;
                maxBullets = Mathf.Max(maxBullets, game.Bullets.Count);
                // 客户端发射的子弹已经证明“开火请求→服务器生成子弹”链路可用；立即清掉，
                // 避免它在测试驱动/结算等待期间反弹误伤，保证后续合成命中测试是确定性的。
                foreach (BulletController stray in game.Bullets.Values.ToList())
                {
                    game.DespawnBullet(stray);
                    despawnedStrayBullets++;
                }
            }
            if (!sawAmmoDrop && clientTank.Ammo < startAmmo)
            {
                sawAmmoDrop = true;
                Log($"client ammo dropped {startAmmo}->{clientTank.Ammo}; server cleared stray bullets so far={despawnedStrayBullets}");
            }

            // 给客户端留出 ~1.6 秒完成驾驶与炮塔操作，再验证结果。
            if (sawIncrement && sawTurret && sawAmmoDrop && Time.GetTicksMsec() - monitorStart > 1600) break;
        }

        ulong clientPlayerId = clientTank.PlayerId;
        bool clientTankAlive = game.Tanks.TryGetValue(clientPlayerId, out TankController aliveTank) && IsInstanceValid(aliveTank);
        if (clientTankAlive) clientTank = aliveTank;
        Log($"host observed: alive={clientTankAlive} tick={(clientTankAlive ? clientTank.AuthoritativeTick : 0)} " +
            $"moved={(clientTankAlive ? clientTank.GlobalPosition.DistanceTo(startPos) : 0f):F2} " +
            $"turretDelta={(clientTankAlive ? clientTank.TurretAngle - startTurret : 0f):F2} sawIncrement={sawIncrement} sawTurret={sawTurret} " +
            $"sawAmmoDrop={sawAmmoDrop} sawBullet={sawBullet} maxBullets={maxBullets}");
        if (!sawIncrement) Fail("server never received movement increments");
        if (!sawTurret) Fail("server never received turret direction");
        if (!sawAmmoDrop) Fail("server never processed fire request");
        if (!sawBullet) Fail("server never spawned a bullet");

        if (game.RoundId == round1 && clientTankAlive && hostTank != null)
        {
            // 清掉残留子弹，避免它在结算等待期间误伤房主，影响确定性。
            foreach (BulletController stray in game.Bullets.Values.ToList())
                game.DespawnBullet(stray);

            Vector2 hitPos = clientTank.GlobalPosition;
            // 合成一颗命中弹：走真实 SpawnBullet + OnBulletHitTank 路径，验证击杀/死亡/爆炸/结算/重开。
            bool spawned = game.SpawnBullet(hostTank, hitPos + new Vector2(6f, 0f), new Vector2(-6f, 0f));
            BulletController testBullet = spawned ? game.Bullets.Values.OrderBy(b => b.NetId).LastOrDefault() : null;
            if (testBullet != null) game.OnBulletHitTank(testBullet, clientTank);
            await Wait(0.3f);
            await Shot("net_02_host_after_hit");
            Log($"after hit: roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name} K{p.Kills}/D{p.Deaths}/S{p.Survivals}"))}] tanks={game.Tanks.Count}");

            bool restarted = await WaitUntil(() => game.RoundId > round1 && game.Tanks.Count == 2, 6f, "round restart after hit");
            round2 = game.RoundId;
            Log($"round advanced: {round1}->{round2}, tanks={game.Tanks.Count}, roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name} K{p.Kills}/D{p.Deaths}/S{p.Survivals}"))}]");
            if (!restarted) Fail("round did not restart with 2 tanks after hit");
        }
        else
        {
            Fail($"client tank not alive / round changed before synthetic hit (alive={clientTankAlive}, round={game.RoundId})");
        }

        bool rosterOk = game.Roster.Any(p => p.Kills == 1) && game.Roster.Any(p => p.Deaths == 1) && game.Roster.Any(p => p.Survivals == 1);
        if (!rosterOk) Fail("roster stats after kill/survival are not as expected");
        await Shot("net_03_host_round2");

        await Wait(0.8f);
        Log("host leaving to menu");
        game.LeaveToMenu();
        await Wait(0.6f);
        Finish();
    }

    // ======================== 联机房主：中途加入场景 ========================

    private async Task RunNetHostLate()
    {
        await ChangeScene("res://scenes/HostGame.tscn");
        await Wait(0.9f);
        if (GetTree().CurrentScene is not GameController game || !game.IsServer)
        {
            Fail("host scene not ready");
            Finish();
            return;
        }

        game.AddBot();
        await Wait(0.2f);
        game.Map.Rng.Seed = 20261227;
        game.RequestStartGame();
        await Wait(0.8f);
        int round1 = game.RoundId;
        Log($"mid-round hosting: round={round1} tanks={game.Tanks.Count} roster={game.Roster.Count}");

        bool joined = await WaitUntil(() => game.Roster.Count >= 3, 20f, "late client join request");
        if (!joined)
        {
            Finish();
            return;
        }
        await Wait(1.2f); // 等客户端就绪并收完完整状态
        Log($"late client joined mid-round: roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name}#{p.ClientId}"))}] tanks={game.Tanks.Count} hasLateTank={game.Tanks.ContainsKey(2)} round={game.RoundId}");
        if (game.RoundId != round1) Fail("round changed before late join check");
        if (game.Tanks.ContainsKey(2)) Fail("late join client should not own a tank in the running round");
        if (game.Tanks.Count != 2) Fail($"running round should still have 2 tanks, got {game.Tanks.Count}");
        await Shot("net_late_01_host_midround");

        // 合成命中淘汰电脑玩家，让本局结束并在 2 秒后带新玩家一起重开。
        TankController hostTank = game.Tanks.Values.FirstOrDefault(t => t.PlayerId == game.LocalPlayerId);
        TankController botTank = game.Tanks.Values.FirstOrDefault(t => t.IsBot);
        if (hostTank != null && botTank != null)
        {
            foreach (BulletController stray in game.Bullets.Values.ToList()) game.DespawnBullet(stray);
            Vector2 hitPos = botTank.GlobalPosition;
            bool spawned = game.SpawnBullet(hostTank, hitPos + new Vector2(6f, 0f), new Vector2(-6f, 0f));
            BulletController testBullet = spawned ? game.Bullets.Values.OrderBy(b => b.NetId).LastOrDefault() : null;
            if (testBullet != null) game.OnBulletHitTank(testBullet, botTank);
        }
        else
        {
            Fail("host or bot tank missing before synthetic hit");
        }

        await Wait(0.4f);
        await Shot("net_late_02_host_after_hit");
        bool restarted = await WaitUntil(() => game.RoundId > round1 && game.Tanks.Count == 3, 6f, "round 2 with 3 tanks");
        Log($"late join next round: round={game.RoundId} tanks={game.Tanks.Count} hasLateTank={game.Tanks.ContainsKey(2)} " +
            $"roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name} K{p.Kills}/D{p.Deaths}/S{p.Survivals}"))}]");
        if (!restarted) Fail("next round did not include the late-joining player's tank");
        if (!game.Tanks.ContainsKey(2)) Fail("late-joining player missing tank in next round");
        await Shot("net_late_03_host_round2");

        await Wait(0.8f);
        // 真实踢人路径：DisconnectPeer -> 客队端收到 ServerDisconnected 自动回主菜单，房主端移除列表与坦克。
        Log("host kicking late client (id=2)");
        game.KickPlayer(2UL);
        await Wait(1.0f);
        bool rosterStillHas = game.Roster.Any(p => p.ClientId == 2);
        bool tankStillThere = game.Tanks.ContainsKey(2);
        Log($"after kick: roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name}#{p.ClientId}"))}] tanks={game.Tanks.Count} hasClient={rosterStillHas} hasTank={tankStillThere}");
        if (rosterStillHas) Fail("kicked player still in roster");
        if (tankStillThere) Fail("kicked player's tank still in world");
        await Shot("net_late_04_host_after_kick");

        Log("host leaving to menu");
        game.LeaveToMenu();
        await Wait(0.6f);
        Finish();
    }

    // ======================== 手动地址加入 + 客户端主动退出 ========================

    private async Task RunNetHostLeave()
    {
        await ChangeScene("res://scenes/HostGame.tscn");
        await Wait(0.9f);
        if (GetTree().CurrentScene is not GameController game || !game.IsServer)
        {
            Fail("host scene not ready");
            Finish();
            return;
        }
        game.AddBot();
        await Wait(0.2f);
        Log($"host waiting with bot: roster={game.Roster.Count}");
        bool joined = await WaitUntil(() => game.Roster.Count >= 3, 20f, "manual client join");
        if (!joined) { Finish(); return; }
        Log($"client joined via manual address: roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name}#{p.ClientId}"))}]");
        await Wait(1.0f);
        bool left = await WaitUntil(() => game.Roster.Count == 2 && game.Roster.All(p => p.ClientId != 2), 12f, "client left -> roster shrinks");
        Log($"after client quit: roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name}#{p.ClientId}"))}] tanks={game.Tanks.Count}");
        if (!left) Fail("host did not remove client after client quit");
        await Shot("net_leave_01_host_after_client_quit");
        game.LeaveToMenu();
        await Wait(0.5f);
        Finish();
    }

    private async Task RunNetClientLeave()
    {
        await ChangeScene("res://scenes/JoinRoom.tscn");
        await Wait(0.3f);
        if (GetTree().CurrentScene is not JoinRoomView joinView)
        {
            Fail("join scene not loaded");
            Finish();
            return;
        }
        LineEdit nameInput = joinView.FindChild("NameInput", true, false) as LineEdit;
        LineEdit addressInput = joinView.FindChild("AddressInput", true, false) as LineEdit;
        LineEdit portInput = joinView.FindChild("PortInput", true, false) as LineEdit;
        Button confirm = joinView.FindChild("Confirm", true, false) as Button;
        SetLineEdit(nameInput, "Charlie");
        SetLineEdit(addressInput, "127.0.0.1");
        // 端口留空，验证使用默认 7777。
        await NextFrame();
        Log($"manual join form: name='{nameInput.Text}' addr='{addressInput.Text}' port='{portInput.Text}' placeholder='{portInput.PlaceholderText}' confirmDisabled={confirm.Disabled}");
        if (confirm.Disabled) { Fail("confirm disabled for manual address"); Finish(); return; }
        Press(confirm);

        bool entered = await WaitUntil(() => GetTree().CurrentScene is GameController, 12f, "enter HostGame via manual address");
        if (!entered) { Finish(); return; }
        GameController game = GetTree().CurrentScene as GameController;
        bool ready = await WaitUntil(() => game.RosterReady && game.Roster.Count >= 3, 8f, "full state with 3 players");
        Log($"manual join client: localId={game.LocalPlayerId} roster=[{string.Join(", ", game.Roster.Select(p => $"{p.Name}#{p.ClientId}"))}] inRound={game.InRound}");
        if (!ready) { Finish(); return; }

        // 模拟页面校验：输入非法地址时提示错误、确定禁用。
        await Wait(0.3f);
        LobbyView lobby = FindNode<LobbyView>(game, "Lobby");
        Button quit = FindNode<Button>(lobby, "Quit");
        Log("client clicking lobby quit");
        Press(quit);
        await Wait(0.6f);
        bool back = GetTree().CurrentScene is MainMenuController;
        Log($"client back at main menu: {back}");
        if (!back) Fail("client did not return to main menu after quitting lobby");
        Finish();
    }

    // ======================== 联机客户端 ========================

    private async Task RunNetClient()
    {
        string playerName = _options.TryGetValue("name", out string n) ? n : "Alice";
        string manualAddr = _options.TryGetValue("addr", out string a) ? a : "127.0.0.1";
        string manualPort = _options.TryGetValue("port", out string p) ? p : "7777";
        bool skipDiscovery = _options.ContainsKey("skip-discovery");

        await ChangeScene("res://scenes/JoinRoom.tscn");
        await Wait(0.3f);
        if (GetTree().CurrentScene is not JoinRoomView joinView)
        {
            Fail("join scene not loaded");
            Finish();
            return;
        }

        RoomBrowser browser = joinView.FindChild("RoomBrowser", true, false) as RoomBrowser;
        bool discovered = false;
        if (!skipDiscovery && browser != null)
        {
            discovered = await WaitUntil(() => browser.Rooms.Count > 0, 7f, "LAN room discovery");
            if (discovered)
            {
                DiscoveredRoom room = browser.Rooms[0];
                Log($"LAN discovered room '{room.Info.RoomName}' host='{room.Info.HostName}' addr={room.Address}:{room.Info.GamePort} players={room.Info.Players} inGame={room.Info.InGame}");
                Button row = joinView.FindChildren("RoomRow", "Button", true, false).OfType<Button>().FirstOrDefault();
                Press(row);
                await NextFrame();
            }
            else
            {
                Log("LAN discovery found nothing within 7s, falling back to manual address");
            }
        }

        LineEdit nameInput = joinView.FindChild("NameInput", true, false) as LineEdit;
        LineEdit addressInput = joinView.FindChild("AddressInput", true, false) as LineEdit;
        LineEdit portInput = joinView.FindChild("PortInput", true, false) as LineEdit;
        Button confirm = joinView.FindChild("Confirm", true, false) as Button;

        SetLineEdit(nameInput, playerName);
        if (!discovered)
        {
            SetLineEdit(addressInput, manualAddr);
            SetLineEdit(portInput, manualPort);
        }
        await NextFrame();
        Log($"join form: name='{nameInput?.Text}' addr='{addressInput?.Text}' port='{portInput?.Text}' confirmDisabled={confirm?.Disabled}");

        if (confirm == null || confirm.Disabled)
        {
            Fail("confirm button disabled; cannot join");
            await Shot("net_client_join_invalid");
            Finish();
            return;
        }
        Press(confirm);

        bool entered = await WaitUntil(() => GetTree().CurrentScene is GameController, 12f, "enter HostGame scene");
        if (!entered)
        {
            await Shot("net_client_join_failed");
            Finish();
            return;
        }

        GameController game = GetTree().CurrentScene as GameController;
        bool ready = await WaitUntil(() => game != null && game.RosterReady, 8f, "full state received");
        if (!ready)
        {
            Finish();
            return;
        }
        Log($"client in game scene: localId={game.LocalPlayerId} roster=[{string.Join(", ", game.Roster.Select(r => $"{r.Name}#{r.ClientId}"))}] inRound={game.InRound} tanks={game.Tanks.Count}");
        await Shot("net_10_client_lobby");

        bool started = await WaitUntil(() => game.InRound && game.Tanks.Count >= 2, 12f, "round start");
        if (!started)
        {
            Finish();
            return;
        }
        int round1 = game.RoundId;
        await Wait(0.35f);

        TankController me = game.Tanks.Values.FirstOrDefault(t => t.PlayerId == game.LocalPlayerId);
        Log($"client tank: found={me != null} round={round1} positions=[{string.Join(", ", game.Tanks.Values.Select(t => $"{t.PlayerId}@{t.GlobalPosition}"))}]");
        if (me == null)
        {
            Fail("local tank missing on client");
            Finish();
            return;
        }

        Vector2 startPos = me.GlobalPosition;
        float startRot = me.Rotation;
        float startTurret = me.TurretAngle;
        int startAmmo = me.Ammo;

        // 出生格是连通的，至少有一面没有墙。先通过服务器把炮塔转向“最近的无墙方向”，再在格子中心开火：
        // 这样子弹不会一出生就撞墙反弹打死自己，联机测试才是确定性的。
        Vector2I spawnCell = game.Map.WorldToCell(me.GlobalPosition);
        MapDataContainer map = game.Map.CurrentMap;
        // Steps 是 RequestTurret 的方向和次数：+1 让炮塔在 Godot 里逆时针转（朝左），-1 顺时针转（朝右）。
        (BlockDirection Dir, int Steps)[] candidates =
        {
            (BlockDirection.Right, -30),
            (BlockDirection.Left, 30),
            (BlockDirection.Down, -60),
            (BlockDirection.Up, 0),
        };
        int chosenSteps = 0;
        BlockDirection chosenDir = BlockDirection.Up;
        int bestAbs = int.MaxValue;
        foreach ((BlockDirection dir, int steps) in candidates)
        {
            bool open = !map.GetData(spawnCell, dir);
            Log($"spawn cell {spawnCell} dir {dir}: {(open ? "open" : "wall")}");
            if (!open) continue;
            if (Mathf.Abs(steps) == 0) continue; // 优先选需要转动炮塔的方向，顺带验证炮塔同步
            if (Mathf.Abs(steps) >= bestAbs) continue;
            bestAbs = Mathf.Abs(steps);
            chosenSteps = steps;
            chosenDir = dir;
        }
        Log($"chosen turret direction {chosenDir} ({chosenSteps} RPC ticks, 3 degrees each)");
        int sign = Math.Sign(chosenSteps);
        for (int i = 0; i < Mathf.Abs(chosenSteps); i++)
        {
            if (!IsInstanceValid(me) || !me.IsAlive) break;
            me.ApplyTurret(sign, 1f / 60f); // 本地预测：180°/秒 × 1/60 秒 = 每 tick 3°
            game.RequestTurret(sign);       // 上报服务器，服务器同样转 3°
            await NextFrame();
        }
        await Wait(0.2f);
        Log($"client turret aimed: delta={me.TurretAngle - startTurret:F2} (expected {-Mathf.DegToRad(chosenSteps * 3):F2})");

        if (me.Ammo > 0)
        {
            game.RequestFire();
            Log("client requested fire toward open direction");
        }
        await Wait(0.25f);

        // 模拟玩家按住油门 + 轻微左转约 0.85 秒（房主端会清掉刚才那颗子弹，不会误伤）。
        for (int i = 0; i < 50; i++)
        {
            if (IsInstanceValid(me) && me.IsAlive) me.ApplyDrive(1f, 0.25f);
            await NextFrame();
        }
        await Wait(0.25f);
        if (IsInstanceValid(me))
            Log($"client after drive: posDelta={me.GlobalPosition.DistanceTo(startPos):F2} rotDelta={me.Rotation - startRot:F2} turretDelta={me.TurretAngle - startTurret:F2} ammo={me.Ammo} (start {startAmmo}) bullets={game.Bullets.Count}");
        else
            Log("client tank was already destroyed before drive check");
        if (IsInstanceValid(me) && me.GlobalPosition.DistanceTo(startPos) < 0.3f && Mathf.Abs(me.Rotation - startRot) < 0.1f)
            Fail("local client tank did not move at all");
        if (IsInstanceValid(me) && me.Ammo >= startAmmo) Fail("server did not accept client fire request (ammo unchanged)");
        await Shot("net_11_client_playing");

        // 房主随后会用合成命中弹淘汰本机坦克并在 2 秒后重开；验证客户端能看到新一局和新坦克。
        bool roundAdvanced = await WaitUntil(() => game.RoundId > round1, 10f, "next round on client");
        if (roundAdvanced)
        {
            bool respawned = await WaitUntil(() => game.Tanks.Values.Any(t => t.PlayerId == game.LocalPlayerId && t.IsAlive), 3f, "local tank respawn");
            Log($"client sees round {round1}->{game.RoundId}, tanks={game.Tanks.Count}, respawned={respawned}, roster=[{string.Join(", ", game.Roster.Select(r => $"{r.Name} K{r.Kills}/D{r.Deaths}/S{r.Survivals}"))}]");
            if (!respawned) Fail("local tank did not respawn in next round");
            await Wait(0.4f);
            await Shot("net_12_client_round2");
        }

        // 等房主离开：客户端应自动回到主菜单。
        bool returned = await WaitUntil(() => GetTree().CurrentScene is MainMenuController, 20f, "server disconnect -> main menu");
        Log($"client returned to menu after host left: {returned}");
        if (!returned) Fail("client did not return to main menu after host left");

        Finish();
    }

    // ======================== 中途加入 ========================

    private async Task RunNetLate()
    {
        string playerName = _options.TryGetValue("name", out string n) ? n : "Bob";
        string manualAddr = _options.TryGetValue("addr", out string a) ? a : "127.0.0.1";
        string manualPort = _options.TryGetValue("port", out string p) ? p : "7777";
        bool skipDiscovery = _options.ContainsKey("skip-discovery");

        await ChangeScene("res://scenes/JoinRoom.tscn");
        await Wait(0.3f);
        if (GetTree().CurrentScene is not JoinRoomView joinView)
        {
            Fail("join scene not loaded");
            Finish();
            return;
        }

        RoomBrowser browser = joinView.FindChild("RoomBrowser", true, false) as RoomBrowser;
        bool discovered = false;
        if (!skipDiscovery && browser != null)
        {
            discovered = await WaitUntil(() => browser.Rooms.Count > 0, 7f, "LAN room discovery");
            if (discovered)
            {
                DiscoveredRoom room = browser.Rooms[0];
                Log($"LAN discovered room '{room.Info.RoomName}' addr={room.Address}:{room.Info.GamePort} players={room.Info.Players} inGame={room.Info.InGame}");
                Button row = joinView.FindChildren("RoomRow", "Button", true, false).OfType<Button>().FirstOrDefault();
                Press(row);
                await NextFrame();
            }
        }
        if (!discovered) Log("LAN discovery unavailable, using manual address");

        LineEdit nameInput = joinView.FindChild("NameInput", true, false) as LineEdit;
        LineEdit addressInput = joinView.FindChild("AddressInput", true, false) as LineEdit;
        LineEdit portInput = joinView.FindChild("PortInput", true, false) as LineEdit;
        Button confirm = joinView.FindChild("Confirm", true, false) as Button;
        SetLineEdit(nameInput, playerName);
        if (!discovered)
        {
            SetLineEdit(addressInput, manualAddr);
            SetLineEdit(portInput, manualPort);
        }
        await NextFrame();
        if (confirm == null || confirm.Disabled)
        {
            Fail("confirm disabled");
            Finish();
            return;
        }
        Press(confirm);

        bool entered = await WaitUntil(() => GetTree().CurrentScene is GameController, 12f, "enter HostGame scene");
        if (!entered) { Finish(); return; }
        GameController game = GetTree().CurrentScene as GameController;
        bool ready = await WaitUntil(() => game != null && game.RosterReady, 8f, "full state");
        if (!ready) { Finish(); return; }

        Log($"late join full state: localId={game.LocalPlayerId} roster={game.Roster.Count} inRound={game.InRound} round={game.RoundId} tanks={game.Tanks.Count} bullets={game.Bullets.Count} hasOwnTank={game.Tanks.ContainsKey(game.LocalPlayerId)}");
        await Wait(0.5f);
        await Shot("net_20_late_join");
        if (!game.InRound) Fail("late join client should be in a running round");
        if (game.Tanks.Count < 1) Fail("late join client did not receive existing tanks");
        if (game.Tanks.ContainsKey(game.LocalPlayerId)) Fail("late join client should spectate until next round (no own tank yet)");

        bool roundAdvanced = await WaitUntil(() => game.RoundId > 0 && game.Tanks.ContainsKey(game.LocalPlayerId), 40f, "next round with own tank");
        Log($"late join after next round: round={game.RoundId} tanks={game.Tanks.Count} hasOwnTank={game.Tanks.ContainsKey(game.LocalPlayerId)}");
        if (!roundAdvanced) Fail("late join client never received own tank in next round");

        bool returned = await WaitUntil(() => GetTree().CurrentScene is MainMenuController, 25f, "server disconnect -> main menu");
        Log($"late client returned to menu: {returned}");
        if (!returned) Fail("late client did not return to menu");
        Finish();
    }
}
