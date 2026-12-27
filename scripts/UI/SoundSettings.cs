using System;
using Godot;

namespace TankTrouble;

/// <summary>
/// 声音设置：主音量百分比（0~100），存设置文件。
/// 主菜单的设置面板负责修改；改动后立即写入 Master 总线，启动时自动读取并应用。
/// </summary>
public static class SoundSettings
{
    private const string VolumePrefsKey = "tank.sound.volume";

    public const int MinVolumePercent = 0;
    public const int MaxVolumePercent = 100;
    public const int DefaultVolumePercent = 100;

    private static bool _initialized;
    private static int _volumePercent;

    /// <summary>主音量百分比（0~100），设置面板显示这个值。</summary>
    public static int VolumePercent
    {
        get
        {
            EnsureInitialized();
            return _volumePercent;
        }
    }

    /// <summary>主音量（0~1）。</summary>
    public static float Volume => VolumePercent / 100f;

    /// <summary>修改主音量：自动夹到 0~100，保存并立即生效。</summary>
    public static void SetVolumePercent(int percent)
    {
        EnsureInitialized();
        percent = Mathf.Clamp(percent, MinVolumePercent, MaxVolumePercent);
        if (_volumePercent == percent)
        {
            Apply();
            return;
        }

        _volumePercent = percent;
        SettingsStore.SetInt(VolumePrefsKey, _volumePercent);
        Apply();
    }

    public static void ResetToDefaults()
    {
        SetVolumePercent(DefaultVolumePercent);
    }

    /// <summary>把当前音量写入 Master 总线，影响游戏里所有声音。</summary>
    public static void Apply()
    {
        EnsureInitialized();
        int bus = AudioServer.GetBusIndex("Master");
        if (bus < 0) return;

        float volume = Volume;
        AudioServer.SetBusMute(bus, volume <= 0.0001f);
        if (volume > 0.0001f)
            AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(volume));
    }

    /// <summary>重新读取存档并应用，启动时调用。</summary>
    public static void ApplyOnStartup()
    {
        _initialized = false;
        EnsureInitialized();
        Apply();
    }

    /// <summary>测试切换存储路径后重新读取。</summary>
    public static void ReloadFromStorage()
    {
        _initialized = false;
        EnsureInitialized();
    }

    private static void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;
        _volumePercent = Mathf.Clamp(
            SettingsStore.GetInt(VolumePrefsKey, DefaultVolumePercent),
            MinVolumePercent,
            MaxVolumePercent);
    }
}
