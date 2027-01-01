using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

public enum GameLanguage
{
    Chinese = 0,
    English = 1,
}

/// <summary>
/// 轻量多语言支持：文本表直接写在代码里，语言选择存设置文件。
/// 开始菜单负责切换语言，其他界面进入时按当前语言铺一次文案。
/// </summary>
public static class Localization
{
    private const string PrefsKey = "tank.language";

    private static readonly GameLanguage[] Supported =
    {
        GameLanguage.Chinese,
        GameLanguage.English,
    };

    // 语言选项里显示各语言自己的名字，切换界面语言后也保持原样。
    private static readonly Dictionary<GameLanguage, string> NativeNames = new()
    {
        { GameLanguage.Chinese, "中文" },
        { GameLanguage.English, "English" },
    };

    private static bool _initialized;
    private static GameLanguage _current;
    private static Dictionary<string, string> _table;

    /// <summary>切换语言后触发，开始菜单用它立即刷新自己的文字。</summary>
    public static event Action LanguageChanged;

    public static GameLanguage Current
    {
        get
        {
            EnsureInitialized();
            return _current;
        }
    }

    /// <summary>语言自己的名字，用于语言选项和“语言：中文 / Language: English”。</summary>
    public static string GetNativeLanguageName(GameLanguage language)
    {
        return NativeNames.TryGetValue(language, out string name) ? name : language.ToString();
    }

    public static string CurrentLanguageName => GetNativeLanguageName(Current);

    /// <summary>测试切换存储路径后重新读取语言设置。</summary>
    public static void ReloadFromStorage()
    {
        _initialized = false;
        EnsureInitialized();
    }

    private static void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        // 没存过就跟随系统语言：中文系统显示中文，其他显示英文。
        string saved = SettingsStore.GetString(PrefsKey, string.Empty);
        _current = ParseSavedLanguage(saved) ?? DetectSystemLanguage();
        _table = GetTable(_current);
    }

    private static GameLanguage? ParseSavedLanguage(string saved)
    {
        if (string.IsNullOrEmpty(saved)) return null;
        foreach (GameLanguage language in Supported)
        {
            if (string.Equals(language.ToString(), saved, StringComparison.OrdinalIgnoreCase))
                return language;
        }

        // 兼容旧版本保存的 zh / en。
        return saved switch
        {
            "zh" => GameLanguage.Chinese,
            "en" => GameLanguage.English,
            _ => null,
        };
    }

    private static Dictionary<string, string> GetTable(GameLanguage language)
    {
        return Tables.TryGetValue(language, out Dictionary<string, string> result) ? result : Chinese;
    }

    private static GameLanguage DetectSystemLanguage()
    {
        string locale = OS.GetLocale().ToLowerInvariant();
        return locale.StartsWith("zh") ? GameLanguage.Chinese : GameLanguage.English;
    }

    public static void SetLanguage(GameLanguage language)
    {
        EnsureInitialized();
        if (_current == language) return;

        _current = language;
        _table = GetTable(language);
        SettingsStore.SetString(PrefsKey, language.ToString());
        LanguageChanged?.Invoke();
    }

    public static string Get(string key)
    {
        EnsureInitialized();
        if (string.IsNullOrEmpty(key)) return string.Empty;
        return Lookup(key) ?? key;
    }

    /// <summary>带占位符的文本，例如 Format("join.selected", room, address, port)。</summary>
    public static string Format(string key, params object[] args)
    {
        return string.Format(Get(key), args);
    }

    /// <summary>
    /// 按数量取单复数文本。中文只有一条；英文用 key.one / key.other。
    /// </summary>
    public static string FormatCount(string key, int count)
    {
        EnsureInitialized();
        string variant = key + (count == 1 ? ".one" : ".other");
        string pattern = Lookup(variant) ?? Lookup(key);
        return string.Format(pattern ?? key, count);
    }

    private static string Lookup(string key)
    {
        if (_table.TryGetValue(key, out string text)) return text;
        // 其他语言表缺条目时回退中文，避免界面上直接露出 key。
        if (_current != GameLanguage.Chinese && Chinese.TryGetValue(key, out string fallback)) return fallback;
        return null;
    }

    private static readonly Dictionary<string, string> Chinese = new()
    {
        // 开始菜单
        { "menu.newRoom", "开房间" },
        { "menu.joinRoom", "加入房间" },
        { "menu.settings", "设置" },
        { "menu.language", "语言：{0}" },
        { "menu.quit", "退出" },

        // 设置
        { "settings.title", "设置" },
        { "settings.subtitle", "调整按键、声音和画面，设置会自动保存" },
        { "settings.controls", "按键设置" },
        { "settings.audio", "声音" },
        { "settings.volume", "主音量" },
        { "settings.display", "显示" },
        { "settings.resolution", "分辨率" },
        { "settings.displayMode", "显示模式" },
        { "settings.windowed", "窗口" },
        { "settings.fullscreen", "全屏" },
        { "settings.action.forward", "前进" },
        { "settings.action.backward", "后退" },
        { "settings.action.turnLeft", "车身左转" },
        { "settings.action.turnRight", "车身右转" },
        { "settings.action.turretLeft", "炮塔左转" },
        { "settings.action.turretRight", "炮塔右转" },
        { "settings.action.fire", "开火" },
        { "settings.pressKey", "按下新按键…" },
        { "settings.hint", "点击右侧按键后按下新键，Esc 取消" },
        { "settings.capturingHint", "按下新的按键…（Esc 取消）" },
        { "settings.reset", "恢复默认" },
        { "settings.back", "返回" },

        // 按键名
        { "key.space", "空格" },
        { "key.mouseLeft", "鼠标左键" },
        { "key.mouseRight", "鼠标右键" },
        { "key.mouseMiddle", "鼠标中键" },

        // 加入房间
        { "join.title", "加入房间" },
        { "join.subtitle", "选择附近的房间，或填入房主分享的地址与端口" },
        { "join.nearbyRooms", "附近的房间" },
        { "join.refresh", "刷新" },
        { "join.searchingOrManual", "正在搜索附近的房间…也可以直接填写地址" },
        { "join.discoveryUnavailable", "无法搜索局域网房间，请手动填写房主地址" },
        { "join.roomsFound", "找到 {0} 个房间，点击即可填入地址" },
        { "join.unnamedRoom", "未命名房间" },
        { "join.unknownHost", "未知房主" },
        { "join.roomPlayers", "{0} 人" },
        { "join.roomInGame", "游戏中" },
        { "join.roomLobby", "大厅" },
        { "join.name", "名字" },
        { "join.address", "地址" },
        { "join.port", "端口" },
        { "join.confirm", "确定" },
        { "join.quit", "退出" },
        { "join.selected", "已选择 {0}（{1}:{2}），点“确定”加入" },
        { "join.nameRequired", "请先填写你的名字" },
        { "join.resolving", "正在解析地址…" },
        { "join.resolveFailed", "无法解析地址 {0}" },
        { "join.connecting", "正在连接 {0}:{1}…" },
        { "join.connectFailed", "连接失败，请检查地址和端口" },

        // 地址与端口校验
        { "address.required", "请输入服务器地址" },
        { "address.invalid", "地址格式不正确" },
        { "address.ipv6MissingBracket", "IPv6 地址缺少 ]" },
        { "port.invalid", "端口应为 1-65535 之间的数字" },

        // 房间大厅
        { "lobby.title", "房间大厅" },
        { "lobby.count", "{0} 名玩家" },
        { "lobby.subtitle", "同一局域网的朋友能直接看到这间房，人到齐后开始对局" },
        { "lobby.player", "玩家" },
        { "lobby.ready", "人都到齐了，可以开始" },
        { "lobby.waitingForHost", "等待房主开始游戏" },
        { "lobby.waitingOrBot", "等待其他玩家加入，或点“添加电脑”开始" },
        { "lobby.addBot", "添加电脑" },
        { "lobby.quit", "退出" },
        { "lobby.start", "开始" },
        { "lobby.kick", "踢出" },
        { "lobby.roleHost", "房主" },
        { "lobby.roleYou", "你" },
        { "lobby.bot", "电脑" },
        { "lobby.hostFailed", "开房失败：端口 {0} 可能已被占用" },
        { "lobby.id", "编号" },
        { "lobby.action", "操作" },
        { "lobby.member", "成员" },
        { "lobby.broadcastOn", "局域网广播中" },
        { "lobby.roomLink", "房间链路已连接" },
        { "lobby.hostConsole", "房主控制台" },
        { "lobby.memberView", "成员视角" },
        { "lobby.capacity", "席位 {0}/{1}" },
        { "lobby.inProgress", "对局进行中，查看成员后按 Esc 返回战局" },
        { "lobby.resume", "返回战局" },
        { "lobby.leaveRoom", "退出房间" },
        { "lobby.escHint", "收起大厅" },
        { "player.defaultHostName", "房主" },
        { "bot.name", "电脑 {0}" },
        { "room.defaultName", "{0} 的房间" },

        // 计分板
        { "score.title", "计分板" },
        { "score.subtitle", "先比击杀，再比存活；死亡越少越靠前" },
        { "score.rank", "排名" },
        { "score.player", "玩家" },
        { "score.kills", "击杀" },
        { "score.deaths", "死亡" },
        { "score.survivals", "存活" },
        { "score.close", "返回" },
        { "score.playerFallback", "玩家 {0}" },
        { "score.liveSync", "实时同步" },
        { "score.round", "第 {0} 回合" },
        { "score.leaderTag", "当前榜首" },
        { "score.leaderKills", "{0} 击杀" },
        // Footer keycap legends use score.tabHint / score.escHint.
        { "score.tabHint", "按住查看" },
        { "score.escHint", "关闭面板" },
        { "topbar.lobby", "玩家列表" },
        { "topbar.scoreboard", "计分板（按住 Tab 查看）" },
    };

    private static readonly Dictionary<string, string> English = new()
    {
        // Main menu
        { "menu.newRoom", "Create Room" },
        { "menu.joinRoom", "Join Room" },
        { "menu.settings", "Settings" },
        { "menu.language", "Language: {0}" },
        { "menu.quit", "Quit" },

        // Settings
        { "settings.title", "Settings" },
        { "settings.subtitle", "Customize controls, sound and display. Changes are saved automatically" },
        { "settings.controls", "Key Bindings" },
        { "settings.audio", "Sound" },
        { "settings.volume", "Master Volume" },
        { "settings.display", "Display" },
        { "settings.resolution", "Resolution" },
        { "settings.displayMode", "Display Mode" },
        { "settings.windowed", "Windowed" },
        { "settings.fullscreen", "Fullscreen" },
        { "settings.action.forward", "Move Forward" },
        { "settings.action.backward", "Move Backward" },
        { "settings.action.turnLeft", "Turn Left" },
        { "settings.action.turnRight", "Turn Right" },
        { "settings.action.turretLeft", "Turret Left" },
        { "settings.action.turretRight", "Turret Right" },
        { "settings.action.fire", "Fire" },
        { "settings.pressKey", "Press a key…" },
        { "settings.hint", "Click a key on the right, then press the new key. Esc cancels" },
        { "settings.capturingHint", "Press a new key… (Esc cancels)" },
        { "settings.reset", "Reset Defaults" },
        { "settings.back", "Back" },

        // Key names
        { "key.space", "Space" },
        { "key.mouseLeft", "Left Mouse" },
        { "key.mouseRight", "Right Mouse" },
        { "key.mouseMiddle", "Middle Mouse" },

        // Join room
        { "join.title", "Join Room" },
        { "join.subtitle", "Pick a nearby room, or enter the address and port shared by the host" },
        { "join.nearbyRooms", "Nearby Rooms" },
        { "join.refresh", "Refresh" },
        { "join.searchingOrManual", "Searching for nearby rooms… You can also enter the address" },
        { "join.discoveryUnavailable", "Can't search for LAN rooms. Enter the host address manually" },
        { "join.roomsFound.one", "Found {0} room. Click it to fill in the address" },
        { "join.roomsFound.other", "Found {0} rooms. Click one to fill in the address" },
        { "join.unnamedRoom", "Unnamed Room" },
        { "join.unknownHost", "Unknown Host" },
        { "join.roomPlayers.one", "{0} player" },
        { "join.roomPlayers.other", "{0} players" },
        { "join.roomInGame", "In Game" },
        { "join.roomLobby", "Lobby" },
        { "join.name", "Name" },
        { "join.address", "Address" },
        { "join.port", "Port" },
        { "join.confirm", "Join" },
        { "join.quit", "Back" },
        { "join.selected", "Selected {0} ({1}:{2}). Click Join to continue" },
        { "join.nameRequired", "Please enter your name first" },
        { "join.resolving", "Resolving address…" },
        { "join.resolveFailed", "Could not resolve address {0}" },
        { "join.connecting", "Connecting to {0}:{1}…" },
        { "join.connectFailed", "Connection failed. Check the address and port" },

        // Address and port validation
        { "address.required", "Please enter the server address" },
        { "address.invalid", "Invalid address" },
        { "address.ipv6MissingBracket", "IPv6 address is missing a closing ]" },
        { "port.invalid", "Port must be a number between 1 and 65535" },

        // Lobby
        { "lobby.title", "Room Lobby" },
        { "lobby.count.one", "{0} player" },
        { "lobby.count.other", "{0} players" },
        { "lobby.subtitle", "Friends on the same LAN can see this room. Start once everyone is here" },
        { "lobby.player", "Player" },
        { "lobby.ready", "Everyone's here. Ready to start" },
        { "lobby.waitingForHost", "Waiting for the host to start" },
        { "lobby.waitingOrBot", "Waiting for players, or add a bot to start" },
        { "lobby.addBot", "Add Bot" },
        { "lobby.quit", "Leave" },
        { "lobby.start", "Start" },
        { "lobby.kick", "Kick" },
        { "lobby.roleHost", "Host" },
        { "lobby.roleYou", "You" },
        { "lobby.bot", "Bot" },
        { "lobby.hostFailed", "Could not host the room. Port {0} may already be in use" },
        { "lobby.id", "UNIT ID" },
        { "lobby.action", "ACTIONS" },
        { "lobby.member", "Member" },
        { "lobby.broadcastOn", "LAN Broadcast Active" },
        { "lobby.roomLink", "Room Link Established" },
        { "lobby.hostConsole", "Host Console" },
        { "lobby.memberView", "Member View" },
        { "lobby.capacity", "Slots {0}/{1}" },
        { "lobby.inProgress", "Match in progress. Press Esc to return to battle" },
        { "lobby.resume", "Resume" },
        { "lobby.leaveRoom", "Leave Room" },
        { "lobby.escHint", "Hide Lobby" },
        { "player.defaultHostName", "Host" },
        { "bot.name", "Bot {0}" },
        { "room.defaultName", "{0}'s Room" },

        // Scoreboard
        { "score.title", "Scoreboard" },
        { "score.subtitle", "Ranked by kills, then survivals — fewer deaths ranks higher" },
        { "score.rank", "Rank" },
        { "score.player", "Player" },
        { "score.kills", "Kills" },
        { "score.deaths", "Deaths" },
        { "score.survivals", "Survivals" },
        { "score.close", "Back" },
        { "score.playerFallback", "Player {0}" },
        { "score.liveSync", "LIVE SYNC" },
        { "score.round", "ROUND {0}" },
        { "score.leaderTag", "TOP COMMANDER" },
        { "score.leaderKills", "{0} K" },
        // Footer keycap legends use score.tabHint / score.escHint.
        { "score.tabHint", "Hold to view" },
        { "score.escHint", "Close panel" },
        { "topbar.lobby", "Player list" },
        { "topbar.scoreboard", "Scoreboard (hold Tab to view)" },
    };

    // 新增语种时在这里补一张文本表，并在 Supported / NativeNames 里登记。
    private static readonly Dictionary<GameLanguage, Dictionary<string, string>> Tables = new()
    {
        { GameLanguage.Chinese, Chinese },
        { GameLanguage.English, English },
    };
}
