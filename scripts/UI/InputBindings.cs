using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>玩家的操作项。新增操作时在枚举末尾追加，并补上默认键。</summary>
public enum GameAction
{
    Forward,
    Backward,
    TurnLeft,
    TurnRight,
    TurretLeft,
    TurretRight,
    Fire,
}

/// <summary>
/// 一个可绑定的按键：键盘键或鼠标键。Esc 和空绑定不能拿来当操作键。
/// </summary>
public readonly struct BindKey : IEquatable<BindKey>
{
    public enum Kind
    {
        None,
        Keyboard,
        Mouse,
    }

    public readonly Kind Type;
    public readonly Key Key;
    public readonly MouseButton MouseButton;

    private BindKey(Kind type, Key key, MouseButton mouseButton)
    {
        Type = type;
        Key = key;
        MouseButton = mouseButton;
    }

    public static BindKey None => default;

    public static BindKey FromKey(Key key)
    {
        Key clean = StripModifiers(key);
        return clean == Key.None ? None : new BindKey(Kind.Keyboard, clean, MouseButton.None);
    }

    public static BindKey FromMouse(MouseButton button)
    {
        // 滚轮和侧键不作为可绑定操作键，保持和原项目 Mouse0~2 的范围一致。
        if (button != MouseButton.Left && button != MouseButton.Right && button != MouseButton.Middle)
            return None;
        return new BindKey(Kind.Mouse, Key.None, button);
    }

    public bool IsNone => Type == Kind.None;

    public bool IsBindable
    {
        get
        {
            if (Type == Kind.Keyboard) return Key != Key.None && Key != Key.Escape;
            if (Type == Kind.Mouse) return MouseButton != MouseButton.None && MouseButton != MouseButton.WheelUp &&
                                       MouseButton != MouseButton.WheelDown && MouseButton != MouseButton.WheelLeft &&
                                       MouseButton != MouseButton.WheelRight;
            return false;
        }
    }

    /// <summary>把 InputEventKey 的 Keycode 去掉修饰键位，得到纯键码。</summary>
    public static Key StripModifiers(Key key)
    {
        return (Key)((uint)key & (uint)KeyModifierMask.CodeMask);
    }

    /// <summary>读取键盘事件对应的按键（优先 Keycode，拿不到时退回 PhysicalKeycode）。</summary>
    public static BindKey FromKeyEvent(InputEventKey evt)
    {
        Key code = StripModifiers(evt.Keycode);
        if (code == Key.None) code = StripModifiers(evt.PhysicalKeycode);
        return FromKey(code);
    }

    public bool IsHeldNow()
    {
        return Type switch
        {
            Kind.Keyboard => Input.IsKeyPressed(Key),
            Kind.Mouse => Input.IsMouseButtonPressed(MouseButton),
            _ => false,
        };
    }

    public bool MatchesEvent(InputEvent evt)
    {
        if (Type == Kind.Keyboard && evt is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
            return FromKeyEvent(keyEvent) == this;
        if (Type == Kind.Mouse && evt is InputEventMouseButton mouseEvent && mouseEvent.Pressed)
            return FromMouse(mouseEvent.ButtonIndex) == this;
        return false;
    }

    public string Serialize()
    {
        return Type switch
        {
            Kind.Keyboard => "Key:" + Key,
            Kind.Mouse => "Mouse:" + MouseButton,
            _ => string.Empty,
        };
    }

    public static bool TryParse(string text, out BindKey key)
    {
        key = None;
        if (string.IsNullOrEmpty(text)) return false;

        if (text.StartsWith("Key:", StringComparison.Ordinal))
        {
            if (!Enum.TryParse(text.Substring(4), out Key parsed)) return false;
            key = FromKey(parsed);
            return key.IsBindable;
        }

        if (text.StartsWith("Mouse:", StringComparison.Ordinal))
        {
            if (!Enum.TryParse(text.Substring(6), out MouseButton parsed)) return false;
            key = FromMouse(parsed);
            return key.IsBindable;
        }

        return false;
    }

    public bool Equals(BindKey other) => Type == other.Type && Key == other.Key && MouseButton == other.MouseButton;
    public override bool Equals(object obj) => obj is BindKey other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Type, Key, MouseButton);
    public static bool operator ==(BindKey a, BindKey b) => a.Equals(b);
    public static bool operator !=(BindKey a, BindKey b) => !a.Equals(b);
    public override string ToString() => Serialize();
}

/// <summary>
/// 按键绑定：每个操作对应一个可修改的按键，绑定结果存设置文件。
/// 主菜单的设置面板负责改绑；游戏内通过 IsHeld 读取。
/// </summary>
public static class InputBindings
{
    private const string PrefsKeyPrefix = "tank.input.";

    private static readonly GameAction[] AllActions =
    {
        GameAction.Forward,
        GameAction.Backward,
        GameAction.TurnLeft,
        GameAction.TurnRight,
        GameAction.TurretLeft,
        GameAction.TurretRight,
        GameAction.Fire,
    };

    private static readonly Dictionary<GameAction, BindKey> DefaultKeys = new()
    {
        { GameAction.Forward, BindKey.FromKey(Key.W) },
        { GameAction.Backward, BindKey.FromKey(Key.S) },
        { GameAction.TurnLeft, BindKey.FromKey(Key.A) },
        { GameAction.TurnRight, BindKey.FromKey(Key.D) },
        { GameAction.TurretLeft, BindKey.FromKey(Key.Comma) },
        { GameAction.TurretRight, BindKey.FromKey(Key.Period) },
        { GameAction.Fire, BindKey.FromKey(Key.Space) },
    };

    private static readonly Dictionary<GameAction, BindKey> Keys = new();
    private static bool _initialized;

    /// <summary>设置面板按这个顺序生成按键行。</summary>
    public static IReadOnlyList<GameAction> Actions => AllActions;

    /// <summary>Esc 留给关闭界面，None 表示未绑定，都不能拿来当操作键。</summary>
    public static bool IsBindable(BindKey key) => key.IsBindable;

    /// <summary>Esc 留给关闭界面，None 表示未绑定，都不能拿来当操作键。</summary>
    public static bool IsBindable(Key key) => BindKey.FromKey(key).IsBindable;

    public static BindKey GetDefaultKey(GameAction action) => DefaultKeys[action];

    public static BindKey GetKey(GameAction action)
    {
        EnsureInitialized();
        return Keys[action];
    }

    /// <summary>丢弃缓存并从设置文件重新读取。</summary>
    public static void ReloadFromStorage()
    {
        _initialized = false;
        Keys.Clear();
        EnsureInitialized();
    }

    /// <summary>
    /// 改绑一个操作。新键已被其他操作占用时，两者互换，保证一个按键只触发一个操作。
    /// </summary>
    public static void SetKey(GameAction action, BindKey key)
    {
        if (!IsBindable(key)) return;
        EnsureInitialized();

        BindKey previousKey = Keys[action];
        if (previousKey == key) return;

        foreach (GameAction other in AllActions)
        {
            if (other == action || Keys[other] != key) continue;
            Keys[other] = previousKey;
            Save(other);
            break;
        }

        Keys[action] = key;
        Save(action);
    }

    public static void ResetToDefaults()
    {
        EnsureInitialized();
        foreach (GameAction action in AllActions)
        {
            Keys[action] = DefaultKeys[action];
            Save(action);
        }
    }

    public static bool IsHeld(GameAction action) => GetKey(action).IsHeldNow();

    private static void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        foreach (GameAction action in AllActions)
        {
            string saved = SettingsStore.GetString(PrefsKeyPrefix + action, string.Empty);
            Keys[action] = BindKey.TryParse(saved, out BindKey key) ? key : DefaultKeys[action];
        }
    }

    private static void Save(GameAction action)
    {
        SettingsStore.SetString(PrefsKeyPrefix + action, Keys[action].Serialize());
    }

    /// <summary>把绑定键转成界面上的短名字，常见按键比枚举名更直观。</summary>
    public static string GetDisplayName(BindKey key)
    {
        if (key.Type == BindKey.Kind.None) return "—";
        if (key.Type == BindKey.Kind.Mouse)
        {
            return key.MouseButton switch
            {
                MouseButton.Left => Localization.Get("key.mouseLeft"),
                MouseButton.Right => Localization.Get("key.mouseRight"),
                MouseButton.Middle => Localization.Get("key.mouseMiddle"),
                _ => key.MouseButton.ToString(),
            };
        }

        return key.Key switch
        {
            Key.Space => Localization.Get("key.space"),
            Key.Comma => ",",
            Key.Period => ".",
            Key.Slash => "/",
            Key.Backslash => "\\",
            Key.Semicolon => ";",
            Key.Apostrophe => "'",
            Key.Bracketleft => "[",
            Key.Bracketright => "]",
            Key.Minus => "-",
            Key.Equal => "=",
            Key.Quoteleft => "`",
            Key.Up => "↑",
            Key.Down => "↓",
            Key.Left => "←",
            Key.Right => "→",
            Key.Enter => "Enter",
            Key.KpEnter => "Num Enter",
            Key.Key0 => "0",
            Key.Key1 => "1",
            Key.Key2 => "2",
            Key.Key3 => "3",
            Key.Key4 => "4",
            Key.Key5 => "5",
            Key.Key6 => "6",
            Key.Key7 => "7",
            Key.Key8 => "8",
            Key.Key9 => "9",
            Key.Kp0 => "Num 0",
            Key.Kp1 => "Num 1",
            Key.Kp2 => "Num 2",
            Key.Kp3 => "Num 3",
            Key.Kp4 => "Num 4",
            Key.Kp5 => "Num 5",
            Key.Kp6 => "Num 6",
            Key.Kp7 => "Num 7",
            Key.Kp8 => "Num 8",
            Key.Kp9 => "Num 9",
            _ => key.Key.ToString(),
        };
    }
}
