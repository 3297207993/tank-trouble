using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 主菜单的设置面板：按键设置、主音量、分辨率与全屏。
/// 对应原项目 StartView.uxml 里的 settingsOverlay + StartViewManager 中的设置逻辑。
/// 改绑时的按键捕获与面板开关由 MainMenuController 统一处理。
/// </summary>
public partial class SettingsOverlay : Control
{
    private static readonly Dictionary<GameAction, string> ActionTextKeys = new()
    {
        { GameAction.Forward, "settings.action.forward" },
        { GameAction.Backward, "settings.action.backward" },
        { GameAction.TurnLeft, "settings.action.turnLeft" },
        { GameAction.TurnRight, "settings.action.turnRight" },
        { GameAction.TurretLeft, "settings.action.turretLeft" },
        { GameAction.TurretRight, "settings.action.turretRight" },
        { GameAction.Fire, "settings.action.fire" },
    };

    private const string DropdownArrow = "▼";

    public event Action Closed;

    private ColorRect _scrim;
    private Label _title;
    private Label _subtitle;
    private Label _controlsTitle;
    private Label _hint;
    private Button _resetButton;
    private Button _closeButton;

    private readonly Dictionary<GameAction, Label> _bindingLabels = new();
    private readonly Dictionary<GameAction, Button> _bindingButtons = new();

    private Label _audioTitle;
    private Label _volumeLabel;
    private HSlider _volumeSlider;
    private Label _volumeValue;

    private Label _displayTitle;
    private Label _resolutionLabel;
    private Button _resolutionButton;
    private Label _displayModeLabel;
    private Button _fullscreenButton;

    private PanelContainer _dropdownPopup;
    private ScrollContainer _dropdownScroll;
    private VBoxContainer _dropdownOptions;
    private readonly Dictionary<DisplayResolution, Button> _resolutionOptionButtons = new();
    private Button _selectedResolutionOption;

    private GameAction? _capturingAction;
    private ulong _captureStartFrame;
    private bool _dropdownOpen;
    private bool _updatingUi;

    public bool IsOpen => Visible;
    public bool IsCapturing => _capturingAction.HasValue;
    public bool IsDropdownOpen => _dropdownOpen;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        _scrim = new ColorRect
        {
            Name = "Scrim",
            Color = new Color(6f / 255f, 11f / 255f, 20f / 255f, 0.62f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        AddChild(_scrim);
        UiKit.Fill(_scrim);
        _scrim.GuiInput += OnScrimGuiInput;

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(center);
        UiKit.Fill(center);

        var card = new PanelContainer
        {
            Name = "Card",
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(920f, 0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        card.AddThemeStyleboxOverride("panel", UiKit.Box(new Color(13f / 255f, 23f / 255f, 39f / 255f, 0.96f), 18,
            new Color(1f, 1f, 1f, 0.10f), 1, 38, 24, 38, 20));
        center.AddChild(card);

        var body = UiKit.VBox(0);
        card.AddChild(body);

        _title = UiKit.Label("", 32, UiKit.Text);
        body.AddChild(_title);

        _subtitle = UiKit.Label("", 17, UiKit.TextMuted);
        body.AddChild(UiKit.Margin(_subtitle, 0, 0, 0, 10));

        var columns = UiKit.HBox(44);
        body.AddChild(columns);

        // ---- 左列：按键设置 ----
        var controlsColumn = UiKit.VBox(0);
        controlsColumn.CustomMinimumSize = new Vector2(390f, 0f);
        controlsColumn.SizeFlagsHorizontal = SizeFlags.Fill;
        columns.AddChild(controlsColumn);

        _controlsTitle = UiKit.Label("", 22, UiKit.AmberLight);
        controlsColumn.AddChild(UiKit.Margin(_controlsTitle, 0, 0, 0, 6));

        var bindingRows = UiKit.VBox(6);
        controlsColumn.AddChild(bindingRows);
        foreach (GameAction action in InputBindings.Actions)
        {
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(0f, 40f), MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 0);

            var label = UiKit.Label(action.ToString(), 21, UiKit.TextSoft);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(label);

            var button = new Button
            {
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(170f, 36f),
            };
            button.Name = "Key_" + action;
            button.AddThemeFontSizeOverride("font_size", 20);
            GameAction captured = action;
            button.Pressed += () => BeginCapture(captured);
            row.AddChild(button);

            bindingRows.AddChild(row);
            _bindingLabels[action] = label;
            _bindingButtons[action] = button;
        }

        _hint = UiKit.Label("", 15, UiKit.TextFaint);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        controlsColumn.AddChild(UiKit.Margin(_hint, 0, 6, 0, 0));

        // ---- 右列：声音 + 显示 ----
        var generalColumn = UiKit.VBox(0);
        generalColumn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        columns.AddChild(generalColumn);

        _audioTitle = UiKit.Label("", 22, UiKit.AmberLight);
        generalColumn.AddChild(UiKit.Margin(_audioTitle, 0, 0, 0, 6));

        var volumeRow = new HBoxContainer { CustomMinimumSize = new Vector2(0f, 40f), MouseFilter = MouseFilterEnum.Ignore };
        _volumeLabel = UiKit.Label("", 21, UiKit.TextSoft);
        _volumeLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        volumeRow.AddChild(_volumeLabel);

        _volumeSlider = new HSlider
        {
            Name = "VolumeSlider",
            MinValue = SoundSettings.MinVolumePercent,
            MaxValue = SoundSettings.MaxVolumePercent,
            Step = 1,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(200f, 30f),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        StyleSlider();
        _volumeSlider.ValueChanged += OnVolumeSliderChanged;
        volumeRow.AddChild(_volumeSlider);

        _volumeValue = UiKit.Label("100%", 18, UiKit.TextSoft, HorizontalAlignment.Right);
        _volumeValue.CustomMinimumSize = new Vector2(64f, 0f);
        volumeRow.AddChild(_volumeValue);
        generalColumn.AddChild(UiKit.Margin(volumeRow, 0, 0, 0, 6));

        generalColumn.AddChild(UiKit.Spacer(false));

        _displayTitle = UiKit.Label("", 22, UiKit.AmberLight);
        generalColumn.AddChild(UiKit.Margin(_displayTitle, 0, 16, 0, 6));

        var displayRows = UiKit.VBox(6);
        generalColumn.AddChild(displayRows);

        var resolutionRow = new HBoxContainer { CustomMinimumSize = new Vector2(0f, 40f), MouseFilter = MouseFilterEnum.Ignore };
        _resolutionLabel = UiKit.Label("", 21, UiKit.TextSoft);
        _resolutionLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        resolutionRow.AddChild(_resolutionLabel);

        _resolutionButton = new Button
        {
            Name = "ResolutionDropdown",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(180f, 36f),
        };
        _resolutionButton.AddThemeFontSizeOverride("font_size", 20);
        _resolutionButton.Pressed += ToggleDropdown;
        resolutionRow.AddChild(_resolutionButton);
        displayRows.AddChild(resolutionRow);

        var modeRow = new HBoxContainer { CustomMinimumSize = new Vector2(0f, 40f), MouseFilter = MouseFilterEnum.Ignore };
        _displayModeLabel = UiKit.Label("", 21, UiKit.TextSoft);
        _displayModeLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        modeRow.AddChild(_displayModeLabel);

        _fullscreenButton = new Button
        {
            Name = "FullscreenToggle",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(180f, 36f),
        };
        _fullscreenButton.AddThemeFontSizeOverride("font_size", 20);
        _fullscreenButton.Pressed += OnFullscreenPressed;
        modeRow.AddChild(_fullscreenButton);
        displayRows.AddChild(modeRow);

        // ---- 底部按钮 ----
        var actions = new HBoxContainer { CustomMinimumSize = new Vector2(0f, 40f), MouseFilter = MouseFilterEnum.Ignore };
        body.AddChild(UiKit.Margin(actions, 0, 14, 0, 0));

        _resetButton = UiKit.Button("", UiKit.ButtonKind.Ghost, 21, 170, 40);
        _resetButton.Name = "ResetSettings";
        _resetButton.Pressed += ResetAll;
        actions.AddChild(_resetButton);

        actions.AddChild(UiKit.Spacer());

        _closeButton = UiKit.Button("", UiKit.ButtonKind.Primary, 21, 170, 40);
        _closeButton.Name = "CloseSettings";
        _closeButton.Pressed += Close;
        actions.AddChild(_closeButton);

        // 分辨率下拉列表：绝对定位，手动贴到分辨率按钮下方，并置于最上层。
        _dropdownPopup = new PanelContainer
        {
            Name = "ResolutionOptions",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            ZIndex = 10,
            ClipContents = true,
        };
        _dropdownPopup.AddThemeStyleboxOverride("panel", UiKit.Box(UiKit.CardDark, 8, UiKit.White016, 1, 4, 4));
        AddChild(_dropdownPopup);

        _dropdownScroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        _dropdownPopup.AddChild(_dropdownScroll);

        _dropdownOptions = UiKit.VBox(2);
        _dropdownScroll.AddChild(_dropdownOptions);

        RefreshTexts();
    }

    private void StyleSlider()
    {
        StyleBoxFlat track = UiKit.Box(new Color(1f, 1f, 1f, 0.16f), 3, null, 0, 0, 3);
        StyleBoxFlat fill = UiKit.Box(UiKit.Amber, 3, null, 0, 0, 3);
        StyleBoxFlat fillHover = UiKit.Box(UiKit.AmberLight, 3, null, 0, 0, 3);
        _volumeSlider.AddThemeStyleboxOverride("slider", track);
        _volumeSlider.AddThemeStyleboxOverride("grabber_area", fill);
        _volumeSlider.AddThemeStyleboxOverride("grabber_area_highlight", fillHover);
        _volumeSlider.AddThemeIconOverride("grabber", UiKit.Grabber);
        _volumeSlider.AddThemeIconOverride("grabber_highlight", UiKit.GrabberHover);
        _volumeSlider.AddThemeIconOverride("grabber_disabled", UiKit.Grabber);
    }

    // ======================== 开关与刷新 ========================

    public void Open()
    {
        CloseDropdown();
        StopCapture();
        Visible = true;
        RefreshAll();
    }

    public void Close()
    {
        if (!Visible) return;
        CloseDropdown();
        StopCapture();
        Visible = false;
        Closed?.Invoke();
    }

    public void RefreshAll()
    {
        RefreshTexts();
        RefreshBindingRows();
        RefreshVolumeRow();
        RefreshDisplayRows();
    }

    public void RefreshTexts()
    {
        _title.Text = Localization.Get("settings.title");
        _subtitle.Text = Localization.Get("settings.subtitle");
        _controlsTitle.Text = Localization.Get("settings.controls");
        _resetButton.Text = Localization.Get("settings.reset");
        _closeButton.Text = Localization.Get("settings.back");
        _audioTitle.Text = Localization.Get("settings.audio");
        _volumeLabel.Text = Localization.Get("settings.volume");
        _displayTitle.Text = Localization.Get("settings.display");
        _resolutionLabel.Text = Localization.Get("settings.resolution");
        _displayModeLabel.Text = Localization.Get("settings.displayMode");

        foreach (KeyValuePair<GameAction, Label> pair in _bindingLabels)
        {
            pair.Value.Text = ActionTextKeys.TryGetValue(pair.Key, out string textKey)
                ? Localization.Get(textKey)
                : pair.Key.ToString();
        }
    }

    private void RefreshBindingRows()
    {
        foreach (KeyValuePair<GameAction, Button> pair in _bindingButtons)
        {
            bool capturing = _capturingAction.HasValue && _capturingAction.Value == pair.Key;
            pair.Value.Text = capturing
                ? Localization.Get("settings.pressKey")
                : InputBindings.GetDisplayName(InputBindings.GetKey(pair.Key));
            StyleKeyButton(pair.Value, capturing, false);
        }

        _hint.Text = Localization.Get(_capturingAction.HasValue ? "settings.capturingHint" : "settings.hint");
    }

    private void StyleKeyButton(Button button, bool capturing, bool open)
    {
        if (capturing)
        {
            button.AddThemeStyleboxOverride("normal", UiKit.Box(UiKit.AmberMed, 8, UiKit.Amber, 1));
            button.AddThemeStyleboxOverride("hover", UiKit.Box(new Color(242f / 255f, 181f / 255f, 68f / 255f, 0.22f), 8, UiKit.Amber, 1));
            button.AddThemeStyleboxOverride("pressed", UiKit.Box(new Color(242f / 255f, 181f / 255f, 68f / 255f, 0.28f), 8, UiKit.Amber, 1));
            button.AddThemeStyleboxOverride("disabled", UiKit.Box(UiKit.AmberMed, 8, UiKit.Amber, 1));
            button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            button.AddThemeColorOverride("font_color", UiKit.AmberLight);
            button.AddThemeColorOverride("font_hover_color", UiKit.AmberLight);
            button.AddThemeColorOverride("font_pressed_color", UiKit.AmberLight);
        }
        else if (open)
        {
            button.AddThemeStyleboxOverride("normal", UiKit.Box(UiKit.White012, 8, new Color(250f / 255f, 205f / 255f, 120f / 255f, 0.55f), 1));
            button.AddThemeStyleboxOverride("hover", UiKit.Box(new Color(1f, 1f, 1f, 0.16f), 8, new Color(250f / 255f, 205f / 255f, 120f / 255f, 0.55f), 1));
            button.AddThemeStyleboxOverride("pressed", UiKit.Box(UiKit.White012, 8, new Color(250f / 255f, 205f / 255f, 120f / 255f, 0.55f), 1));
            button.AddThemeStyleboxOverride("disabled", UiKit.Box(UiKit.White006, 8, UiKit.White016, 1));
            button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            button.AddThemeColorOverride("font_color", UiKit.AmberLight);
            button.AddThemeColorOverride("font_hover_color", UiKit.AmberLight);
            button.AddThemeColorOverride("font_pressed_color", UiKit.AmberLight);
        }
        else
        {
            button.AddThemeStyleboxOverride("normal", UiKit.Box(UiKit.White006, 8, UiKit.White016, 1));
            button.AddThemeStyleboxOverride("hover", UiKit.Box(UiKit.White012, 8, new Color(250f / 255f, 205f / 255f, 120f / 255f, 0.55f), 1));
            button.AddThemeStyleboxOverride("pressed", UiKit.Box(UiKit.White012, 8, new Color(250f / 255f, 205f / 255f, 120f / 255f, 0.55f), 1));
            button.AddThemeStyleboxOverride("disabled", UiKit.Box(UiKit.White006, 8, UiKit.White016, 1));
            button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            button.AddThemeColorOverride("font_color", UiKit.Text);
            button.AddThemeColorOverride("font_hover_color", UiKit.AmberLight);
            button.AddThemeColorOverride("font_pressed_color", UiKit.AmberLight);
        }
    }

    private void RefreshVolumeRow()
    {
        int percent = SoundSettings.VolumePercent;
        _updatingUi = true;
        if (Mathf.Abs(_volumeSlider.Value - percent) > 0.001) _volumeSlider.Value = percent;
        _updatingUi = false;
        _volumeValue.Text = percent + "%";
    }

    public void RefreshDisplayRows()
    {
        _resolutionButton.Text = DisplaySettings.Resolution + " " + DropdownArrow;
        _fullscreenButton.Text = Localization.Get(DisplaySettings.Fullscreen ? "settings.fullscreen" : "settings.windowed");
        StyleKeyButton(_resolutionButton, false, _dropdownOpen);
        StyleKeyButton(_fullscreenButton, false, false);
        RefreshResolutionOptionStyles();
    }

    private void RefreshResolutionOptionStyles()
    {
        foreach (KeyValuePair<DisplayResolution, Button> pair in _resolutionOptionButtons)
        {
            bool selected = pair.Key.Equals(DisplaySettings.Resolution);
            StyleResolutionOption(pair.Value, selected);
        }
    }

    private static void StyleResolutionOption(Button option, bool selected)
    {
        if (selected)
        {
            option.AddThemeStyleboxOverride("normal", UiKit.Box(UiKit.AmberMed, 6));
            option.AddThemeStyleboxOverride("hover", UiKit.Box(new Color(242f / 255f, 181f / 255f, 68f / 255f, 0.24f), 6));
            option.AddThemeStyleboxOverride("pressed", UiKit.Box(UiKit.AmberMed, 6));
            option.AddThemeColorOverride("font_color", UiKit.Amber);
            option.AddThemeColorOverride("font_hover_color", UiKit.AmberLight);
        }
        else
        {
            option.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            option.AddThemeStyleboxOverride("hover", UiKit.Box(UiKit.White012, 6));
            option.AddThemeStyleboxOverride("pressed", UiKit.Box(UiKit.White012, 6));
            option.AddThemeColorOverride("font_color", UiKit.TextSoft);
            option.AddThemeColorOverride("font_hover_color", UiKit.AmberLight);
        }
    }

    // ======================== 分辨率下拉 ========================

    private void ToggleDropdown()
    {
        SetDropdownOpen(!_dropdownOpen);
    }

    public void CloseDropdown()
    {
        if (!_dropdownOpen) return;
        _dropdownOpen = false;
        _dropdownPopup.Visible = false;
        StyleKeyButton(_resolutionButton, false, false);
    }

    private void SetDropdownOpen(bool open)
    {
        if (open)
        {
            CloseCaptureWithoutRefresh();
            BuildResolutionOptions();
            _dropdownOpen = true;
            _dropdownPopup.Visible = true;
            StyleKeyButton(_resolutionButton, false, true);
            PositionDropdown();
            Callable.From(ScrollToSelectedOption).CallDeferred();
        }
        else
        {
            CloseDropdown();
        }
    }

    private void BuildResolutionOptions()
    {
        foreach (Node child in _dropdownOptions.GetChildren())
        {
            _dropdownOptions.RemoveChild(child);
            child.QueueFree();
        }
        _resolutionOptionButtons.Clear();
        _selectedResolutionOption = null;

        foreach (DisplayResolution resolution in DisplaySettings.AvailableResolutions)
        {
            DisplayResolution captured = resolution;
            var option = new Button
            {
                Name = $"Resolution_{resolution.Width}x{resolution.Height}",
                Text = resolution.ToString(),
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                CustomMinimumSize = new Vector2(0f, 32f),
                Alignment = HorizontalAlignment.Center,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            option.AddThemeFontSizeOverride("font_size", 18);
            option.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            option.Pressed += () =>
            {
                DisplaySettings.SetResolution(captured);
                CloseDropdown();
                RefreshDisplayRows();
            };
            _dropdownOptions.AddChild(option);
            _resolutionOptionButtons[resolution] = option;
            if (resolution.Equals(DisplaySettings.Resolution)) _selectedResolutionOption = option;
        }

        RefreshResolutionOptionStyles();
    }

    private void PositionDropdown()
    {
        Vector2 local = _resolutionButton.GlobalPosition - GlobalPosition;
        float height = Mathf.Min(200f, Mathf.Max(36f, _resolutionOptionButtons.Count * 34f + 8f));
        _dropdownPopup.Position = new Vector2(local.X, local.Y + _resolutionButton.Size.Y + 4f);
        _dropdownPopup.Size = new Vector2(_resolutionButton.Size.X, height);
    }

    private void ScrollToSelectedOption()
    {
        if (!_dropdownOpen || _selectedResolutionOption == null || _dropdownScroll == null) return;
        if (IsInstanceValid(_selectedResolutionOption))
            _dropdownScroll.EnsureControlVisible(_selectedResolutionOption);
    }

    /// <summary>鼠标位置（视口坐标）是否落在下拉列表或分辨率按钮上；用于点击外部时先收起列表。</summary>
    public bool IsPointInDropdownArea(Vector2 viewportPosition)
    {
        if (!_dropdownOpen) return false;
        return _dropdownPopup.GetGlobalRect().HasPoint(viewportPosition)
            || _resolutionButton.GetGlobalRect().HasPoint(viewportPosition);
    }

    // ======================== 按键改绑 ========================

    private void BeginCapture(GameAction action)
    {
        CloseDropdown();
        StopCapture();
        _capturingAction = action;
        _captureStartFrame = Engine.GetProcessFrames();
        RefreshBindingRows();
    }

    public void StopCapture()
    {
        if (!_capturingAction.HasValue) return;
        _capturingAction = null;
        RefreshBindingRows();
    }

    private void CloseCaptureWithoutRefresh()
    {
        _capturingAction = null;
        RefreshBindingRows();
    }

    /// <summary>处理键盘 / 鼠标事件完成改绑；返回 true 表示事件被消费。</summary>
    public bool TryHandleCaptureInput(InputEvent evt)
    {
        if (!_capturingAction.HasValue) return false;
        if (Engine.GetProcessFrames() <= _captureStartFrame) return false;

        if (evt is InputEventKey keyEvent)
        {
            if (!keyEvent.Pressed || keyEvent.Echo) return false;
            BindKey key = BindKey.FromKeyEvent(keyEvent);
            if (key.IsBindable)
            {
                ApplyCapturedKey(key);
                return true;
            }
            return false;
        }

        if (evt is InputEventMouseButton mouseEvent)
        {
            if (!mouseEvent.Pressed) return false;
            BindKey key = BindKey.FromMouse(mouseEvent.ButtonIndex);
            if (key.IsBindable)
            {
                ApplyCapturedKey(key);
                return true;
            }
        }
        return false;
    }

    private void ApplyCapturedKey(BindKey key)
    {
        if (!_capturingAction.HasValue) return;
        InputBindings.SetKey(_capturingAction.Value, key);
        _capturingAction = null;
        RefreshBindingRows();
    }

    // ======================== 按钮回调 ========================

    private void OnVolumeSliderChanged(double value)
    {
        if (_updatingUi) return;
        SoundSettings.SetVolumePercent(Mathf.RoundToInt((float)value));
        RefreshVolumeRow();
    }

    private void OnFullscreenPressed()
    {
        CloseDropdown();
        DisplaySettings.SetFullscreen(!DisplaySettings.Fullscreen);
        RefreshDisplayRows();
    }

    private void ResetAll()
    {
        CloseDropdown();
        StopCapture();
        InputBindings.ResetToDefaults();
        SoundSettings.ResetToDefaults();
        DisplaySettings.ResetToDefaults();
        RefreshAll();
    }

    private void OnScrimGuiInput(InputEvent evt)
    {
        if (evt is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            _scrim.AcceptEvent();
            Close();
        }
    }
}
