using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>界面上可选的分辨率，只关心宽高。</summary>
public readonly struct DisplayResolution : IEquatable<DisplayResolution>
{
    public readonly int Width;
    public readonly int Height;

    public DisplayResolution(int width, int height)
    {
        Width = width;
        Height = height;
    }

    public bool IsValid => Width > 0 && Height > 0;

    public bool Equals(DisplayResolution other) => Width == other.Width && Height == other.Height;
    public override bool Equals(object obj) => obj is DisplayResolution other && Equals(other);
    public override int GetHashCode() => (Width * 397) ^ Height;
    public override string ToString() => Width + " × " + Height;
}

/// <summary>
/// 显示设置：窗口分辨率 + 窗口/全屏，存设置文件。
/// 主菜单的设置面板负责修改；启动时自动读取并应用。
/// </summary>
public static class DisplaySettings
{
    private const string WidthPrefsKey = "tank.display.width";
    private const string HeightPrefsKey = "tank.display.height";
    private const string FullscreenPrefsKey = "tank.display.fullscreen";

    public const bool DefaultFullscreen = false;
    private const int DefaultWidth = 1920;
    private const int DefaultHeight = 1080;

    private static bool _initialized;
    private static bool _fullscreen;
    private static DisplayResolution _resolution;
    private static readonly List<DisplayResolution> AvailableResolutionsInternal = new();

    /// <summary>是否全屏。</summary>
    public static bool Fullscreen
    {
        get
        {
            EnsureInitialized();
            return _fullscreen;
        }
    }

    /// <summary>当前选择的分辨率。</summary>
    public static DisplayResolution Resolution
    {
        get
        {
            EnsureInitialized();
            return _resolution;
        }
    }

    /// <summary>可选的分辨率：去重、从小到大排好，并保证包含当前窗口分辨率。</summary>
    public static IReadOnlyList<DisplayResolution> AvailableResolutions
    {
        get
        {
            EnsureInitialized();
            return AvailableResolutionsInternal;
        }
    }

    /// <summary>切换到指定分辨率并立即应用，不在可选列表里的值会被忽略。</summary>
    public static void SetResolution(DisplayResolution value)
    {
        EnsureInitialized();
        if (!value.IsValid || !AvailableResolutionsInternal.Contains(value)) return;
        if (_resolution.Equals(value)) return;

        _resolution = value;
        Save();
        Apply();
    }

    /// <summary>切换窗口 / 全屏并立即应用。</summary>
    public static void SetFullscreen(bool value)
    {
        EnsureInitialized();
        if (_fullscreen == value) return;

        _fullscreen = value;
        Save();
        Apply();
    }

    /// <summary>恢复默认：窗口模式 + 最接近 1920×1080 的可选分辨率。</summary>
    public static void ResetToDefaults()
    {
        EnsureInitialized();
        _fullscreen = DefaultFullscreen;

        var target = new DisplayResolution(DefaultWidth, DefaultHeight);
        _resolution = AvailableResolutionsInternal.Count > 0
            ? AvailableResolutionsInternal[FindClosestIndex(AvailableResolutionsInternal, target)]
            : target;

        Save();
        Apply();
    }

    /// <summary>
    /// 按当前设置调整窗口：窗口模式为可调整大小的窗口，全屏用独占全屏并切到所选分辨率。
    /// 无头模式（自动化测试）下只改状态，不操作真实窗口。
    /// </summary>
    public static void Apply()
    {
        EnsureInitialized();
        if (IsHeadless()) return;

        if (_fullscreen)
        {
            DisplayServer.WindowSetSize(new Vector2I(_resolution.Width, _resolution.Height));
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.ExclusiveFullscreen);
            return;
        }

        if (DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Windowed)
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);

        DisplayServer.WindowSetSize(new Vector2I(_resolution.Width, _resolution.Height));

        // 窗口切到比当前屏幕更大时，往左上角收进可用区域，避免标题栏跑出屏幕。
        Vector2I screenSize = DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen());
        if (screenSize.X > 0 && screenSize.Y > 0)
        {
            int width = Mathf.Min(_resolution.Width, screenSize.X);
            int height = Mathf.Min(_resolution.Height, screenSize.Y);
            if (width != _resolution.Width || height != _resolution.Height)
                DisplayServer.WindowSetSize(new Vector2I(width, height));
        }
    }

    /// <summary>
    /// 把系统分辨率列表去重并按宽高从小到大排序，再确保包含当前窗口分辨率。
    /// 纯函数，便于单元测试。
    /// </summary>
    public static List<DisplayResolution> BuildAvailableList(
        IEnumerable<DisplayResolution> systemResolutions,
        DisplayResolution current)
    {
        var list = new List<DisplayResolution>();
        if (systemResolutions != null)
        {
            foreach (DisplayResolution item in systemResolutions)
            {
                if (!item.IsValid || list.Contains(item)) continue;
                list.Add(item);
            }
        }

        if (current.IsValid && !list.Contains(current)) list.Add(current);
        list.Sort(CompareByWidthThenHeight);
        return list;
    }

    /// <summary>在候选列表里找和 target 最接近的分辨率（宽高差之和最小），空列表返回 -1。</summary>
    public static int FindClosestIndex(IReadOnlyList<DisplayResolution> options, DisplayResolution target)
    {
        if (options == null || options.Count == 0) return -1;

        int bestIndex = 0;
        long bestScore = long.MaxValue;
        for (int i = 0; i < options.Count; i++)
        {
            long score = Math.Abs((long)options[i].Width - target.Width)
                         + Math.Abs((long)options[i].Height - target.Height);
            if (score >= bestScore) continue;
            bestScore = score;
            bestIndex = i;
        }
        return bestIndex;
    }

    private static int CompareByWidthThenHeight(DisplayResolution a, DisplayResolution b)
    {
        int result = a.Width.CompareTo(b.Width);
        return result != 0 ? result : a.Height.CompareTo(b.Height);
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

    private static bool IsHeadless() => DisplayServer.GetName() == "headless";

    private static void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        DisplayResolution current = GetCurrentWindowResolution();
        AvailableResolutionsInternal.Clear();
        AvailableResolutionsInternal.AddRange(BuildAvailableList(ReadSystemResolutions(), current));

        _fullscreen = SettingsStore.GetInt(FullscreenPrefsKey, DefaultFullscreen ? 1 : 0) != 0;

        int savedWidth = SettingsStore.GetInt(WidthPrefsKey, 0);
        int savedHeight = SettingsStore.GetInt(HeightPrefsKey, 0);
        if (savedWidth > 0 && savedHeight > 0)
        {
            var saved = new DisplayResolution(savedWidth, savedHeight);
            if (AvailableResolutionsInternal.Contains(saved) || AvailableResolutionsInternal.Count == 0)
                _resolution = saved;
            else
                // 换了显示器后存档里的分辨率可能不在列表里，选最接近的。
                _resolution = AvailableResolutionsInternal[FindClosestIndex(AvailableResolutionsInternal, saved)];
        }
        else
        {
            // 第一次启动：以当前窗口大小为准。
            _resolution = current.IsValid ? current : new DisplayResolution(DefaultWidth, DefaultHeight);
            if (AvailableResolutionsInternal.Count > 0 && !AvailableResolutionsInternal.Contains(_resolution))
                _resolution = AvailableResolutionsInternal[FindClosestIndex(AvailableResolutionsInternal, _resolution)];
        }
    }

    private static DisplayResolution GetCurrentWindowResolution()
    {
        // 无头模式（自动化测试）没有真实窗口，用项目基础视口 1280×720 作为“当前分辨率”。
        if (IsHeadless()) return new DisplayResolution(1280, 720);
        Vector2I size = DisplayServer.WindowGetSize();
        return size.X > 0 && size.Y > 0 ? new DisplayResolution(size.X, size.Y) : default;
    }

    /// <summary>
    /// Godot 没有直接枚举显示器全部模式的 API，这里用常见 16:9 / 16:10 分辨率，
    /// 按当前显示器尺寸过滤后作为可选列表；当前窗口分辨率会由 BuildAvailableList 补进去。
    /// </summary>
    private static List<DisplayResolution> ReadSystemResolutions()
    {
        var list = new List<DisplayResolution>();
        if (IsHeadless()) return list;

        Vector2I screen = DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen());
        var common = new[]
        {
            new DisplayResolution(1280, 720),
            new DisplayResolution(1280, 800),
            new DisplayResolution(1366, 768),
            new DisplayResolution(1440, 900),
            new DisplayResolution(1600, 900),
            new DisplayResolution(1680, 1050),
            new DisplayResolution(1920, 1080),
            new DisplayResolution(1920, 1200),
            new DisplayResolution(2560, 1440),
            new DisplayResolution(2560, 1600),
            new DisplayResolution(3840, 2160),
        };

        foreach (DisplayResolution item in common)
        {
            if (screen.X > 0 && screen.Y > 0 && (item.Width > screen.X || item.Height > screen.Y)) continue;
            list.Add(item);
        }

        if (screen.X > 0 && screen.Y > 0) list.Add(new DisplayResolution(screen.X, screen.Y));
        return list;
    }

    private static void Save()
    {
        SettingsStore.SetInt(WidthPrefsKey, _resolution.Width);
        SettingsStore.SetInt(HeightPrefsKey, _resolution.Height);
        SettingsStore.SetInt(FullscreenPrefsKey, _fullscreen ? 1 : 0);
    }
}
