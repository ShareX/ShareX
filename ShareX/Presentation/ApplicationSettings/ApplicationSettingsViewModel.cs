#region License Information (GPL v3)

/*
    ShareX - A program that allows you to take screenshots and share any file type
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

#nullable enable

using Avalonia.Threading;
using ShareX.AvaloniaUI.Controls;
using ShareX.AvaloniaUI.Theming;
using ShareX.HelpersLib;
using ShareX.Icons;
using ShareX.Localization;
using ShareX.Platform;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using AvaloniaColor = Avalonia.Media.Color;
using Image = SkiaSharp.SKBitmap;
using MessageBox = ShareX.AvaloniaUI.MessageBox;
using MessageBoxButtons = ShareX.AvaloniaUI.MessageBoxButtons;
using MessageBoxIcon = ShareX.AvaloniaUI.MessageBoxIcon;
using MessageBoxResult = ShareX.AvaloniaUI.DialogResult;

namespace ShareX;

public sealed class ApplicationSettingsViewModel : INotifyPropertyChanged, IDisposable
{
    private SettingsNavigationItem? _selectedNavigationItem;
    private ClipboardFormatItem? _selectedClipboardFormat;
    private string _personalFolderPath = string.Empty;
    private string _personalFolderPreview = string.Empty;
    private string _screenshotsFolderPreview = string.Empty;
    private bool _startWithWindows;
    private bool _startWithWindowsEnabled;
    private string _startWithWindowsText = string.Empty;
    private bool _shellContextMenu;
    private bool _editWithShareX;
    private bool _editWithShareXPhotoEditor;
    private bool _sendToMenu;
    private bool _chromeExtensionSupport;
    private bool _firefoxAddonSupport;
    private bool _steamShowInApp;
    private bool _exportSettings = true;
    private bool _exportHistory = true;
    private bool _personalPathDirty;
    private bool _isBusy;
    private bool _restartRequired;
    private string _statusMessage = string.Empty;
    private bool _disposed;

    private ApplicationConfig Settings => ApplicationState.Settings;

    public ObservableCollection<SettingsNavigationItem> NavigationItems { get; private set; } = [];
    public ObservableCollection<ClipboardFormatItem> ClipboardFormats { get; private set; } = [];
    public IReadOnlyList<LanguageOption> LanguageOptions { get; } = CreateLanguageOptions();
    public IReadOnlyList<EnumOption<HotkeyType>> HotkeyTypeOptions { get; } = CreateEnumOptions<HotkeyType>();
    public IReadOnlyList<EnumOption<UpdateChannel>> UpdateChannelOptions { get; } = CreateEnumOptions<UpdateChannel>();
    public IReadOnlyList<EnumOption<TaskViewMode>> TaskViewModeOptions { get; } = CreateEnumOptions<TaskViewMode>();
    public IReadOnlyList<EnumOption<ImagePreviewVisibility>> ImagePreviewOptions { get; } = CreateEnumOptions<ImagePreviewVisibility>();
    public IReadOnlyList<EnumOption<ImagePreviewLocation>> ImagePreviewLocationOptions { get; } = CreateEnumOptions<ImagePreviewLocation>();
    public IReadOnlyList<EnumOption<ThumbnailTitleLocation>> ThumbnailTitleLocationOptions { get; } = CreateEnumOptions<ThumbnailTitleLocation>();
    public IReadOnlyList<EnumOption<ThumbnailViewClickAction>> ThumbnailClickActionOptions { get; } = CreateEnumOptions<ThumbnailViewClickAction>();
    public IReadOnlyList<EnumOption<ProxyMethod>> ProxyMethodOptions { get; } = CreateEnumOptions<ProxyMethod>();
    public IReadOnlyList<EnumOption<ImageContentAlignment>> DropAlignmentOptions { get; } =
    [
        new(ImageContentAlignment.TopLeft, Strings.ApplicationSettingsWindow_TopLeft),
        new(ImageContentAlignment.TopCenter, Strings.ApplicationSettingsWindow_TopCenter),
        new(ImageContentAlignment.TopRight, Strings.ApplicationSettingsWindow_TopRight),
        new(ImageContentAlignment.MiddleLeft, Strings.ApplicationSettingsWindow_MiddleLeft),
        new(ImageContentAlignment.MiddleCenter, Strings.ApplicationSettingsWindow_MiddleCenter),
        new(ImageContentAlignment.MiddleRight, Strings.ApplicationSettingsWindow_MiddleRight),
        new(ImageContentAlignment.BottomLeft, Strings.ApplicationSettingsWindow_BottomLeft),
        new(ImageContentAlignment.BottomCenter, Strings.ApplicationSettingsWindow_BottomCenter),
        new(ImageContentAlignment.BottomRight, Strings.ApplicationSettingsWindow_BottomRight)
    ];
    public IReadOnlyList<EnumOption<int>> BufferSizeOptions { get; private set; } = [];
    public IReadOnlyList<EnumOption<string>> ThemeOptions { get; } =
    [
        new("Dark", Strings.ApplicationSettingsWindow_Dark),
        new("Light", Strings.ApplicationSettingsWindow_Light)
    ];
    public IReadOnlyList<EnumOption<IconPack>> IconPackOptions { get; } =
    [
        new(IconPack.Modern, Strings.ApplicationSettingsWindow_IconPackModern),
        new(IconPack.Legacy, Strings.ApplicationSettingsWindow_IconPackLegacy)
    ];

    public SettingsNavigationItem? SelectedNavigationItem
    {
        get => _selectedNavigationItem;
        set
        {
            if (!SetField(ref _selectedNavigationItem, value))
            {
                return;
            }

            OnPageChanged();

            if (value?.Id == "integration")
            {
                RefreshStartWithWindows();
            }
        }
    }

    public bool IsGeneralPage => IsPage("general");
    public bool IsThemePage => IsPage("theme");
    public bool IsIntegrationPage => IsPage("integration");
    public bool IsPathsPage => IsPage("paths");
    public bool IsSettingsPage => IsPage("settings");
    public bool IsMainWindowPage => IsPage("main-window");
    public bool IsClipboardFormatsPage => IsPage("clipboard-formats");
    public bool IsUploadPage => IsPage("upload");
    public bool IsHistoryPage => IsPage("history");
    public bool IsPrintPage => IsPage("print");
    public bool IsProxyPage => IsPage("proxy");
    public bool IsAdvancedPage => IsPage("advanced");

    public bool UpdatesVisible
    {
        get
        {
#if STEAM || MicrosoftStore
            return false;
#else
            return !SystemOptions.DisableUpdateCheck;
#endif
        }
    }

    public bool WindowsIntegrationVisible
    {
        get
        {
#if MicrosoftStore
            return false;
#else
            return true;
#endif
        }
    }

    public string SystemIntegrationTitle => PlatformServices.Current.Info.IsWindows
        ? Strings.ApplicationSettingsWindow_Windows
        : Strings.ApplicationSettingsWindow_Integration;
    public string UploadContextMenuText => PlatformServices.Current.Info.IsWindows
        ? Strings.ApplicationSettingsWindow_ShowUploadWithShareXButtonInWindowsExplorerContextMenu
        : Strings.ApplicationSettingsWindow_ShowUploadInFileManager;
    public string EditContextMenuText => PlatformServices.Current.Info.IsWindows
        ? Strings.ApplicationSettingsWindow_ShowEditWithShareXButtonInWindowsExplorerContextMenu
        : Strings.ApplicationSettingsWindow_ShowEditInFileManager;
    public string EditPhotoEditorContextMenuText => PlatformServices.Current.Info.IsWindows
        ? Strings.ApplicationSettingsWindow_ShowEditWithShareXPhotoEditorButtonInWindowsExplorerContextMenu
        : Strings.ApplicationSettingsWindow_ShowPhotoEditorInFileManager;
    public bool ShellIntegrationSupported => PlatformServices.Current.ShellIntegration.Support.IsSupported;
    public string? ShellIntegrationUnsupportedReason => PlatformServices.Current.ShellIntegration.Support.Reason;
    public bool SendToSupported => PlatformServices.Current.ShellIntegration.SendToSupport.IsSupported;
    public string? SendToUnsupportedReason => PlatformServices.Current.ShellIntegration.SendToSupport.Reason;
    private FeatureSupport BrowserHostSupport => PlatformServices.Current.ShellIntegration.BrowserHostSupport.IsSupported
        ? PlatformServices.Current.ApplicationLaunch.Support
        : PlatformServices.Current.ShellIntegration.BrowserHostSupport;
    public bool BrowserHostSupported => BrowserHostSupport.IsSupported;
    public string? BrowserHostUnsupportedReason => BrowserHostSupport.Reason;
    public bool ChromeExtensionInstallEnabled => BrowserHostSupported && ChromeExtensionSupport;
    public bool FirefoxAddonInstallEnabled => BrowserHostSupported && FirefoxAddonSupport;
    public bool PrintDialogSupported => PlatformServices.Current.Printing.DialogSupport.IsSupported;

    public bool SteamIntegrationVisible
    {
        get
        {
#if STEAM
            return true;
#else
            return false;
#endif
        }
    }

    public LanguageOption? SelectedLanguage
    {
        get => Find(LanguageOptions, Settings.Language);
        set
        {
            if (value == null || Settings.Language == value.Value)
            {
                return;
            }

            Settings.Language = value.Value;

            if (LanguageHelper.ChangeLanguage(value.Value))
            {
                RestartRequired = true;
            }
        }
    }

    public bool ShowTray
    {
        get => Settings.ShowTray;
        set
        {
            if (SetSetting(Settings.ShowTray, value, x => Settings.ShowTray = x))
            {
                MainWindowIntegration.SetTrayVisible(value);
                OnPropertyChanged(nameof(SilentRunEnabled));
            }
        }
    }

    public bool SilentRunEnabled => ShowTray;
    public bool SilentRun { get => Settings.SilentRun; set => SetSetting(Settings.SilentRun, value, x => Settings.SilentRun = x); }
    public bool TrayIconProgressEnabled { get => Settings.TrayIconProgressEnabled; set => SetSetting(Settings.TrayIconProgressEnabled, value, x => Settings.TrayIconProgressEnabled = x); }

    public bool TaskbarProgressEnabled
    {
        get => Settings.TaskbarProgressEnabled;
        set
        {
            if (SetSetting(Settings.TaskbarProgressEnabled, value, x => Settings.TaskbarProgressEnabled = x))
            {
                TaskbarManager.Enabled = value;
            }
        }
    }

    public bool TaskbarProgressSupported => TaskbarManager.IsPlatformSupported;

    public bool UseWhiteShareXIcon
    {
        get => Settings.UseWhiteShareXIcon;
        set
        {
            if (SetSetting(Settings.UseWhiteShareXIcon, value, x => Settings.UseWhiteShareXIcon = x))
            {
                InvokeOnMainThread(ApplicationSettingsRuntime.UpdateTrayIcon);
            }
        }
    }

    public bool RememberMainFormPosition { get => Settings.RememberMainFormPosition; set => SetSetting(Settings.RememberMainFormPosition, value, x => Settings.RememberMainFormPosition = x); }
    public bool RememberMainFormSize { get => Settings.RememberMainFormSize; set => SetSetting(Settings.RememberMainFormSize, value, x => Settings.RememberMainFormSize = x); }

    public bool UseSystemTheme
    {
        get => Settings.ThemeOptions.UseSystemTheme;
        set
        {
            if (SetSetting(Settings.ThemeOptions.UseSystemTheme, value, x => Settings.ThemeOptions.UseSystemTheme = x))
            {
                OnPropertyChanged(nameof(CanEditTheme));
            }
        }
    }

    public bool CanEditTheme => !UseSystemTheme;

    public bool AlwaysExpandScrollBars
    {
        get => Settings.ThemeOptions.AlwaysExpandScrollBars;
        set => SetSetting(Settings.ThemeOptions.AlwaysExpandScrollBars, value, x => Settings.ThemeOptions.AlwaysExpandScrollBars = x);
    }

    public bool CompactMode
    {
        get => Settings.ThemeOptions.CompactMode;
        set
        {
            if (Settings.ThemeOptions.CompactMode == value)
            {
                return;
            }

            // Compact mode is a preset for the spacing sliders, so switching it drops any slider adjustments.
            Settings.ThemeOptions.ResetSpacing();
            SetSetting(Settings.ThemeOptions.CompactMode, value, x => Settings.ThemeOptions.CompactMode = x);
            RaiseSpacingChanged();
        }
    }

    public IReadOnlyList<EnumOption<SpacingArea>> SpacingPreviewOptions { get; } =
    [
        new(SpacingArea.Sidebar, Strings.ApplicationSettingsWindow_SpacingSidebar),
        new(SpacingArea.Menus, Strings.ApplicationSettingsWindow_SpacingMenus),
        new(SpacingArea.ToolMenus, Strings.ApplicationSettingsWindow_SpacingToolMenus)
    ];

    private EnumOption<SpacingArea>? _selectedSpacingPreview;

    // Which part of the main window the spacing preview draws. Not saved; it follows the last slider moved.
    public EnumOption<SpacingArea>? SelectedSpacingPreview
    {
        get => _selectedSpacingPreview ??= SpacingPreviewOptions[0];
        set
        {
            if (value != null && !Equals(_selectedSpacingPreview, value))
            {
                _selectedSpacingPreview = value;
                OnPropertyChanged();
            }
        }
    }

    public double SpacingMinimum => ApplicationThemeOptions.CompactSpacing;
    public double SpacingMaximum => ApplicationThemeOptions.MaximumSpacing;

    public double SidebarSpacing { get => GetSpacing(SpacingArea.Sidebar); set => SetSpacing(SpacingArea.Sidebar, value); }
    public double MenuSpacing { get => GetSpacing(SpacingArea.Menus); set => SetSpacing(SpacingArea.Menus, value); }
    public double ToolMenuSpacing { get => GetSpacing(SpacingArea.ToolMenus); set => SetSpacing(SpacingArea.ToolMenus, value); }
    public double SettingsSpacing { get => GetSpacing(SpacingArea.SettingsWindows); set => SetSpacing(SpacingArea.SettingsWindows, value); }

    public string SidebarSpacingText => FormatSpacing(SpacingArea.Sidebar);
    public string MenuSpacingText => FormatSpacing(SpacingArea.Menus);
    public string ToolMenuSpacingText => FormatSpacing(SpacingArea.ToolMenus);
    public string SettingsSpacingText => FormatSpacing(SpacingArea.SettingsWindows);

    public void ResetSpacing()
    {
        Settings.ThemeOptions.ResetSpacing();
        RaiseSpacingChanged();
    }

    private double GetSpacing(SpacingArea area) => Settings.ThemeOptions.GetSpacing(area);

    private void SetSpacing(SpacingArea area, double value, [CallerMemberName] string? propertyName = null)
    {
        int spacing = (int)Math.Clamp(Math.Round(value / 5) * 5, ApplicationThemeOptions.CompactSpacing, ApplicationThemeOptions.MaximumSpacing);

        if (Settings.ThemeOptions.GetSpacing(area) == spacing)
        {
            return;
        }

        Settings.ThemeOptions.SetSpacing(area, spacing);
        OnPropertyChanged(propertyName);
        OnPropertyChanged(propertyName + "Text");

        // Show the part being adjusted. The settings windows have no preview because this window is one.
        if (SpacingPreviewOptions.FirstOrDefault(x => x.Value == area) is { } preview)
        {
            SelectedSpacingPreview = preview;
        }
    }

    private string FormatSpacing(SpacingArea area) => Settings.ThemeOptions.GetSpacing(area) switch
    {
        ApplicationThemeOptions.CompactSpacing => Strings.ApplicationSettingsWindow_SpacingCompact,
        ApplicationThemeOptions.DefaultSpacing => Strings.ApplicationSettingsWindow_SpacingDefault,
        int spacing => $"{spacing}%"
    };

    private void RaiseSpacingChanged()
    {
        foreach (string name in new[] { nameof(SidebarSpacing), nameof(MenuSpacing), nameof(ToolMenuSpacing), nameof(SettingsSpacing) })
        {
            OnPropertyChanged(name);
            OnPropertyChanged(name + "Text");
        }
    }

    public void RefreshThemeSettings()
    {
        OnPropertyChanged(nameof(UseSystemTheme));
        OnPropertyChanged(nameof(CanEditTheme));
        OnPropertyChanged(nameof(SelectedTheme));
    }

    public EnumOption<string>? SelectedTheme
    {
        get => Find(ThemeOptions, NormalizeTheme(Settings.ThemeOptions.Theme));
        set
        {
            if (value != null)
            {
                SetSetting(Settings.ThemeOptions.Theme, value.Value, x => Settings.ThemeOptions.Theme = x);
            }
        }
    }

    public EnumOption<IconPack>? SelectedIconPack
    {
        get => Find(IconPackOptions, Settings.ThemeOptions.IconPack);
        set
        {
            if (value != null)
            {
                SetSetting(Settings.ThemeOptions.IconPack, value.Value, x => Settings.ThemeOptions.IconPack = x);
            }
        }
    }

    public bool UseSystemAccentColor
    {
        get => Settings.ThemeOptions.UseSystemAccentColor;
        set
        {
            if (SetSetting(Settings.ThemeOptions.UseSystemAccentColor, value, x => Settings.ThemeOptions.UseSystemAccentColor = x))
            {
                OnPropertyChanged(nameof(CanEditAccentColor));
            }
        }
    }

    public bool CanEditAccentColor => !UseSystemAccentColor;

    public AvaloniaColor AccentColor
    {
        get => Settings.ThemeOptions.AccentColor;
        set => SetSetting(Settings.ThemeOptions.AccentColor, value, x => Settings.ThemeOptions.AccentColor = x);
    }

    public EnumOption<HotkeyType>? SelectedTrayLeftDoubleClickAction
    {
        get => Find(HotkeyTypeOptions, Settings.TrayLeftDoubleClickAction);
        set { if (value != null) SetSetting(Settings.TrayLeftDoubleClickAction, value.Value, x => Settings.TrayLeftDoubleClickAction = x); }
    }

    public EnumOption<HotkeyType>? SelectedTrayLeftClickAction
    {
        get => Find(HotkeyTypeOptions, Settings.TrayLeftClickAction);
        set { if (value != null) SetSetting(Settings.TrayLeftClickAction, value.Value, x => Settings.TrayLeftClickAction = x); }
    }

    public EnumOption<HotkeyType>? SelectedTrayMiddleClickAction
    {
        get => Find(HotkeyTypeOptions, Settings.TrayMiddleClickAction);
        set { if (value != null) SetSetting(Settings.TrayMiddleClickAction, value.Value, x => Settings.TrayMiddleClickAction = x); }
    }

    public bool TrayMiddleClickSupported => PlatformServices.Current.Tray.MiddleClickSupport.IsSupported;
    public string? TrayMiddleClickReason => TrayMiddleClickSupported ? null : Strings.ApplicationSettingsWindow_TrayMiddleClickUnavailable;

    public bool AutoCheckUpdate
    {
        get => Settings.AutoCheckUpdate;
        set
        {
            if (SetSetting(Settings.AutoCheckUpdate, value, x => Settings.AutoCheckUpdate = x))
            {
                OnPropertyChanged(nameof(UpdateChannelEnabled));
            }
        }
    }

    public bool UpdateChannelEnabled => AutoCheckUpdate;

    public EnumOption<UpdateChannel>? SelectedUpdateChannel
    {
        get => Find(UpdateChannelOptions, Settings.UpdateChannel);
        set { if (value != null) SetSetting(Settings.UpdateChannel, value.Value, x => Settings.UpdateChannel = x); }
    }

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (!_startWithWindowsEnabled || _startWithWindows == value)
            {
                return;
            }

            try
            {
                InvokeOnMainThread(() => StartupManager.State = value ? StartupState.Enabled : StartupState.Disabled);
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
                StatusMessage = e.Message;
            }

            RefreshStartWithWindows();
        }
    }

    public bool StartWithWindowsEnabled { get => _startWithWindowsEnabled; private set => SetField(ref _startWithWindowsEnabled, value); }
    public string StartWithWindowsText { get => _startWithWindowsText; private set => SetField(ref _startWithWindowsText, value); }
    public string? StartupUnsupportedReason => PlatformServices.Current.Startup.Support.Reason;

    public bool ShellContextMenu
    {
        get => _shellContextMenu;
        set
        {
            if (SetField(ref _shellContextMenu, value))
            {
                InvokeOnMainThread(() => IntegrationHelpers.CreateShellContextMenuButton(value));
            }
        }
    }

    public bool EditWithShareX
    {
        get => _editWithShareX;
        set
        {
            if (SetField(ref _editWithShareX, value))
            {
                InvokeOnMainThread(() => IntegrationHelpers.CreateEditShellContextMenuButton(value));
            }
        }
    }

    public bool EditWithShareXPhotoEditor
    {
        get => _editWithShareXPhotoEditor;
        set
        {
            if (SetField(ref _editWithShareXPhotoEditor, value))
            {
                InvokeOnMainThread(() => IntegrationHelpers.CreatePhotoEditorShellContextMenuButton(value));
            }
        }
    }

    public bool SendToMenu
    {
        get => _sendToMenu;
        set
        {
            if (SetField(ref _sendToMenu, value))
            {
                InvokeOnMainThread(() => IntegrationHelpers.CreateSendToMenuButton(value));
            }
        }
    }

    public bool ChromeExtensionSupport
    {
        get => _chromeExtensionSupport;
        set
        {
            if (!BrowserHostSupported) return;
            if (SetField(ref _chromeExtensionSupport, value))
            {
                OnPropertyChanged(nameof(ChromeExtensionInstallEnabled));
                InvokeOnMainThread(() => IntegrationHelpers.CreateChromeExtensionSupport(value));
            }
        }
    }

    public bool FirefoxAddonSupport
    {
        get => _firefoxAddonSupport;
        set
        {
            if (!BrowserHostSupported) return;
            if (SetField(ref _firefoxAddonSupport, value))
            {
                OnPropertyChanged(nameof(FirefoxAddonInstallEnabled));
                InvokeOnMainThread(() => IntegrationHelpers.CreateFirefoxAddonSupport(value));
            }
        }
    }

    public bool SteamShowInApp
    {
        get => _steamShowInApp;
        set
        {
            if (SetField(ref _steamShowInApp, value))
            {
                InvokeOnMainThread(() => IntegrationHelpers.SteamShowInApp(value));
            }
        }
    }

    public string PersonalFolderPath
    {
        get => _personalFolderPath;
        set
        {
            if (!SetField(ref _personalFolderPath, value))
            {
                return;
            }

            UpdatePersonalFolderPreview();
            _personalPathDirty = true;
        }
    }

    public string PersonalFolderPreview { get => _personalFolderPreview; private set => SetField(ref _personalFolderPreview, value); }

    public bool UseCustomScreenshotsPath
    {
        get => Settings.UseCustomScreenshotsPath;
        set
        {
            if (SetSetting(Settings.UseCustomScreenshotsPath, value, x => Settings.UseCustomScreenshotsPath = x))
            {
                UpdateScreenshotsFolderPreview();
            }
        }
    }

    public string CustomScreenshotsPath
    {
        get => Settings.CustomScreenshotsPath;
        set
        {
            string sanitized = FileHelpers.SanitizePath(value);
            if (SetSetting(Settings.CustomScreenshotsPath, sanitized, x => Settings.CustomScreenshotsPath = x))
            {
                UpdateScreenshotsFolderPreview();
            }
        }
    }

    public string SaveImageSubFolderPattern
    {
        get => Settings.SaveImageSubFolderPattern;
        set
        {
            string sanitized = FileHelpers.SanitizePath(value);
            if (SetSetting(Settings.SaveImageSubFolderPattern, sanitized, x => Settings.SaveImageSubFolderPattern = x))
            {
                UpdateScreenshotsFolderPreview();
            }
        }
    }

    public string SaveImageSubFolderPatternWindow
    {
        get => Settings.SaveImageSubFolderPatternWindow;
        set => SetSetting(Settings.SaveImageSubFolderPatternWindow, FileHelpers.SanitizePath(value), x => Settings.SaveImageSubFolderPatternWindow = x);
    }

    public string ScreenshotsFolderPreview { get => _screenshotsFolderPreview; private set => SetField(ref _screenshotsFolderPreview, value); }

    public bool ExportSettings { get => _exportSettings; set { if (SetField(ref _exportSettings, value)) OnPropertyChanged(nameof(CanExport)); } }
    public bool ExportHistory { get => _exportHistory; set { if (SetField(ref _exportHistory, value)) OnPropertyChanged(nameof(CanExport)); } }
    public bool CanExport => !IsBusy && (ExportSettings || ExportHistory);

    public bool AutoCleanupBackupFiles { get => Settings.AutoCleanupBackupFiles; set => SetSetting(Settings.AutoCleanupBackupFiles, value, x => Settings.AutoCleanupBackupFiles = x); }
    public bool AutoCleanupLogFiles { get => Settings.AutoCleanupLogFiles; set => SetSetting(Settings.AutoCleanupLogFiles, value, x => Settings.AutoCleanupLogFiles = x); }
    public decimal CleanupKeepFileCount { get => Settings.CleanupKeepFileCount; set => SetSetting(Settings.CleanupKeepFileCount, decimal.ToInt32(value), x => Settings.CleanupKeepFileCount = x); }

    public EnumOption<TaskViewMode>? SelectedTaskViewMode
    {
        get => Find(TaskViewModeOptions, Settings.TaskViewMode);
        set { if (value != null) SetSetting(Settings.TaskViewMode, value.Value, x => Settings.TaskViewMode = x); }
    }

    public bool ShowColumns { get => Settings.ShowColumns; set => SetSetting(Settings.ShowColumns, value, x => Settings.ShowColumns = x); }

    public EnumOption<ImagePreviewVisibility>? SelectedImagePreview
    {
        get => Find(ImagePreviewOptions, Settings.ImagePreview);
        set { if (value != null) SetSetting(Settings.ImagePreview, value.Value, x => Settings.ImagePreview = x); }
    }

    public EnumOption<ImagePreviewLocation>? SelectedImagePreviewLocation
    {
        get => Find(ImagePreviewLocationOptions, Settings.ImagePreviewLocation);
        set { if (value != null) SetSetting(Settings.ImagePreviewLocation, value.Value, x => Settings.ImagePreviewLocation = x); }
    }

    public bool ShowThumbnailTitle { get => Settings.ShowThumbnailTitle; set => SetSetting(Settings.ShowThumbnailTitle, value, x => Settings.ShowThumbnailTitle = x); }

    public EnumOption<ThumbnailTitleLocation>? SelectedThumbnailTitleLocation
    {
        get => Find(ThumbnailTitleLocationOptions, Settings.ThumbnailTitleLocation);
        set { if (value != null) SetSetting(Settings.ThumbnailTitleLocation, value.Value, x => Settings.ThumbnailTitleLocation = x); }
    }

    public decimal ThumbnailWidth
    {
        get => Settings.ThumbnailSize.Width;
        set => SetSetting(Settings.ThumbnailSize.Width, decimal.ToInt32(value), x => Settings.ThumbnailSize = new Size(x, Settings.ThumbnailSize.Height));
    }

    public decimal ThumbnailHeight
    {
        get => Settings.ThumbnailSize.Height;
        set => SetSetting(Settings.ThumbnailSize.Height, decimal.ToInt32(value), x => Settings.ThumbnailSize = new Size(Settings.ThumbnailSize.Width, x));
    }

    public EnumOption<ThumbnailViewClickAction>? SelectedThumbnailClickAction
    {
        get => Find(ThumbnailClickActionOptions, Settings.ThumbnailClickAction);
        set { if (value != null) SetSetting(Settings.ThumbnailClickAction, value.Value, x => Settings.ThumbnailClickAction = x); }
    }

    public ClipboardFormatItem? SelectedClipboardFormat
    {
        get => _selectedClipboardFormat;
        set
        {
            if (SetField(ref _selectedClipboardFormat, value))
            {
                OnPropertyChanged(nameof(HasSelectedClipboardFormat));
            }
        }
    }

    public bool HasSelectedClipboardFormat => SelectedClipboardFormat != null;

    public decimal UploadLimit { get => Settings.UploadLimit; set => SetSetting(Settings.UploadLimit, decimal.ToInt32(value), x => Settings.UploadLimit = x); }

    public EnumOption<int>? SelectedBufferSize
    {
        get => Find(BufferSizeOptions, Settings.BufferSizePower);
        set { if (value != null) SetSetting(Settings.BufferSizePower, value.Value, x => Settings.BufferSizePower = x); }
    }

    public decimal MaxUploadFailRetry { get => Settings.MaxUploadFailRetry; set => SetSetting(Settings.MaxUploadFailRetry, decimal.ToInt32(value), x => Settings.MaxUploadFailRetry = x); }

    public bool HistorySaveTasks { get => Settings.HistorySaveTasks; set => SetSetting(Settings.HistorySaveTasks, value, x => Settings.HistorySaveTasks = x); }
    public bool HistoryCheckURL { get => Settings.HistoryCheckURL; set => SetSetting(Settings.HistoryCheckURL, value, x => Settings.HistoryCheckURL = x); }
    public bool HistorySaveOCRText { get => Settings.HistorySaveOCRText; set => SetSetting(Settings.HistorySaveOCRText, value, x => Settings.HistorySaveOCRText = x); }
    public bool RecentTasksSave { get => Settings.RecentTasksSave; set => SetSetting(Settings.RecentTasksSave, value, x => Settings.RecentTasksSave = x); }
    public decimal RecentTasksMaxCount { get => Settings.RecentTasksMaxCount; set => SetSetting(Settings.RecentTasksMaxCount, decimal.ToInt32(value), x => Settings.RecentTasksMaxCount = x); }
    public bool RecentTasksShowInMainWindow { get => Settings.RecentTasksShowInMainWindow; set => SetSetting(Settings.RecentTasksShowInMainWindow, value, x => Settings.RecentTasksShowInMainWindow = x); }
    public bool RecentTasksShowInTrayMenu { get => Settings.RecentTasksShowInTrayMenu; set => SetSetting(Settings.RecentTasksShowInTrayMenu, value, x => Settings.RecentTasksShowInTrayMenu = x); }
    public bool RecentTasksTrayMenuMostRecentFirst { get => Settings.RecentTasksTrayMenuMostRecentFirst; set => SetSetting(Settings.RecentTasksTrayMenuMostRecentFirst, value, x => Settings.RecentTasksTrayMenuMostRecentFirst = x); }
    public bool TaskListLimitEnabled { get => Settings.TaskListLimitEnabled; set => SetSetting(Settings.TaskListLimitEnabled, value, x => Settings.TaskListLimitEnabled = x); }
    public decimal TaskListLimit { get => Settings.TaskListLimit; set => SetSetting(Settings.TaskListLimit, decimal.ToInt32(value), x => Settings.TaskListLimit = x); }

    public bool DontShowPrintSettingsDialog { get => Settings.DontShowPrintSettingsDialog; set => SetSetting(Settings.DontShowPrintSettingsDialog, value, x => Settings.DontShowPrintSettingsDialog = x); }

    public bool DontShowWindowsPrintDialog
    {
        get => !Settings.PrintSettings.ShowPrintDialog;
        set
        {
            if (SetSetting(Settings.PrintSettings.ShowPrintDialog, !value, x => Settings.PrintSettings.ShowPrintDialog = x))
            {
                OnPropertyChanged(nameof(DefaultPrinterOverrideVisible));
            }
        }
    }

    public bool DefaultPrinterOverrideVisible => !PrintDialogSupported || !Settings.PrintSettings.ShowPrintDialog;
    public string DefaultPrinterOverride { get => Settings.PrintSettings.DefaultPrinterOverride; set => SetSetting(Settings.PrintSettings.DefaultPrinterOverride, value, x => Settings.PrintSettings.DefaultPrinterOverride = x); }

    public EnumOption<ProxyMethod>? SelectedProxyMethod
    {
        get => Find(ProxyMethodOptions, Settings.ProxySettings.ProxyMethod);
        set
        {
            if (value == null || !SetSetting(Settings.ProxySettings.ProxyMethod, value.Value, x => Settings.ProxySettings.ProxyMethod = x))
            {
                return;
            }

            OnPropertyChanged(nameof(ProxyCredentialsEnabled));
            OnPropertyChanged(nameof(ManualProxyEnabled));
        }
    }

    public bool ProxyCredentialsEnabled => Settings.ProxySettings.ProxyMethod != ProxyMethod.None;
    public bool ManualProxyEnabled => Settings.ProxySettings.ProxyMethod == ProxyMethod.Manual;
    public string ProxyUsername { get => Settings.ProxySettings.Username ?? string.Empty; set => SetSetting(Settings.ProxySettings.Username, value, x => Settings.ProxySettings.Username = x); }
    public string ProxyPassword { get => Settings.ProxySettings.Password ?? string.Empty; set => SetSetting(Settings.ProxySettings.Password, value, x => Settings.ProxySettings.Password = x); }
    public string ProxyHost { get => Settings.ProxySettings.Host ?? string.Empty; set => SetSetting(Settings.ProxySettings.Host, value, x => Settings.ProxySettings.Host = x); }
    public decimal ProxyPort { get => Settings.ProxySettings.Port; set => SetSetting(Settings.ProxySettings.Port, decimal.ToInt32(value), x => Settings.ProxySettings.Port = x); }

    public bool BinaryUnits
    {
        get => Settings.BinaryUnits;
        set
        {
            if (SetSetting(Settings.BinaryUnits, value, x => Settings.BinaryUnits = x))
            {
                RefreshBufferSizeOptions();
            }
        }
    }

    public bool ShowMostRecentTaskFirst { get => Settings.ShowMostRecentTaskFirst; set => SetSetting(Settings.ShowMostRecentTaskFirst, value, x => Settings.ShowMostRecentTaskFirst = x); }
    public bool WorkflowsOnlyShowEdited { get => Settings.WorkflowsOnlyShowEdited; set => SetSetting(Settings.WorkflowsOnlyShowEdited, value, x => Settings.WorkflowsOnlyShowEdited = x); }
    public bool TrayAutoExpandCaptureMenu { get => Settings.TrayAutoExpandCaptureMenu; set => SetSetting(Settings.TrayAutoExpandCaptureMenu, value, x => Settings.TrayAutoExpandCaptureMenu = x); }
    public string BrowserPath { get => Settings.BrowserPath ?? string.Empty; set => SetSetting(Settings.BrowserPath, value, x => Settings.BrowserPath = x); }
    public bool SaveSettingsAfterTaskCompleted { get => Settings.SaveSettingsAfterTaskCompleted; set => SetSetting(Settings.SaveSettingsAfterTaskCompleted, value, x => Settings.SaveSettingsAfterTaskCompleted = x); }
    public bool DevMode { get => Settings.DevMode; set => SetSetting(Settings.DevMode, value, x => Settings.DevMode = x); }

    public bool DisableHotkeys { get => Settings.DisableHotkeys; set => SetSetting(Settings.DisableHotkeys, value, x => Settings.DisableHotkeys = x); }
    public bool DisableHotkeysOnFullscreen { get => Settings.DisableHotkeysOnFullscreen; set => SetSetting(Settings.DisableHotkeysOnFullscreen, value, x => Settings.DisableHotkeysOnFullscreen = x); }
    public decimal HotkeyRepeatLimit { get => Settings.HotkeyRepeatLimit; set => SetSetting(Settings.HotkeyRepeatLimit, decimal.ToInt32(value), x => Settings.HotkeyRepeatLimit = x); }

    public bool ShowClipboardContentViewer { get => Settings.ShowClipboardContentViewer; set => SetSetting(Settings.ShowClipboardContentViewer, value, x => Settings.ShowClipboardContentViewer = x); }
    public bool DefaultClipboardCopyImageFillBackground { get => Settings.DefaultClipboardCopyImageFillBackground; set => SetSetting(Settings.DefaultClipboardCopyImageFillBackground, value, x => Settings.DefaultClipboardCopyImageFillBackground = x); }
    public bool UseAlternativeClipboardCopyImage { get => Settings.UseAlternativeClipboardCopyImage; set => SetSetting(Settings.UseAlternativeClipboardCopyImage, value, x => Settings.UseAlternativeClipboardCopyImage = x); }
    public bool UseAlternativeClipboardGetImage { get => Settings.UseAlternativeClipboardGetImage; set => SetSetting(Settings.UseAlternativeClipboardGetImage, value, x => Settings.UseAlternativeClipboardGetImage = x); }

    public bool RotateImageByExifOrientationData { get => Settings.RotateImageByExifOrientationData; set => SetSetting(Settings.RotateImageByExifOrientationData, value, x => Settings.RotateImageByExifOrientationData = x); }
    public bool PNGStripColorSpaceInformation { get => Settings.PNGStripColorSpaceInformation; set => SetSetting(Settings.PNGStripColorSpaceInformation, value, x => Settings.PNGStripColorSpaceInformation = x); }

    public bool ShowFileDeleteConfirmation { get => Settings.ShowFileDeleteConfirmation; set => SetSetting(Settings.ShowFileDeleteConfirmation, value, x => Settings.ShowFileDeleteConfirmation = x); }

    public bool DisableUpload { get => Settings.DisableUpload; set => SetSetting(Settings.DisableUpload, value, x => Settings.DisableUpload = x); }
    public bool URLEncodeIgnoreEmoji { get => Settings.URLEncodeIgnoreEmoji; set => SetSetting(Settings.URLEncodeIgnoreEmoji, value, x => Settings.URLEncodeIgnoreEmoji = x); }
    public bool ShowMultiUploadWarning { get => Settings.ShowMultiUploadWarning; set => SetSetting(Settings.ShowMultiUploadWarning, value, x => Settings.ShowMultiUploadWarning = x); }
    public decimal ShowLargeFileSizeWarning { get => Settings.ShowLargeFileSizeWarning; set => SetSetting(Settings.ShowLargeFileSizeWarning, decimal.ToInt32(value), x => Settings.ShowLargeFileSizeWarning = x); }

    public bool UseMachineSpecificUploadersConfig { get => Settings.UseMachineSpecificUploadersConfig; set => SetSetting(Settings.UseMachineSpecificUploadersConfig, value, x => Settings.UseMachineSpecificUploadersConfig = x); }
    public string CustomUploadersConfigPath { get => Settings.CustomUploadersConfigPath ?? string.Empty; set => SetSetting(Settings.CustomUploadersConfigPath, value, x => Settings.CustomUploadersConfigPath = x); }
    public string CustomHotkeysConfigPath { get => Settings.CustomHotkeysConfigPath ?? string.Empty; set => SetSetting(Settings.CustomHotkeysConfigPath, value, x => Settings.CustomHotkeysConfigPath = x); }
    public string CustomScreenshotsPath2 { get => Settings.CustomScreenshotsPath2 ?? string.Empty; set => SetSetting(Settings.CustomScreenshotsPath2, value, x => Settings.CustomScreenshotsPath2 = x); }

    public decimal DropSize { get => Settings.DropSize; set => SetSetting(Settings.DropSize, decimal.ToInt32(value), x => Settings.DropSize = x); }
    public decimal DropOffset { get => Settings.DropOffset; set => SetSetting(Settings.DropOffset, decimal.ToInt32(value), x => Settings.DropOffset = x); }

    public EnumOption<ImageContentAlignment>? SelectedDropAlignment
    {
        get => Find(DropAlignmentOptions, Settings.DropAlignment);
        set { if (value != null) SetSetting(Settings.DropAlignment, value.Value, x => Settings.DropAlignment = x); }
    }

    public decimal DropOpacity { get => Settings.DropOpacity; set => SetSetting(Settings.DropOpacity, decimal.ToInt32(value), x => Settings.DropOpacity = x); }
    public decimal DropHoverOpacity { get => Settings.DropHoverOpacity; set => SetSetting(Settings.DropHoverOpacity, decimal.ToInt32(value), x => Settings.DropHoverOpacity = x); }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanExport));
            }
        }
    }

    public bool RestartRequired { get => _restartRequired; private set => SetField(ref _restartRequired, value); }
    public string StatusMessage { get => _statusMessage; private set { if (SetField(ref _statusMessage, value)) OnPropertyChanged(nameof(HasStatusMessage)); } }
    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

    public ApplicationSettingsViewModel()
    {
        Reload();
    }

    public void AddClipboardFormat(string description, string value)
    {
        ClipboardFormat format = new(description, value);
        Settings.ClipboardContentFormats.Add(format);
        ClipboardFormatItem item = new(format);
        ClipboardFormats.Add(item);
        SelectedClipboardFormat = item;
    }

    public void RemoveSelectedClipboardFormat()
    {
        if (SelectedClipboardFormat == null)
        {
            return;
        }

        int index = ClipboardFormats.IndexOf(SelectedClipboardFormat);
        Settings.ClipboardContentFormats.Remove(SelectedClipboardFormat.Model);
        ClipboardFormats.Remove(SelectedClipboardFormat);
        SelectedClipboardFormat = ClipboardFormats.Count == 0 ? null : ClipboardFormats[Math.Min(index, ClipboardFormats.Count - 1)];
    }

    public void ResetThumbnailSize()
    {
        Settings.ThumbnailSize = new Size(200, 150);
        OnPropertyChanged(nameof(ThumbnailWidth));
        OnPropertyChanged(nameof(ThumbnailHeight));
    }

    public void EditQuickTaskMenu() => QuickTaskMenuEditorIntegration.Show();

    public async Task CheckDevBuildAsync()
    {
        IsBusy = true;
        try
        {
            await TaskHelpers.DownloadDevBuild();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void OpenChromeExtensionPage()
    {
        if (ChromeExtensionInstallEnabled)
            URLHelpers.OpenURL("https://chrome.google.com/webstore/detail/sharex/nlkoigbdolhchiicbonbihbphgamnaoc");
    }

    public void OpenFirefoxAddonPage()
    {
        if (FirefoxAddonInstallEnabled)
            URLHelpers.OpenURL("https://addons.mozilla.org/en-US/firefox/addon/sharex/");
    }
    public void OpenPersonalFolder() => FileHelpers.OpenFolder(PersonalFolderPreview);
    public void OpenScreenshotsFolder() => FileHelpers.OpenFolder(ScreenshotsFolderPreview);

    public void ShowImagePrintSettings(Avalonia.Controls.Window owner)
    {
        InvokeOnMainThread(async () =>
        {
            // Awaited: a portal capture must not block the UI thread (R46).
            using Image? image = await TaskHelpers.GetScreenshot().CaptureActiveMonitorAsync();
            if (image != null)
            {
                PrintWindowIntegration.Show(image, Settings.PrintSettings, true, owner);
            }
        });
    }

    public async Task ExportAsync(string path)
    {
        IsBusy = true;
        StatusMessage = Strings.ApplicationSettingsWindow_ExportingBackup;

        try
        {
            bool exportSettings = ExportSettings;
            bool exportHistory = ExportHistory;
            bool result = await Task.Run(() =>
            {
                SettingManager.SaveAllSettings();
                return SettingManager.Export(path, exportSettings, exportHistory);
            });
            StatusMessage = result
                ? string.Format(Strings.ApplicationSettingsWindow_BackupExportedTo, path)
                : Strings.ApplicationSettingsWindow_BackupExportFailed;
        }
        catch (Exception e)
        {
            DebugHelper.WriteException(e);
            StatusMessage = e.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ImportAsync(string path)
    {
        IsBusy = true;
        StatusMessage = Strings.ApplicationSettingsWindow_ImportingBackup;

        try
        {
            bool result = await Task.Run(() =>
            {
                if (!SettingManager.Import(path))
                {
                    return false;
                }

                SettingManager.LoadAllSettings();
                return true;
            });

            if (result)
            {
                LanguageHelper.ChangeLanguage(Settings.Language);
                Reload();
                await UpdateApplicationAsync();
                StatusMessage = string.Format(Strings.ApplicationSettingsWindow_BackupImportedFrom, path);
            }
            else
            {
                StatusMessage = Strings.ApplicationSettingsWindow_BackupImportFailed;
            }
        }
        catch (Exception e)
        {
            DebugHelper.WriteException(e);
            StatusMessage = e.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ResetAsync()
    {
        bool confirmed = InvokeOnMainThread(() => MessageBox.Show(
            Strings.ApplicationSettingsForm_btnResetSettings_Click_WouldYouLikeToResetShareXSettings,
            "ShareX - " + Strings.Confirmation,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Exclamation) == MessageBoxResult.Yes);

        if (!confirmed)
        {
            return;
        }

        IsBusy = true;

        try
        {
            InvokeOnMainThread(() =>
            {
                SettingManager.ResetSettings();
                SettingManager.SaveAllSettings();
            });
            LanguageHelper.ChangeLanguage(Settings.Language);
            Reload();
            await UpdateApplicationAsync();
            StatusMessage = Strings.ApplicationSettingsWindow_SettingsReset;
        }
        catch (Exception e)
        {
            DebugHelper.WriteException(e);
            StatusMessage = e.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void Restart() => InvokeOnMainThread(() => ApplicationLifecycle.Restart());

    public void Reload()
    {
        _personalFolderPath = PersonalPathManager.ReadConfig();
        UpdatePersonalFolderPreview();
        UpdateScreenshotsFolderPreview();
        RefreshIntegrations();
        RefreshStartWithWindows();

        ClipboardFormats = new ObservableCollection<ClipboardFormatItem>(Settings.ClipboardContentFormats
            .Select(x => new ClipboardFormatItem(x)));
        SelectedClipboardFormat = ClipboardFormats.FirstOrDefault();

        RefreshBufferSizeOptions();

        NavigationItems = CreateNavigationItems();
        SelectedNavigationItem = NavigationItems.FirstOrDefault();

        OnPropertyChanged(string.Empty);
    }

    private ObservableCollection<SettingsNavigationItem> CreateNavigationItems()
    {
        return
        [
            Nav("general", Strings.ApplicationSettingsWindow_General, AppIcons.Settings),
            Nav("theme", Strings.ApplicationSettingsWindow_Theme, AppIcons.Palette),
            Nav("integration", Strings.ApplicationSettingsWindow_Integration, AppIcons.Plug),
            Nav("paths", Strings.ApplicationSettingsWindow_Paths, AppIcons.Folder),
            Nav("settings", Strings.ApplicationSettingsWindow_Settings, AppIcons.DatabaseBackup),
            Nav("main-window", Strings.ApplicationSettingsWindow_MainWindow, AppIcons.Monitor),
            Nav("clipboard-formats", Strings.ApplicationSettingsWindow_ClipboardFormats, AppIcons.ClipboardList),
            Nav("upload", Strings.ApplicationSettingsWindow_Upload, AppIcons.Upload),
            Nav("history", Strings.ApplicationSettingsWindow_History, AppIcons.History),
            Nav("print", Strings.ApplicationSettingsWindow_Print, AppIcons.Printer),
            Nav("proxy", Strings.ApplicationSettingsWindow_Proxy, AppIcons.Network),
            Nav("advanced", Strings.ApplicationSettingsWindow_Advanced, AppIcons.Sliders)
        ];
    }

    private static SettingsNavigationItem Nav(string id, string title, string icon) => new(id, title, icon);

    private static string NormalizeTheme(string? theme)
    {
        return !string.IsNullOrWhiteSpace(theme) &&
            theme.Contains("Light", StringComparison.OrdinalIgnoreCase)
            ? "Light"
            : "Dark";
    }

    private void RefreshIntegrations()
    {
#if !MicrosoftStore
        _shellContextMenu = IntegrationHelpers.CheckShellContextMenuButton();
        _editWithShareX = IntegrationHelpers.CheckEditShellContextMenuButton();
        _editWithShareXPhotoEditor = IntegrationHelpers.CheckPhotoEditorShellContextMenuButton();
        _sendToMenu = IntegrationHelpers.CheckSendToMenuButton();
        _chromeExtensionSupport = IntegrationHelpers.CheckChromeExtensionSupport();
        _firefoxAddonSupport = IntegrationHelpers.CheckFirefoxAddonSupport();
#endif
#if STEAM
        _steamShowInApp = IntegrationHelpers.CheckSteamShowInApp();
#endif
    }

    private void RefreshStartWithWindows()
    {
        StartWithWindowsText = PlatformServices.Current.Info.IsWindows
            ? Strings.ApplicationSettingsForm_cbStartWithWindows_Text
            : Strings.ApplicationSettingsWindow_RunAtSignIn;
        StartWithWindowsEnabled = false;

        try
        {
            if (!PlatformServices.Current.Startup.Support.IsSupported)
            {
                _startWithWindows = false;
                OnPropertyChanged(nameof(StartWithWindows));
                return;
            }

            StartupState state = InvokeOnMainThread(() => StartupManager.State);
            _startWithWindows = state == StartupState.Enabled || state == StartupState.EnabledByPolicy;
            OnPropertyChanged(nameof(StartWithWindows));

            if (state == StartupState.DisabledByUser)
            {
                if (PlatformServices.Current.Info.IsWindows)
                {
                    StartWithWindowsText = Strings.ApplicationSettingsForm_cbStartWithWindows_DisabledByUser_Text;
                }
            }
            else if (state == StartupState.DisabledByPolicy)
            {
                StartWithWindowsText = Strings.ApplicationSettingsForm_cbStartWithWindows_DisabledByPolicy_Text;
            }
            else if (state == StartupState.EnabledByPolicy)
            {
                StartWithWindowsText = Strings.ApplicationSettingsForm_cbStartWithWindows_EnabledByPolicy_Text;
            }
            else
            {
                StartWithWindowsEnabled = true;
            }
        }
        catch (Exception e)
        {
            DebugHelper.WriteException(e);
            StatusMessage = e.Message;
        }
    }

    private void UpdatePersonalFolderPreview()
    {
        try
        {
            string path = FileHelpers.SanitizePath(_personalFolderPath);
            if (string.IsNullOrEmpty(path))
            {
                path = StartupOptions.Portable ? AppPaths.PortablePersonalFolder : AppPaths.DefaultPersonalFolder;
            }
            else
            {
                path = FileHelpers.GetAbsolutePath(path);
            }

            PersonalFolderPreview = path;
        }
        catch (Exception e)
        {
            PersonalFolderPreview = Strings.ApplicationSettingsWindow_ErrorPrefix + " " + e.Message;
        }
    }

    private void UpdateScreenshotsFolderPreview()
    {
        try
        {
            ScreenshotsFolderPreview = TaskHelpers.GetScreenshotsFolder();
        }
        catch (Exception e)
        {
            ScreenshotsFolderPreview = Strings.ApplicationSettingsWindow_ErrorPrefix + " " + e.Message;
        }
    }

    private bool IsPage(string id) => SelectedNavigationItem?.Id == id;

    private void OnPageChanged()
    {
        OnPropertyChanged(nameof(IsGeneralPage));
        OnPropertyChanged(nameof(IsThemePage));
        OnPropertyChanged(nameof(IsIntegrationPage));
        OnPropertyChanged(nameof(IsPathsPage));
        OnPropertyChanged(nameof(IsSettingsPage));
        OnPropertyChanged(nameof(IsMainWindowPage));
        OnPropertyChanged(nameof(IsClipboardFormatsPage));
        OnPropertyChanged(nameof(IsUploadPage));
        OnPropertyChanged(nameof(IsHistoryPage));
        OnPropertyChanged(nameof(IsPrintPage));
        OnPropertyChanged(nameof(IsProxyPage));
        OnPropertyChanged(nameof(IsAdvancedPage));
    }

    private bool SetSetting<T>(T current, T value, Action<T> setter, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(current, value))
        {
            return false;
        }

        setter(value);
        OnPropertyChanged(propertyName);
        return true;
    }

    private void RefreshBufferSizeOptions()
    {
        BufferSizeOptions = Enumerable.Range(0, 14)
            .Select(power => new EnumOption<int>(power, ((long)(Math.Pow(2, power) * 1024)).ToSizeString(Settings.BinaryUnits, 0)))
            .ToArray();
        OnPropertyChanged(nameof(BufferSizeOptions));
        OnPropertyChanged(nameof(SelectedBufferSize));
    }

    private void FlushPersonalPath()
    {
        if (!_personalPathDirty)
        {
            return;
        }

        _personalPathDirty = false;

        try
        {
            bool changed = InvokeOnMainThread(() => PersonalPathManager.WriteConfig(FileHelpers.SanitizePath(_personalFolderPath)));
            if (changed)
            {
                RestartRequired = true;
            }
        }
        catch (Exception e)
        {
            DebugHelper.WriteException(e);
            StatusMessage = e.Message;
        }
    }

    private async Task UpdateApplicationAsync()
    {
        Task updateTask = InvokeOnMainThread(ApplicationSettingsRuntime.ReloadAsync);
        await updateTask;
    }

    private static IReadOnlyList<EnumOption<T>> CreateEnumOptions<T>() where T : struct, Enum =>
        Helpers.GetEnums<T>().Select(x => new EnumOption<T>(x, x.GetLocalizedDescription())).ToArray();

    private static IReadOnlyList<LanguageOption> CreateLanguageOptions() =>
        Helpers.GetEnums<SupportedLanguage>()
            .Select(x => new LanguageOption(
                x,
                x.GetLocalizedDescription(),
                LanguageFlags.Get(x),
                x == SupportedLanguage.Automatic ? AppIcons.Language : null))
            .ToArray();

    private static LanguageOption? Find(IReadOnlyList<LanguageOption> options, SupportedLanguage value) =>
        options.FirstOrDefault(x => x.Value == value);

    private static EnumOption<T>? Find<T>(IReadOnlyList<EnumOption<T>> options, T value) =>
        options.FirstOrDefault(x => EqualityComparer<T>.Default.Equals(x.Value, value));

    private static void InvokeOnMainThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Invoke(action);
        }
    }

    private static T InvokeOnMainThread<T>(Func<T> action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            return action();
        }

        return Dispatcher.UIThread.Invoke(action);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (!ApplicationLifecycle.IsClosing)
        {
            FlushPersonalPath();
            InvokeOnMainThread(ApplicationSettingsRuntime.Apply);
            SettingManager.SaveApplicationConfigAsync();
        }
    }
}
