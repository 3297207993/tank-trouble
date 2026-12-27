using Godot;

namespace TankTrouble;

/// <summary>
/// 设置持久化：替代 Unity 的 PlayerPrefs，统一写入 user://settings.cfg。
/// 键名沿用原项目的 tank.* 命名，便于对照排查。
/// </summary>
public static class SettingsStore
{
    private const string Section = "tank";

    /// <summary>配置文件路径。测试时可改成独立的 user:// 文件，避免改动玩家设置。</summary>
    public static string SettingsPath { get; private set; } = "user://settings.cfg";

    private static ConfigFile _config;
    private static bool _loaded;

    private static ConfigFile Config
    {
        get
        {
            if (!_loaded) Load();
            return _config;
        }
    }

    private static void Load()
    {
        _config = new ConfigFile();
        // 文件不存在时返回 NotFound；后续写入时会自动创建。
        _config.Load(SettingsPath);
        _loaded = true;
    }

    /// <summary>把存储切到另一个文件并重新读取，供自动化测试隔离环境使用。</summary>
    public static void UsePath(string path)
    {
        SettingsPath = path;
        _loaded = false;
    }

    /// <summary>丢弃缓存并从磁盘重新读取。</summary>
    public static void Reload()
    {
        _loaded = false;
    }

    public static string GetString(string key, string defaultValue)
    {
        Variant value = Config.GetValue(Section, key, defaultValue);
        return value.VariantType == Variant.Type.String ? value.AsString() : defaultValue;
    }

    public static int GetInt(string key, int defaultValue)
    {
        Variant value = Config.GetValue(Section, key, defaultValue);
        return value.VariantType == Variant.Type.Int ? (int)value.AsInt64() : defaultValue;
    }

    public static void SetString(string key, string value)
    {
        Config.SetValue(Section, key, value);
        Config.Save(SettingsPath);
    }

    public static void SetInt(string key, int value)
    {
        Config.SetValue(Section, key, value);
        Config.Save(SettingsPath);
    }
}
