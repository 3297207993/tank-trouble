using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 设置面板：界面布局定义在 scenes/ui/SettingsOverlay.tscn，本脚本只负责按键改绑、音量、
/// 分辨率下拉与显示模式切换。改绑时的按键捕获与面板开关由 MainMenuController 统一处理。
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
    private PackedScene _resolutionOptionScene;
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
        _scrim = GetNode<ColorRect>("%Scrim");
        _title = GetNode<Label>("%Title");
        _subtitle = GetNode<Label>("%Subtitle");
        _controlsTitle = GetNode<Label>("%ControlsTitle");
        _hint = GetNode<Label>("%Hint");
        _resetButton = GetNode<Button>("%ResetSettings");
        _closeButton = GetNode<Button>("%CloseSettings");

        foreach (GameAction action in InputBindings.Actions)
        {
            _bindingLabels[action] = GetNode<Label>($"%Action_{action}");
            Button button = GetNode<Button>($"%Key_{action}");
            _bindingButtons[action] = button;
            GameAction captured = action;
            button.Pressed += () => BeginCapture(captured);
        }

        _audioTitle = GetNode<Label>("%AudioTitle");
        _volumeLabel = GetNode<Label>("%VolumeLabel");
        _volumeSlider = GetNode<HSlider>("%VolumeSlider");
        _volumeValue = GetNode<Label>("%VolumeValue");
        _displayTitle = GetNode<Label>("%DisplayTitle");
        _resolutionLabel = GetNode<Label>("%ResolutionLabel");
        _resolutionButton = GetNode<Button>("%ResolutionDropdown");
        _displayModeLabel = GetNode<Label>("%DisplayModeLabel");
        _fullscreenButton = GetNode<Button>("%FullscreenToggle");

        _dropdownPopup = GetNode<PanelContainer>("%ResolutionOptions");
        _dropdownScroll = GetNode<ScrollContainer>("%ResolutionScroll");
        _dropdownOptions = GetNode<VBoxContainer>("%ResolutionList");
        _resolutionOptionScene = GD.Load<PackedScene>("res://scenes/ui/ResolutionOption.tscn");

        _resolutionButton.Pressed += ToggleDropdown;
        _fullscreenButton.Pressed += OnFullscreenPressed;
        _resetButton.Pressed += ResetAll;
        _closeButton.Pressed += Close;
        _scrim.GuiInput += OnScrimGuiInput;

        _volumeSlider.MinValue = SoundSettings.MinVolumePercent;
        _volumeSlider.MaxValue = SoundSettings.MaxVolumePercent;
        _volumeSlider.Step = 1;
        _volumeSlider.ValueChanged += OnVolumeSliderChanged;

        RefreshAll();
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
            pair.Value.ThemeTypeVariation = capturing ? "KeyButtonCapturing" : "KeyButton";
        }

        _hint.Text = Localization.Get(_capturingAction.HasValue ? "settings.capturingHint" : "settings.hint");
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
        _resolutionButton.Text = DisplaySettings.Resolution + " ▼";
        _fullscreenButton.Text = Localization.Get(DisplaySettings.Fullscreen ? "settings.fullscreen" : "settings.windowed");
        _resolutionButton.ThemeTypeVariation = _dropdownOpen ? "KeyButtonOpen" : "KeyButton";
        _fullscreenButton.ThemeTypeVariation = "KeyButton";
        RefreshResolutionOptionStyles();
    }

    private void RefreshResolutionOptionStyles()
    {
        foreach (KeyValuePair<DisplayResolution, Button> pair in _resolutionOptionButtons)
        {
            bool selected = pair.Key.Equals(DisplaySettings.Resolution);
            pair.Value.ThemeTypeVariation = selected ? "ResolutionOptionSelectedButton" : "ResolutionOptionButton";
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
        _resolutionButton.ThemeTypeVariation = "KeyButton";
    }

    private void SetDropdownOpen(bool open)
    {
        if (open)
        {
            StopCapture();
            BuildResolutionOptions();
            _dropdownOpen = true;
            _dropdownPopup.Visible = true;
            _resolutionButton.ThemeTypeVariation = "KeyButtonOpen";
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
            var option = _resolutionOptionScene.Instantiate<Button>();
            option.Name = $"Resolution_{resolution.Width}x{resolution.Height}";
            option.Text = resolution.ToString();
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
        if (_capturingAction.HasValue) _capturingAction = null;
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
