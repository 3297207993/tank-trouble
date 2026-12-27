using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 开始菜单：把按钮接到场景切换，并负责语言选择和设置面板。
/// 对应原项目 StartViewManager + StartSceneControler；UI 用 Godot Control 在代码里构建，
/// 版式与配色沿用 StartView.uxml / StartView.uss。
/// </summary>
public partial class MainMenuController : Control
{
    private Button _newRoomButton;
    private Button _joinRoomButton;
    private Button _settingsButton;
    private Button _languageButton;
    private Button _quitButton;
    private VBoxContainer _languageOptions;
    private readonly List<(GameLanguage Language, Button Button)> _languageOptionButtons = new();
    private SettingsOverlay _settings;
    private bool _languageOptionsOpen;

    public SettingsOverlay SettingsPanel => _settings;

    public override void _Ready()
    {
        Name = "MainMenu";
        Theme = UiKit.CreateTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildUi();
        Localization.LanguageChanged += RefreshTexts;
        RefreshTexts();
    }

    public override void _ExitTree()
    {
        Localization.LanguageChanged -= RefreshTexts;
    }

    private void BuildUi()
    {
        // 封面背景：全屏铺满并裁掉多余部分，不变形。
        var background = new TextureRect
        {
            Name = "StartBg",
            Texture = UiKit.LoadTexture("res://assets/ui/start_bg.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(background);
        UiKit.Fill(background);

        // 菜单贴左下角：左边距 72，下边距 48。
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(margin);
        UiKit.Fill(margin);
        margin.AddThemeConstantOverride("margin_left", 72);
        margin.AddThemeConstantOverride("margin_bottom", 48);

        var menu = new VBoxContainer
        {
            Name = "Menu",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            SizeFlagsVertical = SizeFlags.ShrinkEnd,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        menu.AddThemeConstantOverride("separation", 8);
        margin.AddChild(menu);

        _newRoomButton = UiKit.LinkButton("", 26, 260, 44, UiKit.Amber, new Color(252f / 255f, 214f / 255f, 140f / 255f), UiKit.Amber, true);
        _newRoomButton.Name = "NewRoom";
        _newRoomButton.Pressed += OnNewRoomPressed;
        menu.AddChild(_newRoomButton);

        _joinRoomButton = UiKit.LinkButton("", 26, 260, 44, UiKit.TextSoft, UiKit.AmberLight, UiKit.Amber, true);
        _joinRoomButton.Name = "JoinRoom";
        _joinRoomButton.Pressed += OnJoinRoomPressed;
        menu.AddChild(_joinRoomButton);

        _settingsButton = UiKit.LinkButton("", 26, 260, 44, UiKit.TextSoft, UiKit.AmberLight, UiKit.Amber, true);
        _settingsButton.Name = "Settings";
        _settingsButton.Pressed += OpenSettings;
        menu.AddChild(_settingsButton);

        _languageButton = UiKit.LinkButton("", 26, 260, 44, UiKit.TextSoft, UiKit.AmberLight, UiKit.Amber, true);
        _languageButton.Name = "Language";
        _languageButton.Pressed += ToggleLanguageOptions;
        menu.AddChild(_languageButton);

        _languageOptions = new VBoxContainer
        {
            Name = "LanguageOptions",
            Visible = false,
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _languageOptions.AddThemeConstantOverride("separation", 2);
        menu.AddChild(UiKit.Margin(_languageOptions, 0, 0, 0, 6));

        BuildLanguageOptions();

        _quitButton = UiKit.LinkButton("", 26, 260, 44, new Color(UiKit.Text.R, UiKit.Text.G, UiKit.Text.B, 0.45f), UiKit.TextSoft, UiKit.TextSoft, true);
        _quitButton.Name = "Quit";
        _quitButton.Pressed += OnQuitPressed;
        menu.AddChild(_quitButton);

        _settings = new SettingsOverlay { Name = "SettingsOverlay" };
        AddChild(_settings);
        _settings.Closed += OnSettingsClosed;
    }

    private void BuildLanguageOptions()
    {
        foreach (Node child in _languageOptions.GetChildren())
        {
            _languageOptions.RemoveChild(child);
            child.QueueFree();
        }
        _languageOptionButtons.Clear();

        foreach (GameLanguage language in Localization.SupportedLanguages)
        {
            GameLanguage captured = language;
            Button option = UiKit.LinkButton(Localization.GetNativeLanguageName(language), 21, 220, 36,
                new Color(UiKit.Text.R, UiKit.Text.G, UiKit.Text.B, 0.65f), new Color(252f / 255f, 214f / 255f, 140f / 255f), UiKit.Amber, false);
            option.Name = "Language_" + language;
            option.Pressed += () => SelectLanguage(captured);
            _languageOptions.AddChild(UiKit.Margin(option, 24, 0, 0, 0));
            _languageOptionButtons.Add((language, option));
        }
    }

    private void OnNewRoomPressed()
    {
        NetworkSession.Instance.Leave();
        GetTree().ChangeSceneToFile("res://scenes/HostGame.tscn");
    }

    private void OnJoinRoomPressed()
    {
        NetworkSession.Instance.Leave();
        GetTree().ChangeSceneToFile("res://scenes/JoinRoom.tscn");
    }

    private void OnQuitPressed()
    {
        GetTree().Quit();
    }

    private void OpenSettings()
    {
        SetLanguageOptionsOpen(false);
        _settings.Open();
    }

    private void OnSettingsClosed()
    {
        // 关闭设置后回到主菜单；焦点不参与键盘操作，避免空格/回车误触。
    }

    private void ToggleLanguageOptions()
    {
        SetLanguageOptionsOpen(!_languageOptionsOpen);
    }

    private void SetLanguageOptionsOpen(bool open)
    {
        _languageOptionsOpen = open;
        _languageOptions.Visible = open;
        RefreshLanguageState();
    }

    private void SelectLanguage(GameLanguage language)
    {
        Localization.SetLanguage(language);
        SetLanguageOptionsOpen(false);
        RefreshLanguageState();
    }

    private void RefreshLanguageState()
    {
        _languageButton.AddThemeColorOverride("font_color", _languageOptionsOpen ? UiKit.AmberLight : UiKit.TextSoft);
        foreach ((GameLanguage language, Button button) in _languageOptionButtons)
        {
            bool selected = language == Localization.Current;
            button.AddThemeColorOverride("font_color", selected ? UiKit.Amber : new Color(UiKit.Text.R, UiKit.Text.G, UiKit.Text.B, 0.65f));
            button.AddThemeColorOverride("font_hover_color", selected ? UiKit.AmberLight : new Color(252f / 255f, 214f / 255f, 140f / 255f));
        }
    }

    private void RefreshTexts()
    {
        _newRoomButton.Text = Localization.Get("menu.newRoom");
        _joinRoomButton.Text = Localization.Get("menu.joinRoom");
        _quitButton.Text = Localization.Get("menu.quit");
        _languageButton.Text = Localization.Format("menu.language", Localization.CurrentLanguageName);
        _settingsButton.Text = Localization.Get("menu.settings");

        foreach ((GameLanguage language, Button button) in _languageOptionButtons)
            button.Text = Localization.GetNativeLanguageName(language);

        RefreshLanguageState();
        _settings?.RefreshAll();
    }

    public override void _Input(InputEvent evt)
    {
        if (_settings == null || !_settings.IsOpen) return;

        if (evt is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo
            && BindKey.StripModifiers(keyEvent.Keycode) == Key.Escape)
        {
            // 改绑中 Esc 只取消改绑；下拉开着时 Esc 只收起列表；否则关闭设置面板。
            if (_settings.IsCapturing) _settings.StopCapture();
            else if (_settings.IsDropdownOpen) _settings.CloseDropdown();
            else _settings.Close();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_settings.TryHandleCaptureInput(evt))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // 点下拉列表以外的地方先收起分辨率列表，不影响被点的控件。
        if (_settings.IsDropdownOpen && evt is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mouseEvent)
        {
            if (!_settings.IsPointInDropdownArea(mouseEvent.Position))
                _settings.CloseDropdown();
        }
    }
}
