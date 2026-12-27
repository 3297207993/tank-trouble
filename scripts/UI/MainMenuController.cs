using System;
using System.Collections.Generic;
using Godot;

namespace TankTrouble;

/// <summary>
/// 开始菜单：界面布局定义在 scenes/MainMenu.tscn，本脚本只负责按钮绑定、语言切换与设置面板联动。
/// 对应原项目 StartViewManager + StartSceneControler。
/// </summary>
public partial class MainMenuController : Control
{
    private Button _newRoomButton;
    private Button _joinRoomButton;
    private Button _settingsButton;
    private Button _languageButton;
    private Button _quitButton;
    private Control _languageOptionsMargin;
    private readonly List<(GameLanguage Language, Button Button)> _languageOptionButtons = new();
    private SettingsOverlay _settings;
    private bool _languageOptionsOpen;

    public SettingsOverlay SettingsPanel => _settings;

    public override void _Ready()
    {
        _newRoomButton = GetNode<Button>("%NewRoom");
        _joinRoomButton = GetNode<Button>("%JoinRoom");
        _settingsButton = GetNode<Button>("%Settings");
        _languageButton = GetNode<Button>("%Language");
        _quitButton = GetNode<Button>("%Quit");
        _languageOptionsMargin = GetNode<Control>("%LanguageOptionsMargin");
        _settings = GetNode<SettingsOverlay>("%SettingsOverlay");

        _newRoomButton.Pressed += OnNewRoomPressed;
        _joinRoomButton.Pressed += OnJoinRoomPressed;
        _settingsButton.Pressed += OpenSettings;
        _languageButton.Pressed += ToggleLanguageOptions;
        _quitButton.Pressed += OnQuitPressed;

        // 语言选项在场景里预置为按钮，后续新增语种时在 MainMenu.tscn 里复制一个按钮并在这里登记即可。
        Button chinese = GetNode<Button>("%Language_Chinese");
        Button english = GetNode<Button>("%Language_English");
        chinese.Pressed += () => SelectLanguage(GameLanguage.Chinese);
        english.Pressed += () => SelectLanguage(GameLanguage.English);
        _languageOptionButtons.Add((GameLanguage.Chinese, chinese));
        _languageOptionButtons.Add((GameLanguage.English, english));

        Localization.LanguageChanged += RefreshTexts;
        RefreshTexts();
    }

    public override void _ExitTree()
    {
        Localization.LanguageChanged -= RefreshTexts;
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

    private void ToggleLanguageOptions()
    {
        SetLanguageOptionsOpen(!_languageOptionsOpen);
    }

    private void SetLanguageOptionsOpen(bool open)
    {
        _languageOptionsOpen = open;
        _languageOptionsMargin.Visible = open;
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
        // 主题里预置了链接按钮的几种状态变体：普通 / 展开高亮 / 语言未选中 / 语言选中。
        _languageButton.ThemeTypeVariation = _languageOptionsOpen ? "MenuLinkExpandedButton" : "MenuLinkButton";
        foreach ((GameLanguage language, Button button) in _languageOptionButtons)
        {
            bool selected = language == Localization.Current;
            button.ThemeTypeVariation = selected ? "LinkLanguageSelectedButton" : "LinkLanguageButton";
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
