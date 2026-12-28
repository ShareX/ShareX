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

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ShareX.AvaloniaUI.Controls;
using ShareX.AvaloniaUI.Windows;
using ShareX.HelpersLib;
using ShareX.Icons;
using ShareX.ImageEditor.Integration;
using ShareX.Localization;
using ShareX.Platform;
using ShareX.ScreenCaptureLib;
using ShareX.Tools;
using ShareX.UploadersLib;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingSize = System.Drawing.Size;

namespace ShareX;

internal sealed class TaskSettingsPageBuilder
{
    private static readonly string[] UploadInfoTokens =
    [
        "$result", "$url", "$shorturl", "$thumbnailurl", "$deletionurl", "$filepath", "$filename",
        "$filenamenoext", "$thumbnailfilename", "$thumbnailfilenamenoext", "$folderpath", "$foldername", "$uploadtime"
    ];

    private readonly TaskSettingsWindow _window;
    private readonly TaskSettings _settings;
    private readonly bool _isDefault;
    private readonly TaskSettingsGeneral _generalSettings;
    private readonly TaskSettingsImage _imageSettings;
    private readonly TaskSettingsCapture _captureSettings;
    private readonly TaskSettingsUpload _uploadSettings;
    private readonly TaskSettingsTools _toolsSettings;
    private readonly TaskSettingsAdvanced _advancedSettings;
    private readonly List<ExternalProgram> _externalPrograms;

    private readonly BoundValue<bool> _generalOverride;
    private readonly BoundValue<bool> _imageOverride;
    private readonly BoundValue<bool> _captureOverride;
    private readonly BoundValue<bool> _uploadOverride;
    private readonly BoundValue<bool> _toolsOverride;
    private readonly BoundValue<bool> _actionsOverride;
    private readonly BoundValue<bool> _advancedOverride;
    private ContextMenu? _activeCodeMenu;

    public TaskSettingsPageBuilder(TaskSettingsWindow window, TaskSettings settings, bool isDefault)
    {
        _window = window;
        _settings = settings;
        _isDefault = isDefault;

        _generalSettings = settings.GeneralSettings ?? new TaskSettingsGeneral();
        _imageSettings = settings.ImageSettings ?? new TaskSettingsImage();
        _captureSettings = settings.CaptureSettings ?? new TaskSettingsCapture();
        _uploadSettings = settings.UploadSettings ?? new TaskSettingsUpload();
        _toolsSettings = settings.ToolsSettings ?? new TaskSettingsTools();
        _advancedSettings = settings.AdvancedSettings ?? new TaskSettingsAdvanced();
        _externalPrograms = settings.ExternalPrograms ?? [];

        _generalOverride = OverrideValue(() => !_settings.UseDefaultGeneralSettings, value =>
        {
            _settings.UseDefaultGeneralSettings = !value;
            if (value) _settings.GeneralSettings = _generalSettings;
        });
        _imageOverride = OverrideValue(() => !_settings.UseDefaultImageSettings, value =>
        {
            _settings.UseDefaultImageSettings = !value;
            if (value) _settings.ImageSettings = _imageSettings;
        });
        _captureOverride = OverrideValue(() => !_settings.UseDefaultCaptureSettings, value =>
        {
            _settings.UseDefaultCaptureSettings = !value;
            if (value) _settings.CaptureSettings = _captureSettings;
        });
        _uploadOverride = OverrideValue(() => !_settings.UseDefaultUploadSettings, value =>
        {
            _settings.UseDefaultUploadSettings = !value;
            if (value) _settings.UploadSettings = _uploadSettings;
        });
        _toolsOverride = OverrideValue(() => !_settings.UseDefaultToolsSettings, value =>
        {
            _settings.UseDefaultToolsSettings = !value;
            if (value) _settings.ToolsSettings = _toolsSettings;
        });
        _actionsOverride = OverrideValue(() => !_settings.UseDefaultActions, value =>
        {
            _settings.UseDefaultActions = !value;
            if (value) _settings.ExternalPrograms = _externalPrograms;
        });
        _advancedOverride = OverrideValue(() => !_settings.UseDefaultAdvancedSettings, value =>
        {
            _settings.UseDefaultAdvancedSettings = !value;
            if (value) _settings.AdvancedSettings = _advancedSettings;
        });
    }

    public IReadOnlyDictionary<string, Control> BuildPages()
    {
        Dictionary<string, Control> pages = [];

        if (!_isDefault)
        {
            pages.Add("task", BuildTaskPage());
        }

        pages.Add("general", ParentPage("general", Strings.TaskSettingsWindow_General, AppIcons.Settings, _generalOverride, Strings.TaskSettingsWindow_OverrideGeneralSettings));
        pages.Add("general-notifications", BuildNotificationsPage());
        pages.Add("image", BuildImagePage());
        pages.Add("image-effects", BuildImageEffectsPage());
        pages.Add("image-sensitive-data", BuildSensitiveDataPage());
        pages.Add("image-thumbnail", BuildThumbnailPage());
        pages.Add("capture", BuildCapturePage());
        pages.Add("capture-region", BuildRegionCapturePage());
        pages.Add("capture-screen-recorder", BuildScreenRecorderPage());
        pages.Add("capture-ocr", BuildOcrPage());
        pages.Add("upload", ParentPage("upload", Strings.TaskSettingsWindow_Upload, AppIcons.Upload, _uploadOverride, Strings.TaskSettingsWindow_OverrideUploadSettings));
        pages.Add("upload-file-naming", BuildFileNamingPage());
        pages.Add("upload-clipboard", BuildClipboardUploadPage());
        pages.Add("upload-filters", BuildUploaderFiltersPage());
        pages.Add("tools", BuildToolsPage());
        pages.Add("tools-image-editor", BuildImageEditorPage());
        pages.Add("tools-mouse-highlighter", BuildMouseHighlighterPage());
        pages.Add("actions", BuildActionsPage());
        pages.Add("watch-folders", BuildWatchFoldersPage());
        pages.Add("advanced", BuildAdvancedPage());

        return pages;
    }

    private Control BuildTaskPage()
    {
        BoundValue<bool> afterCaptureOverride = OverrideValue(
            () => !_settings.UseDefaultAfterCaptureJob,
            value => _settings.UseDefaultAfterCaptureJob = !value);
        BoundValue<bool> afterUploadOverride = OverrideValue(
            () => !_settings.UseDefaultAfterUploadJob,
            value => _settings.UseDefaultAfterUploadJob = !value);
        BoundValue<bool> destinationsOverride = OverrideValue(
            () => !_settings.UseDefaultDestinations,
            value => _settings.UseDefaultDestinations = !value);

        Control afterCapture = TaskFlagsMenu(
            () => _settings.AfterCaptureJob,
            value => _settings.AfterCaptureJob = value,
            MainMenuBuilder.GetAfterCaptureTaskMenuOptions(),
            AppIcons.ImageUpload,
            TaskFeatureSupport.Get);
        BindEnabled(afterCapture, afterCaptureOverride);

        Control afterUpload = TaskFlagsMenu(
            () => _settings.AfterUploadJob,
            value => _settings.AfterUploadJob = value,
            MainMenuBuilder.GetAfterUploadTaskMenuOptions(),
            AppIcons.CloudUpload);
        BindEnabled(afterUpload, afterUploadOverride);

        Control destinations = DestinationMenu(_settings);
        BindEnabled(destinations, destinationsOverride);

        List<Control> accountControls = [];

        if (ApplicationState.UploadersConfigOrNull?.FTPAccountList.Count > 0)
        {
            BoundValue<bool> ftpOverride = new(_settings.OverrideFTP, value => _settings.OverrideFTP = value);
            ComboBox ftp = ObjectCombo(
                ApplicationState.UploadersConfig.FTPAccountList,
                () => ApplicationState.UploadersConfig.FTPAccountList[_settings.FTPIndex.BetweenOrDefault(0, ApplicationState.UploadersConfig.FTPAccountList.Count - 1)],
                value => _settings.FTPIndex = ApplicationState.UploadersConfig.FTPAccountList.IndexOf(value));
            BindEnabled(ftp, ftpOverride);
            accountControls.Add(Check(Strings.TaskSettingsWindow_OverrideDefaultFTPAccount, ftpOverride));
            accountControls.Add(Row(Strings.TaskSettingsWindow_FTPAccount, ftp));
        }

        if (ApplicationState.UploadersConfigOrNull?.CustomUploadersList.Count > 0)
        {
            BoundValue<bool> customOverride = new(_settings.OverrideCustomUploader, value => _settings.OverrideCustomUploader = value);
            ComboBox custom = ObjectCombo(
                ApplicationState.UploadersConfig.CustomUploadersList,
                () => ApplicationState.UploadersConfig.CustomUploadersList[_settings.CustomUploaderIndex.BetweenOrDefault(0, ApplicationState.UploadersConfig.CustomUploadersList.Count - 1)],
                value => _settings.CustomUploaderIndex = ApplicationState.UploadersConfig.CustomUploadersList.IndexOf(value));
            BindEnabled(custom, customOverride);
            accountControls.Add(Check(Strings.TaskSettingsWindow_OverrideDefaultCustomUploader, customOverride));
            accountControls.Add(Row(Strings.TaskSettingsWindow_CustomUploader, custom));
        }

        BoundValue<bool> folderOverride = new(_settings.OverrideScreenshotsFolder, value => _settings.OverrideScreenshotsFolder = value);
        TextBox folderText = Text(() => _settings.ScreenshotsFolder, value => _settings.ScreenshotsFolder = value);
        Button browseFolder = Button(Strings.TaskSettingsWindow_BrowseWithEllipsis, async () =>
        {
            string? path = await PickFolderAsync(Strings.TaskSettingsWindow_ChooseScreenshotsFolder);
            if (!string.IsNullOrEmpty(path))
            {
                ((BoundValue<string>)folderText.DataContext!).Value = path;
            }
        });
        BindEnabled(folderText, folderOverride);
        BindEnabled(browseFolder, folderOverride);
        Grid folderRow = InputWithButton(folderText, browseFolder);

        return Page("task", Strings.TaskSettingsWindow_Task, AppIcons.Keyboard,
            Card(Strings.TaskSettingsWindow_Task, Row(Strings.TaskSettingsWindow_TaskLabel, TaskMenu(() => _settings.Job, value => _settings.Job = value)),
                Row(Strings.TaskSettingsWindow_Description, Text(() => _settings.Description, value => _settings.Description = value))),
            Card(Strings.TaskSettingsWindow_AfterCaptureTasks, Check(Strings.TaskSettingsWindow_OverrideAfterCaptureTasks, afterCaptureOverride), afterCapture),
            Card(Strings.TaskSettingsWindow_AfterUploadTasks, Check(Strings.TaskSettingsWindow_OverrideAfterUploadTasks, afterUploadOverride), afterUpload),
            Card(Strings.TaskSettingsWindow_Destinations, Check(Strings.TaskSettingsWindow_OverrideDestinations, destinationsOverride), destinations),
            Card(Strings.TaskSettingsWindow_UploaderAccounts, accountControls.ToArray()),
            Card(Strings.TaskSettingsWindow_ScreenshotsFolder, Check(Strings.TaskSettingsWindow_OverrideScreenshotsFolder, folderOverride), folderRow));
    }

    private Control BuildNotificationsPage()
    {
        TaskSettingsGeneral general = _settings.GeneralSettings;
        BoundValue<bool> showToast = new(general.ShowToastNotificationAfterTaskCompleted, value => general.ShowToastNotificationAfterTaskCompleted = value);

        StackPanel toastOptions = new() { Spacing = 4 };
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_DurationSeconds, Number(() => (decimal)general.ToastWindowDuration, value => general.ToastWindowDuration = (float)value, 0, 60, 0.1m)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_FadeDurationSeconds, Number(() => (decimal)general.ToastWindowFadeDuration, value => general.ToastWindowFadeDuration = (float)value, 0, 10, 0.1m)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_Placement, EnumCombo(() => general.ToastWindowPlacement, value => general.ToastWindowPlacement = value)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_Monitor, ToastMonitorCombo(general)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_Width, Number(() => general.ToastWindowSize.Width, value => general.ToastWindowSize = new DrawingSize((int)value, general.ToastWindowSize.Height), 100, 2000)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_Height, Number(() => general.ToastWindowSize.Height, value => general.ToastWindowSize = new DrawingSize(general.ToastWindowSize.Width, (int)value), 50, 2000)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_LeftClickAction, EnumCombo(() => general.ToastWindowLeftClickAction, value => general.ToastWindowLeftClickAction = value)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_RightClickAction, EnumCombo(() => general.ToastWindowRightClickAction, value => general.ToastWindowRightClickAction = value)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_MiddleClickAction, EnumCombo(() => general.ToastWindowMiddleClickAction, value => general.ToastWindowMiddleClickAction = value)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_NotificationButtonSize, Number(() => general.ToastWindowButtonSize,
            value => general.ToastWindowButtonSize = (int)value, 16, 128)));
        toastOptions.Children.Add(Row(Strings.TaskSettingsWindow_NotificationButtonsLabel, Button(Strings.TaskSettingsWindow_ConfigureWithEllipsis, () =>
            _window.ShowNotificationButtonsEditor(general.ToastWindowButtons, buttons => general.ToastWindowButtons = buttons))));
        toastOptions.Children.Add(Check(Strings.TaskSettingsWindow_AutomaticallyHideOnScreenCapture, () => general.ToastWindowAutoHide, value => general.ToastWindowAutoHide = value));
        toastOptions.Children.Add(Check(Strings.TaskSettingsWindow_DisableToastNotificationsOnFullscreen, () => general.DisableNotificationsOnFullscreen, value => general.DisableNotificationsOnFullscreen = value));
        BindEnabled(toastOptions, showToast);

        return Page("general-notifications", Strings.TaskSettingsWindow_Notifications, AppIcons.Bell,
            WithSoundSupport(EnabledCard(_generalOverride, Strings.TaskSettingsWindow_Sounds,
                Check(Strings.TaskSettingsWindow_PlaySoundAfterCaptureIsMade, () => general.PlaySoundAfterCapture,
                    SetIfSoundSupported<bool>(value => general.PlaySoundAfterCapture = value)),
                Check(Strings.TaskSettingsWindow_PlaySoundAfterTaskIsCompleted, () => general.PlaySoundAfterUpload,
                    SetIfSoundSupported<bool>(value => general.PlaySoundAfterUpload = value)),
                Check(Strings.TaskSettingsWindow_PlaySoundAfterActionIsCompleted, () => general.PlaySoundAfterAction,
                    SetIfSoundSupported<bool>(value => general.PlaySoundAfterAction = value)))),
            EnabledCard(_generalOverride, Strings.TaskSettingsWindow_ToastNotification,
                Check(Strings.TaskSettingsWindow_ShowToastNotificationAfterTaskIsCompleted, showToast), toastOptions),
            WithSoundSupport(EnabledCard(_generalOverride, Strings.TaskSettingsWindow_CustomSounds,
                SoundPath(Strings.TaskSettingsWindow_UseCustomCaptureSound, () => general.UseCustomCaptureSound, value => general.UseCustomCaptureSound = value,
                    () => general.CustomCaptureSoundPath, value => general.CustomCaptureSoundPath = value),
                SoundPath(Strings.TaskSettingsWindow_UseCustomTaskCompletedSound, () => general.UseCustomTaskCompletedSound, value => general.UseCustomTaskCompletedSound = value,
                    () => general.CustomTaskCompletedSoundPath, value => general.CustomTaskCompletedSoundPath = value),
                SoundPath(Strings.TaskSettingsWindow_UseCustomActionCompletedSound, () => general.UseCustomActionCompletedSound, value => general.UseCustomActionCompletedSound = value,
                    () => general.CustomActionCompletedSoundPath, value => general.CustomActionCompletedSoundPath = value),
                SoundPath(Strings.TaskSettingsWindow_UseCustomErrorSound, () => general.UseCustomErrorSound, value => general.UseCustomErrorSound = value,
                    () => general.CustomErrorSoundPath, value => general.CustomErrorSoundPath = value))));
    }

    private Control BuildImagePage()
    {
        TaskSettingsImage image = _settings.ImageSettings;
        BoundValue<bool> autoJpeg = new(image.ImageAutoUseJPEG, value => image.ImageAutoUseJPEG = value);
        NumericUpDown autoJpegSize = Number(() => image.ImageAutoUseJPEGSize, value => image.ImageAutoUseJPEGSize = (int)value, 0, int.MaxValue);
        CheckBox autoQuality = Check(Strings.TaskSettingsWindow_AdjustJPEGQualityAutomaticallyToKeepImageSizeNearTheSpecifiedSize, () => image.ImageAutoJPEGQuality, value => image.ImageAutoJPEGQuality = value);
        BindEnabled(autoJpegSize, autoJpeg);
        BindEnabled(autoQuality, autoJpeg);

        StackPanel pngOptions = new()
        {
            Spacing = 4,
            Children =
            {
                Row(Strings.TaskSettingsWindow_PNGBitDepth, EnumCombo(() => image.ImagePNGBitDepth, value => image.ImagePNGBitDepth = value)),
                Row(Strings.TaskSettingsWindow_PNGCompressionLevel,
                    ObjectCombo(Enumerable.Range(0, 10), () => Math.Clamp(image.ImagePNGCompressionLevel, 0, 9),
                        value => image.ImagePNGCompressionLevel = value),
                    Strings.TaskSettingsWindow_PNGCompressionHint),
                Row(Strings.TaskSettingsWindow_PNGFilter, ObjectCombo(
                    new[] { SKPngEncoderFilterFlags.AllFilters, SKPngEncoderFilterFlags.None, SKPngEncoderFilterFlags.Sub,
                        SKPngEncoderFilterFlags.Up, SKPngEncoderFilterFlags.Avg, SKPngEncoderFilterFlags.Paeth },
                    () => image.ImagePNGFilter, value => image.ImagePNGFilter = value, value => value switch
                    {
                        SKPngEncoderFilterFlags.None => Strings.TaskSettingsWindow_PNGFilterNone,
                        SKPngEncoderFilterFlags.Sub => Strings.TaskSettingsWindow_PNGFilterSub,
                        SKPngEncoderFilterFlags.Up => Strings.TaskSettingsWindow_PNGFilterUp,
                        SKPngEncoderFilterFlags.Avg => Strings.TaskSettingsWindow_PNGFilterAverage,
                        SKPngEncoderFilterFlags.Paeth => Strings.TaskSettingsWindow_PNGFilterPaeth,
                        _ => Strings.TaskSettingsWindow_PNGFilterAutomatic
                    }))
            }
        };
        StackPanel jpegOptions = new()
        {
            Spacing = 4,
            Children =
            {
                Row(Strings.TaskSettingsWindow_JPEGQuality, Number(() => image.ImageJPEGQuality, value => image.ImageJPEGQuality = (int)value, 0, 100)),
                Row(Strings.TaskSettingsWindow_JPEGSubsampling, ObjectCombo(
                    new[] { SKJpegEncoderDownsample.Downsample420, SKJpegEncoderDownsample.Downsample422, SKJpegEncoderDownsample.Downsample444 },
                    () => image.ImageJPEGSubsampling, value => image.ImageJPEGSubsampling = value, value => value switch
                    {
                        SKJpegEncoderDownsample.Downsample422 => Strings.TaskSettingsWindow_JPEGSubsampling422,
                        SKJpegEncoderDownsample.Downsample444 => Strings.TaskSettingsWindow_JPEGSubsampling444,
                        _ => Strings.TaskSettingsWindow_JPEGSubsampling420
                    }), Strings.TaskSettingsWindow_JPEGSubsamplingHint)
            }
        };
        Control gifOptions = Row(Strings.TaskSettingsWindow_GIFQuality, EnumCombo(() => image.ImageGIFQuality, value => image.ImageGIFQuality = value));
        Control bmpOptions = Row(Strings.TaskSettingsWindow_BMPBitDepth, EnumCombo(() => image.ImageBMPBitDepth, value => image.ImageBMPBitDepth = value));
        Control webpQuality = Row(Strings.TaskSettingsWindow_WebPQuality,
            Number(() => image.ImageWebPQuality, value => image.ImageWebPQuality = (int)value, 0, 100));
        Control webpCompressionEffort = Row(Strings.TaskSettingsWindow_WebPCompressionEffort,
            Number(() => image.ImageWebPCompressionEffort, value => image.ImageWebPCompressionEffort = (int)value, 0, 100),
            Strings.TaskSettingsWindow_WebPCompressionEffortHint);
        void UpdateWebPOptionsVisibility()
        {
            webpQuality.IsVisible = !image.ImageWebPLossless;
            webpCompressionEffort.IsVisible = image.ImageWebPLossless;
        }
        StackPanel webpOptions = new()
        {
            Spacing = 4,
            Children =
            {
                Check(Strings.TaskSettingsWindow_WebPLossless, () => image.ImageWebPLossless, value =>
                {
                    image.ImageWebPLossless = value;
                    UpdateWebPOptionsVisibility();
                    _window.RefreshSettingsSearch();
                }),
                webpQuality,
                webpCompressionEffort
            }
        };
        UpdateWebPOptionsVisibility();
        Border automaticJpeg = new()
        {
            Child = EnabledCard(_imageOverride, Strings.TaskSettingsWindow_AutomaticJPEG,
                Check(Strings.TaskSettingsWindow_UseJPEGIfImageSizeIsBiggerThanTheSpecifiedSize, autoJpeg),
                Row(Strings.TaskSettingsWindow_SizeLimitKB, autoJpegSize), autoQuality)
        };
        SettingsSearch.SetIsAvailabilityContainer(pngOptions, true);
        SettingsSearch.SetIsAvailabilityContainer(jpegOptions, true);
        SettingsSearch.SetIsAvailabilityContainer(gifOptions, true);
        SettingsSearch.SetIsAvailabilityContainer(bmpOptions, true);
        SettingsSearch.SetIsAvailabilityContainer(webpOptions, true);
        SettingsSearch.SetIsAvailabilityContainer(webpQuality, true);
        SettingsSearch.SetIsAvailabilityContainer(webpCompressionEffort, true);
        SettingsSearch.SetIsAvailabilityContainer(automaticJpeg, true);

        void UpdateEncoderVisibility(EImageFormat format)
        {
            pngOptions.IsVisible = format == EImageFormat.PNG;
            jpegOptions.IsVisible = format == EImageFormat.JPEG;
            gifOptions.IsVisible = format == EImageFormat.GIF;
            bmpOptions.IsVisible = format == EImageFormat.BMP;
            webpOptions.IsVisible = format == EImageFormat.WEBP;
            automaticJpeg.IsVisible = format != EImageFormat.JPEG;
        }

        UpdateEncoderVisibility(Enum.IsDefined(image.ImageFormat) ? image.ImageFormat : EImageFormat.PNG);

        return Page("image", Strings.TaskSettingsWindow_Image, AppIcons.Image,
            OverrideCard(_imageOverride, Strings.TaskSettingsWindow_OverrideImageSettings),
            EnabledCard(_imageOverride, Strings.TaskSettingsWindow_ImageQuality,
                Row(Strings.TaskSettingsWindow_ImageFormat, EnumCombo(() => image.ImageFormat, value =>
                {
                    image.ImageFormat = value;
                    UpdateEncoderVisibility(value);
                    _window.RefreshSettingsSearch();
                })),
                pngOptions, jpegOptions, gifOptions, bmpOptions, webpOptions,
                Row(Strings.TaskSettingsWindow_IfFileExists, EnumCombo(() => image.FileExistAction, value => image.FileExistAction = value))),
            automaticJpeg);
    }

    private Control BuildImageEffectsPage()
    {
        TaskSettingsImage image = _settings.ImageSettings;
        return Page("image-effects", Strings.TaskSettingsWindow_Effects, AppIcons.MagicWand,
            EnabledCard(_imageOverride, Strings.TaskSettingsWindow_ImageEffects,
                Check(Strings.TaskSettingsWindow_ShowImageEffectsWindowAfterCapture, () => image.ShowImageEffectsWindowAfterCapture, value => image.ShowImageEffectsWindowAfterCapture = value),
                Check(Strings.TaskSettingsWindow_OnlyApplyEffectsToRegionCapture, () => image.ImageEffectOnlyRegionCapture, value => image.ImageEffectOnlyRegionCapture = value),
                Check(Strings.TaskSettingsWindow_UseRandomImageEffect, () => image.UseRandomImageEffect, value => image.UseRandomImageEffect = value),
                Button(Strings.TaskSettingsWindow_ImageEffectsConfigurationWithEllipsis, () => TaskHelpers.OpenImageEffectsSingleton(_settings)),
                Hint(Strings.TaskSettingsWindow_YouCanEnableOrDisableImageEffectsFromAfterCaptureTasksAddImageEffects)));
    }

    private Control BuildSensitiveDataPage()
    {
        SensitiveDataOptions options = _settings.ImageSettings.SensitiveDataOptions ??= new SensitiveDataOptions();

        // One pattern per line. Lines are not trimmed, since spaces can be part of a pattern.
        TextBox customPatterns = Text(() => string.Join(Environment.NewLine, options.CustomPatterns),
            value => options.CustomPatterns = value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Where(pattern => !string.IsNullOrWhiteSpace(pattern)).ToList());
        customPatterns.AcceptsReturn = true;
        customPatterns.TextWrapping = TextWrapping.NoWrap;
        customPatterns.MinHeight = 80;

        return Page("image-sensitive-data", Strings.TaskSettingsWindow_SensitiveData, AppIcons.Shield,
            EnabledCard(_imageOverride, Strings.TaskSettingsWindow_CensorSensitiveData,
                // A check box label treats "_" as an access key, so "API_KEY=" needs it doubled to show it.
                Check(Strings.TaskSettingsWindow_SensitiveDataPasswords.Replace("_", "__"), () => options.CensorPasswords, value => options.CensorPasswords = value),
                Check(Strings.TaskSettingsWindow_SensitiveDataAPIKeys, () => options.CensorAPIKeys, value => options.CensorAPIKeys = value),
                Check(Strings.TaskSettingsWindow_SensitiveDataIPAddresses, () => options.CensorIPAddresses, value => options.CensorIPAddresses = value),
                Check(Strings.TaskSettingsWindow_SensitiveDataEmailAddresses, () => options.CensorEmailAddresses, value => options.CensorEmailAddresses = value),
                Check(Strings.TaskSettingsWindow_SensitiveDataCreditCardNumbers, () => options.CensorCreditCardNumbers, value => options.CensorCreditCardNumbers = value),
                Check(Strings.TaskSettingsWindow_SensitiveDataCPF, () => options.CensorCPF, value => options.CensorCPF = value),
                Check(Strings.TaskSettingsWindow_SensitiveDataCNPJ, () => options.CensorCNPJ, value => options.CensorCNPJ = value),
                Check(Strings.TaskSettingsWindow_SensitiveDataPhoneNumbers, () => options.CensorPhoneNumbers, value => options.CensorPhoneNumbers = value),
                Row(Strings.TaskSettingsWindow_SensitiveDataCensorMethod, EnumCombo(() => options.CensorMethod, value => options.CensorMethod = value)),
                Hint(Strings.TaskSettingsWindow_SensitiveDataHint)),
            EnabledCard(_imageOverride, Strings.TaskSettingsWindow_SensitiveDataCustomPatterns,
                customPatterns,
                Hint(Strings.TaskSettingsWindow_SensitiveDataCustomPatternsHint)));
    }

    private Control BuildThumbnailPage()
    {
        TaskSettingsImage image = _settings.ImageSettings;
        BoundValue<string> name = new(image.ThumbnailName, value => image.ThumbnailName = value);
        TextBlock preview = Hint(Strings.TaskSettingsWindow_ImageNameSample + image.ThumbnailName + ".jpg");
        name.PropertyChanged += (_, _) => preview.Text = Strings.TaskSettingsWindow_ImageNameSample + name.Value + ".jpg";

        return Page("image-thumbnail", Strings.TaskSettingsWindow_Thumbnail, AppIcons.Images,
            EnabledCard(_imageOverride, Strings.TaskSettingsWindow_Thumbnail,
                Row(Strings.TaskSettingsWindow_Width, Number(() => image.ThumbnailWidth, value => image.ThumbnailWidth = (int)value, 0, 10000)),
                Row(Strings.TaskSettingsWindow_Height, Number(() => image.ThumbnailHeight, value => image.ThumbnailHeight = (int)value, 0, 10000)),
                Row(Strings.TaskSettingsWindow_ThumbnailName, Text(name)),
                Row(Strings.TaskSettingsWindow_Preview, preview),
                Check(Strings.TaskSettingsWindow_CreateThumbnailOnlyIfImageIsBiggerThanThumbnailSize, () => image.ThumbnailCheckSize, value => image.ThumbnailCheckSize = value)));
    }

    private Control BuildCapturePage()
    {
        TaskSettingsCapture capture = _settings.CaptureSettings;
        BoundValue<bool> transparent = new(capture.CaptureTransparent,
            SetIfCaptureSupported<bool>(ScreenCaptureFeatures.TransparentWindow, value => capture.CaptureTransparent = value));
        CheckBox shadow = Check(Strings.TaskSettingsWindow_CaptureWindowWithShadow, () => capture.CaptureShadow,
            SetIfCaptureSupported<bool>(ScreenCaptureFeatures.TransparentWindow, value => capture.CaptureShadow = value));
        NumericUpDown shadowOffset = Number(() => capture.CaptureShadowOffset,
            SetIfCaptureSupported<decimal>(ScreenCaptureFeatures.TransparentWindow, value => capture.CaptureShadowOffset = (int)value), 0, 1000);
        BindEnabled(shadow, transparent);
        BindEnabled(shadowOffset, transparent);

        BoundValue<decimal?> regionX = NumericValue(capture.CaptureCustomRegion.X, value =>
            capture.CaptureCustomRegion = new DrawingRectangle((int)(value ?? 0), capture.CaptureCustomRegion.Y, capture.CaptureCustomRegion.Width, capture.CaptureCustomRegion.Height));
        BoundValue<decimal?> regionY = NumericValue(capture.CaptureCustomRegion.Y, value =>
            capture.CaptureCustomRegion = new DrawingRectangle(capture.CaptureCustomRegion.X, (int)(value ?? 0), capture.CaptureCustomRegion.Width, capture.CaptureCustomRegion.Height));
        BoundValue<decimal?> regionWidth = NumericValue(capture.CaptureCustomRegion.Width, value =>
            capture.CaptureCustomRegion = new DrawingRectangle(capture.CaptureCustomRegion.X, capture.CaptureCustomRegion.Y, (int)(value ?? 0), capture.CaptureCustomRegion.Height));
        BoundValue<decimal?> regionHeight = NumericValue(capture.CaptureCustomRegion.Height, value =>
            capture.CaptureCustomRegion = new DrawingRectangle(capture.CaptureCustomRegion.X, capture.CaptureCustomRegion.Y, capture.CaptureCustomRegion.Width, (int)(value ?? 0)));

        Button selectRegion = Button(Strings.TaskSettingsWindow_SelectRegionWithEllipsis, async () =>
        {
            var selection = await RegionCaptureTasks.GetRectangleRegionAsync(capture.RegionCaptureOptions);
            if (selection != null)
            {
                DrawingRectangle rectangle = selection.Value.Rectangle;
                regionX.Value = rectangle.X;
                regionY.Value = rectangle.Y;
                regionWidth.Value = rectangle.Width;
                regionHeight.Value = rectangle.Height;
            }
        });

        Grid regionGrid = new()
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,130,Auto,130"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 4
        };
        AddGridLabel(regionGrid, Strings.TaskSettingsWindow_X, 0, 0);
        AddGridControl(regionGrid, Number(regionX, -100000, 100000), 0, 1);
        AddGridLabel(regionGrid, Strings.TaskSettingsWindow_Y, 0, 2);
        AddGridControl(regionGrid, Number(regionY, -100000, 100000), 0, 3);
        AddGridLabel(regionGrid, Strings.TaskSettingsWindow_Width, 1, 0);
        AddGridControl(regionGrid, Number(regionWidth, 0, 100000), 1, 1);
        AddGridLabel(regionGrid, Strings.TaskSettingsWindow_Height, 1, 2);
        AddGridControl(regionGrid, Number(regionHeight, 0, 100000), 1, 3);

        return Page("capture", Strings.TaskSettingsWindow_Capture, AppIcons.Camera,
            OverrideCard(_captureOverride, Strings.TaskSettingsWindow_OverrideCaptureSettings),
            EnabledCard(_captureOverride, Strings.TaskSettingsWindow_Screenshots,
                Check(Strings.TaskSettingsWindow_ShowCursorInScreenshots, () => capture.ShowCursor, value => capture.ShowCursor = value),
                Row(Strings.TaskSettingsWindow_ScreenshotDelaySeconds, Number(() => capture.ScreenshotDelay, value => capture.ScreenshotDelay = value, 0, 60, 0.1m)),
                WithCaptureSupport(Check(Strings.TaskSettingsWindow_CaptureWindowWithTransparency, transparent), ScreenCaptureFeatures.TransparentWindow),
                WithCaptureSupport(shadow, ScreenCaptureFeatures.TransparentWindow),
                WithCaptureSupport(Row(Strings.TaskSettingsWindow_ShadowOffset, shadowOffset), ScreenCaptureFeatures.TransparentWindow),
                WithCaptureSupport(Check(Strings.TaskSettingsWindow_CaptureClientAreaForWindowCaptures, () => capture.CaptureClientArea,
                    SetIfCaptureSupported<bool>(ScreenCaptureFeatures.WindowClientArea, value => capture.CaptureClientArea = value)), ScreenCaptureFeatures.WindowClientArea),
                WithCaptureSupport(Check(Strings.TaskSettingsWindow_HideTaskbarWhenItIntersectsACapturedWindow, () => capture.CaptureAutoHideTaskbar,
                    SetIfCaptureSupported<bool>(ScreenCaptureFeatures.HideTaskbar, value => capture.CaptureAutoHideTaskbar = value)), ScreenCaptureFeatures.HideTaskbar),
                WithSupport(Check(Strings.TaskSettingsWindow_AutomaticallyHideDesktopIcons, () => capture.CaptureAutoHideDesktopIcons, value =>
                {
                    if (PlatformServices.Current.Shell.DesktopIconsSupport.IsSupported)
                    {
                        capture.CaptureAutoHideDesktopIcons = value;
                    }
                }), PlatformServices.Current.Shell.DesktopIconsSupport),
                WithCaptureSupport(Check(Strings.TaskSettingsWindow_HDRScreenshotColorCorrector, () => capture.HDRScreenshotColorCorrection,
                    SetIfCaptureSupported<bool>(ScreenCaptureFeatures.HdrToneMapping, value => capture.HDRScreenshotColorCorrection = value)), ScreenCaptureFeatures.HdrToneMapping)),
            EnabledCard(_captureOverride, Strings.TaskSettingsWindow_PreconfiguredRegion, regionGrid, selectRegion),
            EnabledCard(_captureOverride, Strings.TaskSettingsWindow_PreconfiguredWindow,
                Row(Strings.TaskSettingsWindow_WindowTitle, Text(() => capture.CaptureCustomWindow, value => capture.CaptureCustomWindow = value))));
    }

    private Control BuildRegionCapturePage()
    {
        RegionCaptureOptions options = _captureSettings.RegionCaptureOptions;
        IPlatformServices platform = PlatformServices.Current;
        FeatureSupport windowSupport = platform.Windows.Support;
        FeatureSupport controlSupport = TaskFeatureSupport.Require(windowSupport,
            platform.WindowManagement.GetSupport(WindowManagementFeature.ChildControls));
        BoundValue<bool> detectWindows = new(options.DetectWindows, value => options.DetectWindows = value);
        CheckBox detectControls = Check(Strings.TaskSettingsWindow_AlsoDetectControlsInsideWindows, () => options.DetectControls, value => options.DetectControls = value);
        BindEnabled(detectControls, detectWindows);

        // Multi region mode keeps regions open for editing, so it always overrides quick capture.
        BoundValue<bool> multiRegion = new(options.MultiRegionMode, value => options.MultiRegionMode = value);
        CheckBox quickCapture = Check(Strings.TaskSettingsWindow_QuickCapture, () => options.QuickCapture, value => options.QuickCapture = value);
        BindEnabled(quickCapture, multiRegion, invert: true);

        BoundValue<bool> customInfo = new(options.UseCustomInfoText, value => options.UseCustomInfoText = value);
        TextBox customInfoText = PixelInfoText(new(options.CustomInfoText,
            value => options.CustomInfoText = value.Replace("\r\n", "$n").Replace("\n", "$n")));
        BindEnabled(customInfoText, customInfo);

        BoundValue<bool> magnifier = new(options.ShowMagnifier, value => options.ShowMagnifier = value);
        CheckBox squareMagnifier = Check(Strings.TaskSettingsWindow_UseSquareMagnifier, () => options.UseSquareMagnifier, value => options.UseSquareMagnifier = value);
        NumericUpDown magnifierSize = Number(() => options.MagnifierSize, value => options.MagnifierSize = (int)value,
            RegionCaptureOptions.MagnifierSizeMinimum, RegionCaptureOptions.MagnifierSizeMaximum);
        NumericUpDown pixelCount = Number(() => options.MagnifierPixelCount, value => options.MagnifierPixelCount = (int)value,
            RegionCaptureOptions.MagnifierPixelCountMinimum, RegionCaptureOptions.MagnifierPixelCountMaximum);
        BindEnabled(squareMagnifier, magnifier);
        BindEnabled(magnifierSize, magnifier);
        BindEnabled(pixelCount, magnifier);

        BoundValue<bool> customToolbarButtonSize = new(options.UseCustomToolbarButtonSize, value => options.UseCustomToolbarButtonSize = value);
        NumericUpDown toolbarButtonSize = Number(() => options.ToolbarButtonSize, value => options.ToolbarButtonSize = (int)value,
            RegionCaptureOptions.ToolbarButtonSizeMinimum, RegionCaptureOptions.ToolbarButtonSizeMaximum);
        BindEnabled(toolbarButtonSize, customToolbarButtonSize);

        return Page("capture-region", Strings.TaskSettingsWindow_RegionCapture, AppIcons.Crop,
            EnabledCard(_captureOverride, Strings.TaskSettingsWindow_Selection,
                quickCapture,
                Check(Strings.TaskSettingsWindow_MultiRegionMode, multiRegion),
                WithSupport(Check(Strings.TaskSettingsWindow_DetectWindowRegions, detectWindows), windowSupport),
                WithSupport(detectControls, controlSupport),
                Check(Strings.TaskSettingsWindow_RestrictCaptureAndCursorToTheActiveMonitor, () => options.ActiveMonitorMode, value => options.ActiveMonitorMode = value),
                Row(Strings.TaskSettingsWindow_BackgroundDimStrengthPercent, Number(() => options.BackgroundDimStrength, value => options.BackgroundDimStrength = (int)value, 0, 100)),
                Check(Strings.TaskSettingsWindow_DimHoveredWindowsAndControls, () => options.DimAllExceptSelection, value => options.DimAllExceptSelection = value),
                Check(Strings.TaskSettingsWindow_CompactRegionCaptureToolbar, () => options.CompactToolbar, value => options.CompactToolbar = value),
                Check(Strings.TaskSettingsWindow_UseCustomToolbarButtonSize, customToolbarButtonSize),
                Row(Strings.TaskSettingsWindow_ToolbarButtonSizePixels, toolbarButtonSize),
                Button(Strings.TaskSettingsWindow_CustomizeToolbarWithEllipsis, () => _window.ShowRegionCaptureToolbarEditor(options))),
            EnabledCard(_captureOverride, Strings.TaskSettingsWindow_MouseActions,
                Row(Strings.TaskSettingsWindow_RightClick, EnumCombo(() => options.RegionCaptureActionRightClick, value => options.RegionCaptureActionRightClick = value)),
                Row(Strings.TaskSettingsWindow_MiddleClick, EnumCombo(() => options.RegionCaptureActionMiddleClick, value => options.RegionCaptureActionMiddleClick = value)),
                Row(Strings.TaskSettingsWindow_Mouse4Click, EnumCombo(() => options.RegionCaptureActionX1Click, value => options.RegionCaptureActionX1Click = value)),
                Row(Strings.TaskSettingsWindow_Mouse5Click, EnumCombo(() => options.RegionCaptureActionX2Click, value => options.RegionCaptureActionX2Click = value)),
                Row(Strings.TaskSettingsWindow_MouseWheel, EnumCombo(() => options.MagnifierScrollAction, value => options.MagnifierScrollAction = value),
                    Strings.TaskSettingsWindow_MouseWheelTooltip)),
            EnabledCard(_captureOverride, Strings.TaskSettingsWindow_InformationAndMagnifier,
                Check(Strings.TaskSettingsWindow_ShowPositionAndSizeInfo, () => options.ShowInfo, value => options.ShowInfo = value),
                Check(Strings.TaskSettingsWindow_UseCustomInfoText, customInfo), customInfoText,
                Check(Strings.TaskSettingsWindow_ShowMagnifierNearCursor, magnifier), squareMagnifier,
                Row(Strings.TaskSettingsWindow_MagnifierSize, magnifierSize),
                Row(Strings.TaskSettingsWindow_MagnifierPixelCount, pixelCount),
                Check(Strings.TaskSettingsWindow_ShowCenterCrosshair, () => options.ShowCenterCrosshair, value => options.ShowCenterCrosshair = value),
                Check(Strings.TaskSettingsWindow_ShowScreenWideCrosshair, () => options.ShowScreenCrosshair, value => options.ShowScreenCrosshair = value)));
    }

    private Control BuildScreenRecorderPage()
    {
        TaskSettingsCapture capture = _settings.CaptureSettings;
        BoundValue<bool> native = new(capture.ScreenRecordUseNative, value => capture.ScreenRecordUseNative = value);
        BoundValue<bool> recordSystemAudio = new(capture.ScreenRecordSystemAudio, value => capture.ScreenRecordSystemAudio = value);
        Control systemAudio = Check(Strings.TaskSettingsWindow_NativeRecorderSystemAudio, recordSystemAudio);
        ComboBox systemAudioDevices = AudioDeviceCombo(PlatformServices.Current.NativeScreenRecorder.GetSystemAudioDevices,
            () => capture.ScreenRecordSystemAudioDeviceId, value => capture.ScreenRecordSystemAudioDeviceId = value,
            Strings.TaskSettingsWindow_NativeRecorderDefaultSystemAudioDevice, Strings.TaskSettingsWindow_NativeRecorderUnavailableSystemAudioDevice);
        BindEnabled(systemAudioDevices, recordSystemAudio);
        Control systemAudioDevice = Row(Strings.TaskSettingsWindow_NativeRecorderSystemAudioDevice, systemAudioDevices);
        BoundValue<bool> recordMicrophone = new(capture.ScreenRecordMicrophone, value => capture.ScreenRecordMicrophone = value);
        Control microphone = Check(Strings.TaskSettingsWindow_NativeRecorderMicrophone, recordMicrophone);
        ComboBox microphones = AudioDeviceCombo(PlatformServices.Current.NativeScreenRecorder.GetMicrophones,
            () => capture.ScreenRecordMicrophoneDeviceId, value => capture.ScreenRecordMicrophoneDeviceId = value,
            Strings.TaskSettingsWindow_NativeRecorderDefaultMicrophone, Strings.TaskSettingsWindow_NativeRecorderUnavailableMicrophone);
        BindEnabled(microphones, recordMicrophone);
        Control microphoneDevice = Row(Strings.TaskSettingsWindow_NativeRecorderMicrophoneDevice, microphones);
        Control hardware = Check(Strings.TaskSettingsWindow_NativeRecorderHardware, () => capture.ScreenRecordRequireHardwareEncoder, value => capture.ScreenRecordRequireHardwareEncoder = value);
        NumericUpDown bitrateControl = Number(() => capture.ScreenRecordVideoBitrate, value => capture.ScreenRecordVideoBitrate = (int)value, 100, 200000, 100);
        bitrateControl.Width = 160;
        Control bitrate = Row(Strings.TaskSettingsWindow_NativeRecorderBitrate, bitrateControl);
        Control hdrToneMapping = Check(Strings.TaskSettingsWindow_NativeRecorderHDRToneMapping, () => capture.ScreenRecordHDRToneMapping, value => capture.ScreenRecordHDRToneMapping = value);
        BoundValue<bool> recordCamera = new(capture.ScreenRecordCamera, value => capture.ScreenRecordCamera = value);
        Control cameraEnabled = Check(Strings.TaskSettingsWindow_NativeRecorderCamera_Enabled, recordCamera);
        ComboBox cameras = CaptureDeviceCombo(() => PlatformServices.Current.NativeScreenRecorder.GetCameras().Select(device => (device.Id, device.Name)).ToArray(),
            () => capture.ScreenRecordCameraDeviceId, value => capture.ScreenRecordCameraDeviceId = value,
            Strings.TaskSettingsWindow_NativeRecorderCamera_DefaultDevice, Strings.TaskSettingsWindow_NativeRecorderCamera_UnavailableDevice,
            Strings.TaskSettingsWindow_NativeRecorderCamera_NoDevices);
        Control cameraDevice = Row(Strings.TaskSettingsWindow_NativeRecorderCamera_Device, cameras);
        Control cameraResolution = Row(Strings.TaskSettingsWindow_NativeRecorderCamera_Resolution,
            ObjectCombo(Enum.GetValues<CameraCaptureResolution>(), () => capture.ScreenRecordCameraResolution,
                value => capture.ScreenRecordCameraResolution = value, value => value switch
                {
                    CameraCaptureResolution.Size640x480 => "640 × 480",
                    CameraCaptureResolution.Size1920x1080 => "1920 × 1080",
                    _ => "1280 × 720"
                }));
        Control cameraFps = Row(Strings.TaskSettingsWindow_NativeRecorderCamera_FPS,
            Number(() => capture.ScreenRecordCameraFPS, value => capture.ScreenRecordCameraFPS = (int)value, 1, 60));
        Control cameraPosition = Row(Strings.TaskSettingsWindow_Placement,
            ObjectCombo(Enum.GetValues<CameraOverlayPosition>(), () => capture.ScreenRecordCameraPosition,
                value => capture.ScreenRecordCameraPosition = value, value => value switch
                {
                    CameraOverlayPosition.TopLeft => Strings.ApplicationSettingsWindow_TopLeft,
                    CameraOverlayPosition.TopRight => Strings.ApplicationSettingsWindow_TopRight,
                    CameraOverlayPosition.BottomLeft => Strings.ApplicationSettingsWindow_BottomLeft,
                    _ => Strings.ApplicationSettingsWindow_BottomRight
                }));
        Control cameraWidth = Row(Strings.TaskSettingsWindow_NativeRecorderCamera_Width,
            Number(() => capture.ScreenRecordCameraWidthPercent, value => capture.ScreenRecordCameraWidthPercent = (int)value, 5, 50));
        Control cameraShape = Row(Strings.TaskSettingsWindow_NativeRecorderCamera_Shape,
            ObjectCombo(Enum.GetValues<CameraOverlayShape>(), () => capture.ScreenRecordCameraShape,
                value => capture.ScreenRecordCameraShape = value, value => value == CameraOverlayShape.Circle
                    ? Strings.TaskSettingsWindow_NativeRecorderCamera_Circle : Strings.TaskSettingsWindow_NativeRecorderCamera_Rectangle));
        Control cameraMargin = Row(Strings.TaskSettingsWindow_NativeRecorderCamera_Margin,
            Number(() => capture.ScreenRecordCameraMargin, value => capture.ScreenRecordCameraMargin = (int)value, 0, 1000));
        Control[] cameraControls = [cameraDevice, cameraResolution, cameraFps, cameraShape, cameraPosition, cameraWidth, cameraMargin];
        foreach (Control control in cameraControls) BindEnabled(control, recordCamera);
        StackPanel cameraContent = new() { Spacing = 4 };
        cameraContent.Children.Add(cameraEnabled);
        foreach (Control control in cameraControls) cameraContent.Children.Add(control);
        BindEnabled(cameraContent, native);
        Control cameraPanel = EnabledCard(_captureOverride, Strings.TaskSettingsWindow_NativeRecorderCamera, cameraContent);
        Control twoPass = Check(Strings.TaskSettingsWindow_RecordLosslesslyFirstThenApplyEncodingOptions, () => capture.ScreenRecordTwoPassEncoding, value => capture.ScreenRecordTwoPassEncoding = value);
        Control legacyOptions = Button(Strings.TaskSettingsWindow_ScreenRecordingOptionsWithEllipsis, ShowScreenRecordingOptions);
        foreach (Control control in new[] { systemAudio, systemAudioDevice, microphone, microphoneDevice, hardware, bitrate, hdrToneMapping }) BindEnabled(control, native);
        // Where ShareX's own recorder is unavailable, FFmpeg records even if the saved setting (from Windows) asks for the native one.
        FeatureSupport nativeSupport = PlatformServices.Current.NativeScreenRecorder.Support;
        foreach (Control control in nativeSupport.IsSupported ? new[] { twoPass, legacyOptions } : [])
        {
            BindEnabled(control, native, invert: true);
            BindDisabledTip(control, native, Strings.TaskSettingsWindow_FFmpegRecorderOnly);
        }
        BoundValue<bool> fixedDuration = new(capture.ScreenRecordFixedDuration, value => capture.ScreenRecordFixedDuration = value);
        NumericUpDown duration = Number(() => (decimal)capture.ScreenRecordDuration, value => capture.ScreenRecordDuration = (float)value, 0, 86400, 0.1m);
        BindEnabled(duration, fixedDuration);

        BoundValue<bool> startDelayEnabled = new(capture.ScreenRecordStartDelayEnabled, value => capture.ScreenRecordStartDelayEnabled = value);
        NumericUpDown startDelay = Number(() => (decimal)capture.ScreenRecordStartDelay, value => capture.ScreenRecordStartDelay = (float)value, 0, 3600, 0.1m);
        BindEnabled(startDelay, startDelayEnabled);

        // ShareX's own recorder exists on Windows 11 22H2 and later; elsewhere its settings stay saved but disabled, and FFmpeg records.
        FeatureSupport recordingSupport = FFmpegOptionsWindowViewModel.CurrentRecordingSupport;

        return Page("capture-screen-recorder", Strings.TaskSettingsWindow_ScreenRecorder, AppIcons.Video,
            WithSupport(EnabledCard(_captureOverride, Strings.TaskSettingsWindow_NativeRecorder,
                Check(Strings.TaskSettingsWindow_NativeRecorderEnabled, native),
                systemAudio, systemAudioDevice, microphone, microphoneDevice, hardware, bitrate, hdrToneMapping), nativeSupport),
            WithSupport(cameraPanel, nativeSupport),
            WithSupport(EnabledCard(_captureOverride, Strings.TaskSettingsWindow_Recording,
                Check(Strings.ScreenRecorderBar_ShowBeforeRecording, () => capture.ScreenRecordShowBar, SetIfRecordingSupported<bool>(value => capture.ScreenRecordShowBar = value)),
                Row(Strings.TaskSettingsWindow_ScreenRecordingFPS, Number(() => capture.ScreenRecordFPS, SetIfRecordingSupported<decimal>(value => capture.ScreenRecordFPS = (int)value), 1, 120)),
                Row(Strings.TaskSettingsWindow_GIFFPS, Number(() => capture.GIFFPS, SetIfRecordingSupported<decimal>(value => capture.GIFFPS = (int)value), 1, HelpersOptions.DevMode ? 60 : 30)),
                Check(Strings.TaskSettingsWindow_ShowCursorInRecording, () => capture.ScreenRecordShowCursor, SetIfRecordingSupported<bool>(value => capture.ScreenRecordShowCursor = value)),
                WithSupport(Check(Strings.TaskSettingsWindow_HighlightMouseWhileRecording, () => capture.ScreenRecordMouseHighlighter,
                    SetIfRecordingSupported<bool>(value => { if (MouseHighlighterWindowViewModel.CurrentSettingsSupport.IsSupported) capture.ScreenRecordMouseHighlighter = value; })),
                    MouseHighlighterWindowViewModel.CurrentSettingsSupport),
                WithSupport(Button(Strings.TaskSettingsWindow_MouseHighlighterOptions, () => _window.NavigateToPage("tools-mouse-highlighter")),
                    MouseHighlighterWindowViewModel.CurrentSettingsSupport),
                Check(Strings.TaskSettingsWindow_ShowRecordingTimer, () => capture.ScreenRecordShowTimer, SetIfRecordingSupported<bool>(value => capture.ScreenRecordShowTimer = value)),
                Check(Strings.TaskSettingsWindow_ShowRecordingButtonLabels, () => capture.ScreenRecordShowButtonLabels, SetIfRecordingSupported<bool>(value => capture.ScreenRecordShowButtonLabels = value)),
                Check(Strings.TaskSettingsWindow_UseStartDelay, startDelayEnabled), Row(Strings.TaskSettingsWindow_StartDelaySeconds, startDelay),
                Check(Strings.TaskSettingsWindow_UseFixedDuration, fixedDuration), Row(Strings.TaskSettingsWindow_DurationSeconds, duration)),
                recordingSupport),
            WithSupport(EnabledCard(_captureOverride, Strings.TaskSettingsWindow_EncodingAndCapture,
                twoPass,
                Check(Strings.TaskSettingsWindow_AskForConfirmationWhenAborting, () => capture.ScreenRecordAskConfirmationOnAbort, SetIfRecordingSupported<bool>(value => capture.ScreenRecordAskConfirmationOnAbort = value)),
                legacyOptions),
                recordingSupport));
    }

    private static decimal RecordingSeconds(float value, float maximum) => float.IsFinite(value)
        ? (decimal)Math.Clamp(value, 0, maximum) : 0;

    private static Action<T> SetIfRecordingSupported<T>(Action<T> setter) => value =>
    {
        if (FFmpegOptionsWindowViewModel.CurrentRecordingSupport.IsSupported) setter(value);
    };

    private async Task ShowScreenRecordingOptions()
    {
        if (!FFmpegOptionsWindowViewModel.CurrentRecordingSupport.IsSupported) return;
        TaskSettingsCapture capture = _settings.CaptureSettings;
        ScreenRecordingOptions options = new()
        {
            IsRecording = true,
            FFmpeg = capture.FFmpegOptions,
            FPS = capture.ScreenRecordFPS,
            Duration = capture.ScreenRecordFixedDuration ? capture.ScreenRecordDuration : 0,
            OutputPath = "output.mp4",
            CaptureArea = DesktopScreen.PrimaryScreen?.Bounds ?? DrawingRectangle.Empty,
            DrawCursor = capture.ScreenRecordShowCursor
        };

        FFmpegOptionsWindow window = new(options);
        await window.ShowDialog(_window);
        if (FFmpegOptionsWindowViewModel.CurrentRecordingSupport.IsSupported) capture.FFmpegOptions = window.Options.FFmpeg;
    }

    private static ComboBox AudioDeviceCombo(Func<IReadOnlyList<CaptureDevice>> getDevices,
        Func<string> getSelectedId, Action<string> setSelectedId, string defaultLabel, string unavailableLabel)
        => CaptureDeviceCombo(() => getDevices().Select(device => (device.Id, device.Name)).ToArray(),
            getSelectedId, setSelectedId, defaultLabel, unavailableLabel);

    private static ComboBox CaptureDeviceCombo(Func<IReadOnlyList<(string Id, string Name)>> getDevices,
        Func<string> getSelectedId, Action<string> setSelectedId, string defaultLabel, string unavailableLabel, string? emptyLabel = null)
    {
        ComboBox combo = new();
        combo.Classes.Add("form-control");
        bool refreshing = false;

        void Refresh()
        {
            List<(string Id, string Name)> devices = [("", defaultLabel)];
            try
            {
                var available = getDevices();
                devices.AddRange(available.OrderBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase));
                if (available.Count == 0 && emptyLabel != null) devices[0] = ("", emptyLabel);
            }
            catch (Exception ex)
            {
                DebugHelper.WriteException(ex);
            }

            string selectedId = getSelectedId() ?? "";
            if (!devices.Any(device => device.Id == selectedId))
            {
                devices.Add((selectedId, unavailableLabel));
            }

            // Replacing ItemsSource can clear selection. Keep a disconnected device's saved ID intact.
            refreshing = true;
            try
            {
                ChoiceOption<string>[] choices = devices.Select(device => new ChoiceOption<string>(device.Id, device.Name)).ToArray();
                combo.ItemsSource = choices;
                combo.SelectedItem = choices.First(choice => choice.Value == selectedId);
            }
            finally { refreshing = false; }
        }

        combo.SelectionChanged += (_, _) =>
        {
            if (!refreshing && combo.SelectedItem is ChoiceOption<string> choice)
                setSelectedId(choice.Value);
        };
        combo.DropDownOpened += (_, _) => Refresh();
        Refresh();
        return combo;
    }

    private Control BuildOcrPage()
    {
        OCROptions options = _settings.CaptureSettings.OCROptions;
        BoundValue<bool> silent = new(options.Silent, value => options.Silent = value);
        CheckBox autoCopy = Check(Strings.TaskSettingsWindow_AutomaticallyCopyResultsToClipboard, () => options.AutoCopy, value => options.AutoCopy = value);
        BindEnabled(autoCopy, silent, invert: true);

        return Page("capture-ocr", Strings.TaskSettingsWindow_OCR, AppIcons.TextRecognition,
            EnabledCard(_captureOverride, Strings.TaskSettingsWindow_OpticalCharacterRecognition,
                Check(Strings.TaskSettingsWindow_ProcessOCRSilently, silent), autoCopy,
                Check(Strings.TaskSettingsWindow_CloseOCRWindowAfterOpeningServiceLink, () => options.CloseWindowAfterOpeningServiceLink, value => options.CloseWindowAfterOpeningServiceLink = value)));
    }

    private Control BuildFileNamingPage()
    {
        TaskSettingsUpload upload = _settings.UploadSettings;
        TextBlock capturePreview = Hint(string.Empty);
        TextBlock windowPreview = Hint(string.Empty);

        void UpdatePreviews()
        {
            NameParser parser = new(NameParserType.FileName)
            {
                AutoIncrementNumber = ApplicationState.Settings.NameParserAutoIncrementNumber,
                ImageWidth = 1920,
                ImageHeight = 1080,
                MaxNameLength = _settings.AdvancedSettings.NamePatternMaxLength,
                MaxTitleLength = _settings.AdvancedSettings.NamePatternMaxTitleLength,
                CustomTimeZone = upload.UseCustomTimeZone ? upload.CustomTimeZone : null,
                IsPreviewMode = true
            };

            capturePreview.Text = parser.Parse(upload.NameFormatPattern);
            parser.WindowText = _window.Title;
            parser.ProcessName = "ShareX";
            windowPreview.Text = parser.Parse(upload.NameFormatPatternActiveWindow);
        }

        BoundValue<string> capturePattern = new(upload.NameFormatPattern, value => { upload.NameFormatPattern = value; UpdatePreviews(); });
        BoundValue<string> windowPattern = new(upload.NameFormatPatternActiveWindow, value => { upload.NameFormatPatternActiveWindow = value; UpdatePreviews(); });
        TextBox capturePatternTextBox = NamePatternText(capturePattern, CodeMenuEntryFilename.n, CodeMenuEntryFilename.t, CodeMenuEntryFilename.pn);
        TextBox windowPatternTextBox = NamePatternText(windowPattern, CodeMenuEntryFilename.n);
        BoundValue<bool> customTimeZone = new(upload.UseCustomTimeZone, value => { upload.UseCustomTimeZone = value; UpdatePreviews(); });
        TimeZoneInfo[] timeZones = TimeZoneInfo.GetSystemTimeZones().ToArray();
        ComboBox timeZone = ObjectCombo(timeZones, () => upload.CustomTimeZone, value => { upload.CustomTimeZone = value; UpdatePreviews(); }, value => value.DisplayName);
        BindEnabled(timeZone, customTimeZone);

        BoundValue<bool> regexReplace = new(upload.URLRegexReplace, value => upload.URLRegexReplace = value);
        TextBox regexPattern = Text(() => upload.URLRegexReplacePattern, value => upload.URLRegexReplacePattern = value);
        TextBox regexReplacement = Text(() => upload.URLRegexReplaceReplacement, value => upload.URLRegexReplaceReplacement = value);
        BindEnabled(regexPattern, regexReplace);
        BindEnabled(regexReplacement, regexReplace);

        NumericUpDown autoIncrement = Number(() => ApplicationState.Settings.NameParserAutoIncrementNumber, value => ApplicationState.Settings.NameParserAutoIncrementNumber = (int)value, 0, int.MaxValue);
        if (autoIncrement.DataContext is BoundValue<decimal?> autoIncrementValue)
        {
            autoIncrementValue.PropertyChanged += (_, _) => UpdatePreviews();
        }

        UpdatePreviews();

        return Page("upload-file-naming", Strings.TaskSettingsWindow_FileNaming, AppIcons.FileEdit,
            EnabledCard(_uploadOverride, Strings.TaskSettingsWindow_NamePatterns,
                Row(Strings.TaskSettingsWindow_CaptureOrClipboardUpload, capturePatternTextBox), Row(Strings.TaskSettingsWindow_Preview, capturePreview),
                Row(Strings.TaskSettingsWindow_WindowCapture, windowPatternTextBox), Row(Strings.TaskSettingsWindow_Preview, windowPreview),
                Check(Strings.TaskSettingsWindow_UseNamePatternForFileUploads, () => upload.FileUploadUseNamePattern, value => upload.FileUploadUseNamePattern = value),
                Check(Strings.TaskSettingsWindow_ReplaceURLProblematicCharactersWithUnderscores, () => upload.FileUploadReplaceProblematicCharacters, value => upload.FileUploadReplaceProblematicCharacters = value),
                Row(Strings.TaskSettingsWindow_AutoIncrementNumber, autoIncrement)),
            EnabledCard(_uploadOverride, Strings.TaskSettingsWindow_TimeZone,
                Check(Strings.TaskSettingsWindow_UseCustomTimeZone, customTimeZone), Row(Strings.TaskSettingsWindow_TimeZoneLabel, timeZone)),
            EnabledCard(_uploadOverride, Strings.TaskSettingsWindow_URLReplacement,
                Check(Strings.TaskSettingsWindow_ReplaceResultURLUsingARegularExpression, regexReplace),
                Row(Strings.TaskSettingsWindow_Pattern, regexPattern), Row(Strings.TaskSettingsWindow_Replacement, regexReplacement)));
    }

    private Control BuildClipboardUploadPage()
    {
        TaskSettingsUpload upload = _settings.UploadSettings;
        return Page("upload-clipboard", Strings.TaskSettingsWindow_ClipboardUpload, AppIcons.Clipboard,
            EnabledCard(_uploadOverride, Strings.TaskSettingsWindow_ClipboardContent,
                Check(Strings.TaskSettingsWindow_IfClipboardContainsAFileURLDownloadAndUploadIt, () => upload.ClipboardUploadURLContents, value => upload.ClipboardUploadURLContents = value),
                Check(Strings.TaskSettingsWindow_IfClipboardContainsAURLUseURLShortener, () => upload.ClipboardUploadShortenURL, value => upload.ClipboardUploadShortenURL = value),
                Check(Strings.TaskSettingsWindow_IfClipboardContainsAURLShareItUsingURLSharingService, () => upload.ClipboardUploadShareURL, value => upload.ClipboardUploadShareURL = value),
                Check(Strings.TaskSettingsWindow_IfClipboardContainsAFolderPathIndexAndUploadIt, () => upload.ClipboardUploadAutoIndexFolder, value => upload.ClipboardUploadAutoIndexFolder = value)));
    }

    private Control BuildUploaderFiltersPage()
    {
        TaskSettingsUpload upload = _settings.UploadSettings;
        upload.UploaderFilters ??= [];

        ObservableCollection<string> rows = new(upload.UploaderFilters.Select(FilterTitle));
        ListBox list = new() { ItemsSource = rows, MinHeight = 180 };
        list.Classes.Add("settings-list");

        IGenericUploaderService[] services = UploaderFactory.AllGenericUploaderServices.OrderBy(x => x.ServiceName).ToArray();
        IGenericUploaderService initialService = services.FirstOrDefault()!;
        ComboBox uploader = services.Length > 0
            ? ObjectCombo(services, () => initialService, _ => { }, value => value.ServiceName)
            : new ComboBox { IsEnabled = false };
        TextBox extensions = Text(() => string.Empty, _ => { });

        void LoadSelection()
        {
            int index = list.SelectedIndex;
            if (index < 0 || index >= upload.UploaderFilters.Count)
            {
                return;
            }

            UploaderFilter filter = upload.UploaderFilters[index];
            if (uploader.DataContext is BoundValue<ChoiceOption<IGenericUploaderService>> uploaderValue)
            {
                ChoiceOption<IGenericUploaderService>? match = ((IEnumerable<ChoiceOption<IGenericUploaderService>>)uploader.ItemsSource!)
                    .FirstOrDefault(x => x.Value.ServiceIdentifier.Equals(filter.Uploader, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    uploaderValue.Value = match;
                }
            }

            ((BoundValue<string>)extensions.DataContext!).Value = filter.GetExtensions();
        }

        list.SelectionChanged += (_, _) => LoadSelection();

        UploaderFilter? CreateFilter()
        {
            if (uploader.DataContext is not BoundValue<ChoiceOption<IGenericUploaderService>> selected)
            {
                return null;
            }

            UploaderFilter filter = new() { Uploader = selected.Value.Value.ServiceIdentifier };
            filter.SetExtensions(((BoundValue<string>)extensions.DataContext!).Value);
            return filter;
        }

        Button add = Button(Strings.TaskSettingsWindow_Add, () =>
        {
            if (CreateFilter() is { } filter)
            {
                upload.UploaderFilters.Add(filter);
                rows.Add(FilterTitle(filter));
                list.SelectedIndex = rows.Count - 1;
            }
        });
        Button update = Button(Strings.TaskSettingsWindow_Update, () =>
        {
            int index = list.SelectedIndex;
            if (index >= 0 && CreateFilter() is { } filter)
            {
                upload.UploaderFilters[index] = filter;
                rows[index] = FilterTitle(filter);
            }
        });
        Button remove = Button(Strings.TaskSettingsWindow_Remove, () =>
        {
            int index = list.SelectedIndex;
            if (index >= 0)
            {
                upload.UploaderFilters.RemoveAt(index);
                rows.RemoveAt(index);
            }
        });

        return Page("upload-filters", Strings.TaskSettingsWindow_UploaderFilters, AppIcons.Filter,
            EnabledCard(_uploadOverride, Strings.TaskSettingsWindow_Filters, list,
                Row(Strings.TaskSettingsWindow_Uploader, uploader),
                Row(Strings.TaskSettingsWindow_Extensions, extensions),
                Hint(Strings.TaskSettingsWindow_SeparateExtensionsWithCommasForExamplePngJpgJpeg),
                ButtonRow(add, update, remove)));
    }

    private static string FilterTitle(UploaderFilter filter) => $"{filter.Uploader} — {filter.GetExtensions()}";

    private Control BuildToolsPage()
    {
        TaskSettingsTools tools = _toolsSettings;
        var picker = tools.ScreenColorPickerOptions;
        return Page("tools", Strings.TaskSettingsWindow_Tools, AppIcons.Wrench,
            OverrideCard(_toolsOverride, Strings.TaskSettingsWindow_OverrideToolsSettings),
            WithSupport(EnabledCard(_toolsOverride, Strings.TaskSettingsWindow_ScreenColorPicker,
                Row(Strings.TaskSettingsWindow_Format, PixelInfoText(new(picker.Format, SetIfScreenPickerSupported<string>(value => picker.Format = value)))),
                Row(Strings.TaskSettingsWindow_FormatCtrlPlusClick, PixelInfoText(new(picker.FormatCtrl, SetIfScreenPickerSupported<string>(value => picker.FormatCtrl = value)))),
                Row(Strings.TaskSettingsWindow_InfoText, PixelInfoText(new(picker.InfoText, SetIfScreenPickerSupported<string>(value => picker.InfoText = value)))),
                Check(Strings.TaskSettingsWindow_ShowMagnifier, () => picker.ShowMagnifier, SetIfScreenPickerSupported<bool>(value => picker.ShowMagnifier = value))),
                ScreenColorPickerAvailability.Support));
    }

    private static Action<T> SetIfScreenPickerSupported<T>(Action<T> setter) => value =>
    {
        if (ScreenColorPickerAvailability.Support.IsSupported) setter(value);
    };

    private Control BuildMouseHighlighterPage()
    {
        return Page("tools-mouse-highlighter", Strings.MouseHighlighter, AppIcons.PointerClick,
            WithSupport(EnabledCard(_toolsOverride, Strings.MouseHighlighter,
                new MouseHighlighterSettingsControl(_toolsSettings.MouseHighlighterOptions)),
                MouseHighlighterWindowViewModel.CurrentSettingsSupport));
    }

    private Control BuildImageEditorPage()
    {
        ImageEditorOptions options = _toolsSettings.ImageEditorOptions;

        return Page("tools-image-editor", Strings.TaskSettingsWindow_ImageEditor, AppIcons.Image,
            EnabledCard(_toolsOverride, Strings.TaskSettingsWindow_General,
                Check(Strings.TaskSettingsWindow_RememberWindowState, () => options.RememberWindowState, value => options.RememberWindowState = value),
                Check(Strings.TaskSettingsWindow_AutoSizeWindow, () => options.AutoSizeWindow, value => options.AutoSizeWindow = value),
                Check(Strings.TaskSettingsWindow_ShowExitConfirmation, () => options.ShowExitConfirmation, value => options.ShowExitConfirmation = value),
                Check(Strings.TaskSettingsWindow_ZoomToFitOnOpen, () => options.ZoomToFitOnOpen, value => options.ZoomToFitOnOpen = value),
                Check(Strings.TaskSettingsWindow_QuickCrop, () => options.QuickCrop, value => options.QuickCrop = value),
                Check(Strings.TaskSettingsWindow_RightClickDeletesShape, () => options.RightClickDeletesShape, value => options.RightClickDeletesShape = value),
                Check(Strings.TaskSettingsWindow_AutoCloseEditorOnTask, () => options.AutoCloseEditorOnTask, value => options.AutoCloseEditorOnTask = value),
                Check(Strings.TaskSettingsWindow_AutoCopyImageToClipboard, () => options.AutoCopyImageToClipboard, value => options.AutoCopyImageToClipboard = value),
                Check(Strings.TaskSettingsWindow_ShowInsertImageDialog, () => options.ShowInsertImageDialog, value => options.ShowInsertImageDialog = value),
                Check(Strings.TaskSettingsWindow_AutoExpandCanvas, () => options.AutoExpandCanvas, value => options.AutoExpandCanvas = value),
                Row(Strings.TaskSettingsWindow_CanvasFillColor, CanvasFillColorPicker(options)),
                Check(Strings.TaskSettingsWindow_ShowNotifications, () => options.ShowNotifications, value => options.ShowNotifications = value),
                Check(Strings.TaskSettingsWindow_CompactImageEditorToolbar, () => options.CompactToolbar, value => options.CompactToolbar = value),
                Button(Strings.TaskSettingsWindow_CustomizeToolbarWithEllipsis, () => _window.ShowImageEditorToolbarEditor(options))));
    }

    private Control BuildActionsPage()
    {
        _settings.ExternalPrograms = _externalPrograms;
        TaskHelpers.AddDefaultExternalPrograms(_settings);

        ListBox list = new() { MinHeight = 230 };
        list.Classes.Add("settings-list");
        list.Classes.Add("action-list");
        Dictionary<Control, ExternalProgram> entries = [];

        void Refresh(ExternalProgram? selected = null)
        {
            list.Items.Clear();
            entries.Clear();
            foreach (ExternalProgram action in _externalPrograms)
            {
                CheckBox enabled = Check(string.Empty, () => action.IsActive, value => action.IsActive = value);
                enabled.Content = null;
                enabled.Classes.Remove("setting");
                enabled.Classes.Add("action-list-toggle");
                ToolTip.SetTip(enabled, Strings.TaskSettingsWindow_EnableAction);

                Grid item = new()
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"),
                    ColumnSpacing = 6
                };
                item.Classes.Add("action-list-item");
                item.Children.Add(enabled);

                TextBlock name = new()
                {
                    Text = action.Name,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(name, 1);
                item.Children.Add(name);

                TextBlock path = new()
                {
                    Text = $"— {action.Path}",
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                path.Classes.Add("action-list-path");
                Grid.SetColumn(path, 2);
                item.Children.Add(path);

                item.PointerPressed += (_, _) => list.SelectedItem = item;
                enabled.Click += (_, _) => list.SelectedItem = item;
                entries.Add(item, action);
                list.Items.Add(item);
                if (ReferenceEquals(action, selected))
                {
                    list.SelectedItem = item;
                }
            }
        }

        ExternalProgram? Selected() => list.SelectedItem is Control item && entries.TryGetValue(item, out ExternalProgram? action) ? action : null;
        Refresh();

        Button add = Button(Strings.TaskSettingsWindow_AddWithEllipsis, () =>
        {
            _window.ShowActionEditor(null, action =>
            {
                _externalPrograms.Add(action);
                Refresh(action);
            });
        });
        Button edit = Button(Strings.TaskSettingsWindow_EditWithEllipsis, () =>
        {
            if (Selected() is { } action)
            {
                _window.ShowActionEditor(action, editedAction =>
                {
                    Refresh(editedAction);
                });
            }
        });
        Button duplicate = Button(Strings.TaskSettingsWindow_Duplicate, () =>
        {
            if (Selected() is { } action)
            {
                ExternalProgram copy = action.Copy();
                _externalPrograms.Add(copy);
                Refresh(copy);
            }
        });
        Button remove = Button(Strings.TaskSettingsWindow_Remove, () =>
        {
            if (Selected() is { } action)
            {
                _externalPrograms.Remove(action);
                Refresh();
            }
        });

        return Page("actions", Strings.TaskSettingsWindow_Actions, AppIcons.Zap,
            OverrideCard(_actionsOverride, Strings.TaskSettingsWindow_OverrideActions),
            EnabledCard(_actionsOverride, Strings.TaskSettingsWindow_Actions, list, ButtonRow(add, edit, duplicate, remove),
                Hint(Strings.TaskSettingsWindow_YouCanEnableOrDisableActionsFromAfterCaptureTasksPerformActions)));
    }

    private Control BuildWatchFoldersPage()
    {
        _settings.WatchFolderList ??= [];

        foreach (WatchFolderSettings folder in _settings.WatchFolderList)
        {
            ApplicationState.WatchFolderManager?.AddWatchFolder(folder, _settings);
        }

        ObservableCollection<string> rows = new(_settings.WatchFolderList.Select(WatchFolderTitle));
        ListBox list = new() { ItemsSource = rows, MinHeight = 230 };
        list.Classes.Add("settings-list");

        void UpdateState(WatchFolderSettings folder) => ApplicationState.WatchFolderManager?.UpdateWatchFolderState(folder);

        Button add = Button(Strings.TaskSettingsWindow_AddWithEllipsis, () =>
        {
            _window.ShowWatchFolderEditor(null, folder =>
            {
                ApplicationState.WatchFolderManager?.AddWatchFolder(folder, _settings);
                if (!_settings.WatchFolderList.Contains(folder))
                {
                    _settings.WatchFolderList.Add(folder);
                }
                rows.Add(WatchFolderTitle(folder));
                list.SelectedIndex = rows.Count - 1;
            });
        });
        Button edit = Button(Strings.TaskSettingsWindow_EditWithEllipsis, () =>
        {
            int index = list.SelectedIndex;
            if (index >= 0)
            {
                WatchFolderSettings folder = _settings.WatchFolderList[index];
                _window.ShowWatchFolderEditor(folder, editedFolder =>
                {
                    rows[index] = WatchFolderTitle(editedFolder);
                    UpdateState(editedFolder);
                });
            }
        });
        Button remove = Button(Strings.TaskSettingsWindow_Remove, () =>
        {
            int index = list.SelectedIndex;
            if (index >= 0)
            {
                WatchFolderSettings folder = _settings.WatchFolderList[index];
                ApplicationState.WatchFolderManager?.RemoveWatchFolder(folder);
                _settings.WatchFolderList.Remove(folder);
                rows.RemoveAt(index);
            }
        });

        BoundValue<bool> enabled = new(_settings.WatchFolderEnabled, value =>
        {
            _settings.WatchFolderEnabled = value;
            foreach (WatchFolderSettings folder in _settings.WatchFolderList)
            {
                UpdateState(folder);
            }
        });

        return Page("watch-folders", Strings.TaskSettingsWindow_WatchFolders, AppIcons.FolderSearch,
            Card(Strings.TaskSettingsWindow_WatchFolders,
                Check(Strings.TaskSettingsWindow_WatchFoldersAndUploadNewlyCreatedFiles, enabled),
                list, ButtonRow(add, edit, remove)));
    }

    private static string WatchFolderTitle(WatchFolderSettings folder) => string.Format(
        Strings.TaskSettingsWindow_WatchFolderSummary,
        folder.FolderPath,
        folder.Filter,
        folder.IncludeSubdirectories ? Strings.TaskSettingsWindow_Yes : Strings.TaskSettingsWindow_No);

    private Control BuildAdvancedPage()
    {
        List<Control> controls = [];
        if (!_isDefault)
        {
            controls.Add(OverrideCard(_advancedOverride, Strings.TaskSettingsWindow_OverrideAdvancedSettings));
        }

        IEnumerable<IGrouping<string, PropertyInfo>> categories = typeof(TaskSettingsAdvanced)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(x => x.CanRead && x.CanWrite && x.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false)
            .GroupBy(x => x.GetCustomAttribute<CategoryAttribute>()?.Category ?? "General");

        foreach (IGrouping<string, PropertyInfo> category in categories)
        {
            List<Control> settings = [];
            foreach (PropertyInfo property in category)
            {
                Control editor = AdvancedEditor(property);
                string title = GetAdvancedSettingTitle(property);

                Control row = property.PropertyType == typeof(bool)
                    ? editor
                    : Row(title + ":", editor);
                settings.Add(row);
            }

            controls.Add(EnabledCard(_advancedOverride, GetAdvancedCategoryTitle(category.Key), settings.ToArray()));
        }

        return Page("advanced", Strings.TaskSettingsWindow_Advanced, AppIcons.Sliders, controls.ToArray());
    }

    private Control AdvancedEditor(PropertyInfo property)
    {
        if (property.PropertyType == typeof(bool))
        {
            string title = GetAdvancedSettingTitle(property);
            return Check(title, () => (bool)property.GetValue(_settings.AdvancedSettings)!, value => property.SetValue(_settings.AdvancedSettings, value));
        }

        if (property.PropertyType == typeof(int))
        {
            return Number(() => (int)property.GetValue(_settings.AdvancedSettings)!, value => property.SetValue(_settings.AdvancedSettings, (int)value), int.MinValue, int.MaxValue);
        }

        if (property.PropertyType == typeof(string))
        {
            BoundValue<string> value = new(
                (string?)property.GetValue(_settings.AdvancedSettings) ?? string.Empty,
                value => property.SetValue(_settings.AdvancedSettings, value));

            if (property.Name is nameof(TaskSettingsAdvanced.ClipboardContentFormat)
                or nameof(TaskSettingsAdvanced.BalloonTipContentFormat)
                or nameof(TaskSettingsAdvanced.OpenURLFormat))
            {
                return UploadInfoText(value);
            }

            TextBox text = Text(value);
            if (property.Name == nameof(TaskSettingsAdvanced.TextCustom))
            {
                text.AcceptsReturn = true;
                text.TextWrapping = TextWrapping.Wrap;
                text.MinHeight = 80;
            }
            return text;
        }

        if (property.PropertyType == typeof(List<string>))
        {
            return Text(
                () => string.Join(", ", (List<string>?)property.GetValue(_settings.AdvancedSettings) ?? []),
                value => property.SetValue(_settings.AdvancedSettings, value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()));
        }

        return Hint(property.GetValue(_settings.AdvancedSettings)?.ToString() ?? string.Empty);
    }

    private static string GetAdvancedCategoryTitle(string category) => category switch
    {
        "General" => Strings.TaskSettingsWindow_General,
        "Capture" => Strings.TaskSettingsWindow_Capture,
        "Upload" => Strings.TaskSettingsWindow_Upload,
        "Upload text" => Strings.TaskSettingsWindow_UploadText,
        "After upload" => Strings.TaskSettingsWindow_AfterUpload,
        "Name pattern" => Strings.TaskSettingsWindow_NamePattern,
        _ => category
    };

    private static string GetAdvancedSettingTitle(PropertyInfo property) => property.Name switch
    {
        nameof(TaskSettingsAdvanced.ProcessImagesDuringFileUpload) => Strings.TaskSettingsWindow_ProcessImagesDuringFileUpload,
        nameof(TaskSettingsAdvanced.ProcessImagesDuringClipboardUpload) => Strings.TaskSettingsWindow_ProcessImagesDuringClipboardUpload,
        nameof(TaskSettingsAdvanced.ProcessImagesDuringExtensionUpload) => Strings.TaskSettingsWindow_ProcessImagesDuringExtensionUpload,
        nameof(TaskSettingsAdvanced.UseAfterCaptureTasksDuringFileUpload) => Strings.TaskSettingsWindow_UseAfterCaptureTasksDuringFileUpload,
        nameof(TaskSettingsAdvanced.TextTaskSaveAsFile) => Strings.TaskSettingsWindow_TextTaskSaveAsFile,
        nameof(TaskSettingsAdvanced.AutoClearClipboard) => Strings.TaskSettingsWindow_AutoClearClipboard,
        nameof(TaskSettingsAdvanced.RegionCaptureDisableAnnotation) => Strings.TaskSettingsWindow_RegionCaptureDisableAnnotation,
        nameof(TaskSettingsAdvanced.ImageExtensions) => Strings.TaskSettingsWindow_ImageExtensions,
        nameof(TaskSettingsAdvanced.TextExtensions) => Strings.TaskSettingsWindow_TextExtensions,
        nameof(TaskSettingsAdvanced.EarlyCopyURL) => Strings.TaskSettingsWindow_EarlyCopyURL,
        nameof(TaskSettingsAdvanced.TextFileExtension) => Strings.TaskSettingsWindow_TextFileExtension,
        nameof(TaskSettingsAdvanced.TextFormat) => Strings.TaskSettingsWindow_TextFormat,
        nameof(TaskSettingsAdvanced.TextCustom) => Strings.TaskSettingsWindow_TextCustom,
        nameof(TaskSettingsAdvanced.TextCustomEncodeInput) => Strings.TaskSettingsWindow_TextCustomEncodeInput,
        nameof(TaskSettingsAdvanced.ResultForceHTTPS) => Strings.TaskSettingsWindow_ResultForceHTTPS,
        nameof(TaskSettingsAdvanced.ClipboardContentFormat) => Strings.TaskSettingsWindow_ClipboardContentFormat,
        nameof(TaskSettingsAdvanced.BalloonTipContentFormat) => Strings.TaskSettingsWindow_BalloonTipContentFormat,
        nameof(TaskSettingsAdvanced.OpenURLFormat) => Strings.TaskSettingsWindow_OpenURLFormat,
        nameof(TaskSettingsAdvanced.AutoShortenURLLength) => Strings.TaskSettingsWindow_AutoShortenURLLength,
        nameof(TaskSettingsAdvanced.AutoCloseAfterUploadForm) => Strings.TaskSettingsWindow_AutoCloseAfterUploadForm,
        nameof(TaskSettingsAdvanced.NamePatternMaxLength) => Strings.TaskSettingsWindow_NamePatternMaxLength,
        nameof(TaskSettingsAdvanced.NamePatternMaxTitleLength) => Strings.TaskSettingsWindow_NamePatternMaxTitleLength,
        _ => property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? SplitPascalCase(property.Name)
    };

    private BoundValue<bool> OverrideValue(Func<bool> getter, Action<bool> setter) =>
        _isDefault ? new BoundValue<bool>(true, _ => { }) : new BoundValue<bool>(getter(), setter);

    private Control ParentPage(string id, string title, string icon, BoundValue<bool> overrideValue, string overrideText) =>
        Page(id, title, icon, OverrideCard(overrideValue, overrideText));

    private ScrollViewer Page(string id, string title, string icon, params Control[] controls)
    {
        StackPanel content = new()
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Spacing = 0
        };
        content.Classes.Add("settings-page");

        Grid header = new()
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 9
        };
        header.Classes.Add("page-title");
        SettingsSearch.SetIsPageTitle(header, true);

        IconPresenter iconBlock = new() { Icon = icon };
        iconBlock.Classes.Add("page-title-icon");
        TextBlock titleBlock = new() { Text = title };
        titleBlock.Classes.Add("page-title-text");
        Grid.SetColumn(titleBlock, 1);
        header.Children.Add(iconBlock);
        header.Children.Add(titleBlock);
        content.Children.Add(header);

        foreach (Control control in controls)
        {
            content.Children.Add(control);
        }

        ScrollViewer page = new()
        {
            Content = content,
            IsVisible = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        SettingsSearch.SetPageId(page, id);
        return page;
    }

    private Border Card(string title, params Control[] controls)
    {
        StackPanel panel = new() { Spacing = 4 };
        if (!string.IsNullOrWhiteSpace(title))
        {
            TextBlock heading = new() { Text = title };
            heading.Classes.Add("section-title");
            panel.Children.Add(heading);
        }

        foreach (Control control in controls)
        {
            panel.Children.Add(control);
        }

        Border card = new() { Child = panel };
        card.Classes.Add("section-card");
        SettingsSearch.SetIsPanel(card, true);
        return card;
    }

    private Border EnabledCard(BoundValue<bool> enabled, string title, params Control[] controls)
    {
        Border card = Card(title, controls);
        BindEnabled(card, enabled);
        return card;
    }

    private Border OverrideCard(BoundValue<bool> value, string text)
    {
        Border card = new()
        {
            Child = Check(text, value)
        };
        card.Classes.Add("override-card");
        SettingsSearch.SetIsPanel(card, true);

        Border availability = new()
        {
            Child = card,
            IsVisible = !_isDefault
        };
        SettingsSearch.SetIsAvailabilityContainer(availability, true);
        return availability;
    }

    private static Grid Row(string label, Control editor, string? tooltip = null)
    {
        Grid row = new()
        {
            ColumnDefinitions = new ColumnDefinitions("210,*"),
            ColumnSpacing = 8
        };
        TextBlock rowLabel = Label(label);
        if (tooltip != null)
        {
            ToolTip.SetTip(rowLabel, tooltip);
            ToolTip.SetTip(editor, tooltip);
        }
        row.Children.Add(rowLabel);
        Grid.SetColumn(editor, 1);
        row.Children.Add(editor);
        return row;
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        FontWeight = FontWeight.Normal,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock Hint(string text)
    {
        TextBlock hint = new() { Text = text };
        hint.Classes.Add("hint");
        return hint;
    }

    private static CheckBox Check(string text, Func<bool> getter, Action<bool> setter) =>
        Check(text, new BoundValue<bool>(getter(), setter));

    private static CheckBox Check(string text, BoundValue<bool> value)
    {
        CheckBox checkBox = new() { Content = text, DataContext = value };
        checkBox.Classes.Add("setting");
        checkBox.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(BoundValue<bool>.Value))
        {
            Source = value,
            Mode = BindingMode.TwoWay
        });
        return checkBox;
    }

    private static TextBox Text(Func<string> getter, Action<string> setter) => Text(new BoundValue<string>(getter(), setter));

    private static TextBox Text(BoundValue<string> value)
    {
        TextBox textBox = new() { DataContext = value };
        textBox.Classes.Add("form-control");
        textBox.Bind(TextBox.TextProperty, new Binding(nameof(BoundValue<string>.Value))
        {
            Source = value,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });
        return textBox;
    }

    private TextBox NamePatternText(BoundValue<string> value, params CodeMenuEntryFilename[] ignoredEntries)
        => CodeMenuText(value, true, ignoredEntries);

    private TextBox PixelInfoText(BoundValue<string> value)
        => CodeMenuText<CodeMenuEntryPixelInfo>(value, false);

    private TextBox UploadInfoText(BoundValue<string> value)
    {
        TextBox textBox = NamePatternText(value);
        List<MenuItem> uploadItems = UploadInfoTokens.Select(token =>
        {
            MenuItem item = new() { Header = token, Focusable = false };
            item.Click += (_, _) => InsertText(textBox, token);
            return item;
        }).ToList();

        List<MenuItem> rootItems =
        [
            new MenuItem
            {
                Header = Strings.ApplicationSettingsWindow_UploadResult,
                ItemsSource = uploadItems,
                Focusable = false
            }
        ];
        rootItems.AddRange((IEnumerable<MenuItem>)textBox.ContextMenu!.ItemsSource!);
        textBox.ContextMenu.ItemsSource = rootItems;

        return textBox;
    }

    private TextBox CodeMenuText<T>(BoundValue<string> value, bool useCategories, params T[] ignoredEntries) where T : CodeMenuEntry
    {
        TextBox textBox = Text(value);
        HashSet<T> ignored = ignoredEntries.ToHashSet();
        List<T> entries = typeof(T)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(T))
            .Select(field => field.GetValue(null))
            .OfType<T>()
            .Where(entry => !ignored.Contains(entry))
            .ToList();

        List<MenuItem> rootItems = [];

        MenuItem CreateItem(T entry)
        {
            string pattern = entry.ToPrefixString();
            MenuItem item = new()
            {
                Header = $"{pattern} - {entry.Description}",
                Focusable = false
            };
            item.Click += (_, _) => InsertText(textBox, pattern);
            return item;
        }

        if (useCategories)
        {
            foreach (IGrouping<string?, T> group in entries.GroupBy(entry => entry.Category))
            {
                List<MenuItem> items = group.Select(CreateItem).ToList();

                if (string.IsNullOrWhiteSpace(group.Key))
                {
                    rootItems.AddRange(items);
                }
                else
                {
                    rootItems.Add(new MenuItem { Header = group.Key, ItemsSource = items, Focusable = false });
                }
            }
        }
        else
        {
            rootItems.AddRange(entries.Select(CreateItem));
        }

        ContextMenu menu = new()
        {
            Focusable = false,
            Placement = PlacementMode.RightEdgeAlignedTop,
            PlacementTarget = textBox,
            ItemsSource = rootItems
        };
        textBox.ContextMenu = menu;

        void OpenMenu()
        {
            if (_activeCodeMenu != null && !ReferenceEquals(_activeCodeMenu, menu))
            {
                _activeCodeMenu.Close();
            }

            if (!menu.IsOpen)
            {
                _activeCodeMenu = menu;
                menu.Open(textBox);
            }
        }

        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeCodeMenu, menu))
            {
                _activeCodeMenu = null;
            }
        };
        textBox.GotFocus += (_, _) => OpenMenu();
        textBox.PointerReleased += (_, _) => OpenMenu();

        return textBox;
    }

    private static void InsertText(TextBox textBox, string textToInsert)
    {
        string text = textBox.Text ?? string.Empty;
        int start = Math.Clamp(Math.Min(textBox.SelectionStart, textBox.SelectionEnd), 0, text.Length);
        textBox.Text = text.Insert(start, textToInsert);
        textBox.CaretIndex = start + textToInsert.Length;
        textBox.Focus();
    }

    private static NumericUpDown Number(Func<decimal> getter, Action<decimal> setter, decimal minimum, decimal maximum, decimal increment = 1) =>
        Number(NumericValue(getter(), value => setter(value ?? 0)), minimum, maximum, increment);

    private static NumericUpDown Number(Func<int> getter, Action<decimal> setter, decimal minimum, decimal maximum, decimal increment = 1) =>
        Number(NumericValue(getter(), value => setter(value ?? 0)), minimum, maximum, increment);

    private static NumericUpDown Number(BoundValue<decimal?> value, decimal minimum, decimal maximum, decimal increment = 1)
    {
        NumericUpDown number = new()
        {
            DataContext = value,
            Minimum = minimum,
            Maximum = maximum,
            Increment = increment
        };
        number.Classes.Add("form-control");
        number.Bind(NumericUpDown.ValueProperty, new Binding(nameof(BoundValue<decimal?>.Value))
        {
            Source = value,
            Mode = BindingMode.TwoWay
        });
        return number;
    }

    private static BoundValue<decimal?> NumericValue(decimal initial, Action<decimal?> setter) => new(initial, setter);

    private sealed record ToastMonitorChoice(ToastWindowMonitor Monitor, string DeviceName);

    private static ComboBox ToastMonitorCombo(TaskSettingsGeneral general)
    {
        List<(ToastMonitorChoice Choice, string Title)> choices =
        [
            (new(ToastWindowMonitor.ActiveMonitor, ""), ToastWindowMonitor.ActiveMonitor.GetLocalizedDescription()),
            (new(ToastWindowMonitor.PrimaryMonitor, ""), ToastWindowMonitor.PrimaryMonitor.GetLocalizedDescription())
        ];

        // The primary monitor already has its own entry, so list only the other monitors.
        IEnumerable<DesktopScreen> otherScreens = DesktopScreen.AllScreens
            .Where(x => !x.Primary && !string.IsNullOrEmpty(x.DeviceName))
            .OrderBy(x => GetMonitorNumber(x.DeviceName).PadLeft(4, '0'), StringComparer.Ordinal);

        IReadOnlyDictionary<string, string> modelNames = DesktopScreen.GetModelNames();

        foreach (DesktopScreen screen in otherScreens)
        {
            DrawingRectangle bounds = screen.Bounds;
            string name = !string.IsNullOrEmpty(screen.DisplayName) ? screen.DisplayName
                : modelNames.TryGetValue(screen.DeviceName, out string? modelName) ? modelName : screen.DeviceName;
            string title = string.Format(Strings.TaskSettingsWindow_ToastMonitorScreen0123, GetMonitorNumber(screen.DeviceName), name,
                $"{bounds.Width}x{bounds.Height}", $"{bounds.X}, {bounds.Y}");
            choices.Add((new(ToastWindowMonitor.SpecificMonitor, screen.DeviceName), title));
        }

        // Keep a saved monitor selectable while it is disconnected, so opening the settings does not discard it.
        string savedDeviceName = general.ToastWindowMonitorDeviceName ?? "";
        if (general.ToastWindowMonitor == ToastWindowMonitor.SpecificMonitor && savedDeviceName.Length > 0 &&
            !choices.Any(x => string.Equals(x.Choice.DeviceName, savedDeviceName, StringComparison.OrdinalIgnoreCase)))
        {
            choices.Add((new(ToastWindowMonitor.SpecificMonitor, savedDeviceName),
                string.Format(Strings.TaskSettingsWindow_ToastMonitorNotConnected0, GetMonitorNumber(savedDeviceName))));
        }

        ToastMonitorChoice current = choices.Select(x => x.Choice).FirstOrDefault(x => x.Monitor == general.ToastWindowMonitor &&
            (x.Monitor != ToastWindowMonitor.SpecificMonitor || string.Equals(x.DeviceName, savedDeviceName, StringComparison.OrdinalIgnoreCase)))
            ?? choices[0].Choice;
        Dictionary<ToastMonitorChoice, string> titles = choices.ToDictionary(x => x.Choice, x => x.Title);

        return ObjectCombo(choices.Select(x => x.Choice), () => current, value =>
        {
            general.ToastWindowMonitor = value.Monitor;
            general.ToastWindowMonitorDeviceName = value.DeviceName;
        }, value => titles[value]);
    }

    // \\.\DISPLAY2 -> 2. Other platforms name outputs (DP-1, HDMI-A-1), where the trailing digit is not a monitor number.
    internal static string GetMonitorNumber(string deviceName)
    {
        const string windowsPrefix = @"\\.\DISPLAY";
        string digits = deviceName.StartsWith(windowsPrefix, StringComparison.OrdinalIgnoreCase) ? deviceName[windowsPrefix.Length..] : "";
        return digits.Length > 0 && digits.All(char.IsDigit) ? digits : deviceName;
    }

    private static ComboBox EnumCombo<T>(Func<T> getter, Action<T> setter) where T : struct, Enum =>
        ObjectCombo(Enum.GetValues<T>(), getter, setter, value => ((Enum)(object)value).GetLocalizedDescription());

    private Button TaskMenu(Func<HotkeyType> getter, Action<HotkeyType> setter)
    {
        IconPresenter selectedIcon = CreateTaskMenuIcon(getter());
        TextBlock selectedTitle = new()
        {
            FontWeight = FontWeight.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        IconPresenter chevron = new()
        {
            Icon = AppIcons.ChevronDown,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };

        Grid content = new()
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 7
        };
        Grid.SetColumn(selectedTitle, 1);
        Grid.SetColumn(chevron, 2);
        content.Children.Add(selectedIcon);
        content.Children.Add(selectedTitle);
        content.Children.Add(chevron);

        Button button = new()
        {
            Content = content,
            MinWidth = 250,
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        button.Classes.Add("form-control");

        void UpdateSelectedTask(HotkeyType task)
        {
            selectedIcon.Icon = TaskHelpers.FindMenuIcon(task);
            selectedTitle.Text = task.GetLocalizedDescription();
            var support = TaskFeatureSupport.Get(task, _settings);
            ToolTip.SetTip(button, support.IsSupported ? null : support.Reason);
        }

        void SelectTask(HotkeyType task)
        {
            setter(task);
            UpdateSelectedTask(task);
        }

        UpdateSelectedTask(getter());

        button.Click += (_, _) =>
        {
            List<HotkeyType> tasks = Helpers.GetEnums<HotkeyType>().ToList();
            List<MenuItem> rootItems = [CreateTaskMenuItem(HotkeyType.None, getter(), SelectTask)];

            foreach (IGrouping<string, HotkeyType> category in tasks
                .Where(task => task != HotkeyType.None)
                .Select(task => (Task: task, Category: new EnumInfo(task).Category ?? string.Empty))
                .Where(item => !string.IsNullOrWhiteSpace(item.Category))
                .GroupBy(item => item.Category, item => item.Task))
            {
                rootItems.Add(new MenuItem
                {
                    Header = category.Key,
                    ItemsSource = category.Select(task => CreateTaskMenuItem(task, getter(), SelectTask)).ToList()
                });
            }

            ContextMenu menu = new()
            {
                Placement = PlacementMode.BottomEdgeAlignedLeft,
                PlacementTarget = button,
                ItemsSource = rootItems
            };
            menu.Open(button);
        };

        return button;
    }

    private static Button TaskFlagsMenu<T>(
        Func<T> getter,
        Action<T> setter,
        IReadOnlyList<(T Task, string Header, string Icon)> options,
        string emptyIcon,
        Func<T, FeatureSupport>? getSupport = null) where T : struct, Enum
    {
        IReadOnlyDictionary<T, (string Header, string Icon)> taskOptions = options
            .ToDictionary(option => option.Task, option => (option.Header, option.Icon));
        IconPresenter selectedIcon = CreateAccentMenuIcon(emptyIcon);
        T lastSelectedTask = taskOptions.Keys.LastOrDefault(task => HasFlag(getter(), task));
        TextBlock selectedTasks = new()
        {
            FontWeight = FontWeight.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        IconPresenter chevron = new()
        {
            Icon = AppIcons.ChevronDown,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };

        Grid content = new()
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 7
        };
        Grid.SetColumn(selectedTasks, 1);
        Grid.SetColumn(chevron, 2);
        content.Children.Add(selectedIcon);
        content.Children.Add(selectedTasks);
        content.Children.Add(chevron);

        Button button = new()
        {
            Content = content,
            MinWidth = 300,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        button.Classes.Add("form-control");

        void UpdateSelectedTasks()
        {
            T selected = getter();
            if (!EqualityComparer<T>.Default.Equals(lastSelectedTask, default) && !HasFlag(selected, lastSelectedTask))
            {
                lastSelectedTask = taskOptions.Keys.LastOrDefault(task => HasFlag(selected, task));
            }

            selectedIcon.Icon = EqualityComparer<T>.Default.Equals(lastSelectedTask, default)
                ? emptyIcon
                : taskOptions[lastSelectedTask].Icon;

            string[] titles = taskOptions
                .Where(option => HasFlag(selected, option.Key))
                .Select(option => option.Value.Header)
                .ToArray();
            selectedTasks.Text = titles.Length > 0
                ? string.Join(", ", titles)
                : ((Enum)(object)default(T)).GetLocalizedDescription();
        }

        UpdateSelectedTasks();

        button.Click += (_, _) =>
        {
            T selected = getter();
            List<MenuItem> items = [];

            foreach ((T task, (string header, string icon)) in taskOptions)
            {
                FeatureSupport support = getSupport?.Invoke(task) ?? FeatureSupport.Supported;
                MenuItem item = new()
                {
                    Header = header,
                    Icon = CreateAccentMenuIcon(icon),
                    ToggleType = MenuItemToggleType.CheckBox,
                    IsChecked = HasFlag(selected, task),
                    IsEnabled = support.IsSupported
                };
                ToolTip.SetTip(item, support.IsSupported ? null : support.Reason);
                ToolTip.SetShowOnDisabled(item, true);
                item.Classes.Add("compact-menu-item");
                item.Click += (_, _) =>
                {
                    if (getSupport?.Invoke(task).IsSupported == false) return;
                    T updated = ToggleFlag(getter(), task);
                    setter(updated);
                    if (HasFlag(updated, task))
                    {
                        lastSelectedTask = task;
                    }
                    UpdateSelectedTasks();
                };
                items.Add(item);
            }

            ContextMenu menu = new()
            {
                Placement = PlacementMode.BottomEdgeAlignedLeft,
                PlacementTarget = button,
                ItemsSource = items
            };
            menu.Open(button);
        };

        return button;
    }

    private static Button DestinationMenu(TaskSettings settings)
    {
        IconPresenter icon = CreateAccentMenuIcon(AppIcons.Destinations);
        TextBlock title = new()
        {
            Text = Strings.TaskSettingsWindow_Destinations + "...",
            FontWeight = FontWeight.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };
        IconPresenter chevron = new()
        {
            Icon = AppIcons.ChevronDown,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };

        Grid content = new()
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 7
        };
        Grid.SetColumn(title, 1);
        Grid.SetColumn(chevron, 2);
        content.Children.Add(icon);
        content.Children.Add(title);
        content.Children.Add(chevron);

        Button button = new()
        {
            Content = content,
            MinWidth = 300,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        button.Classes.Add("form-control");

        button.Click += (_, _) =>
        {
            ContextMenu menu = new()
            {
                Placement = PlacementMode.BottomEdgeAlignedLeft,
                PlacementTarget = button,
                ItemsSource = MainMenuBuilder.BuildDestinationsMenu(settings)
                    .Select(CreateDestinationMenuItem)
                    .ToList()
            };
            menu.Open(button);
        };

        return button;
    }

    private static MenuItem CreateDestinationMenuItem(MainMenuEntry entry)
    {
        MenuItem item = new()
        {
            Header = entry.Header,
            IsChecked = entry.IsChecked,
            ToggleType = entry.ToggleType switch
            {
                MainMenuToggleType.CheckBox => MenuItemToggleType.CheckBox,
                MainMenuToggleType.Radio => MenuItemToggleType.Radio,
                _ => MenuItemToggleType.None
            }
        };
        item.Classes.Add("compact-menu-item");

        if (!string.IsNullOrEmpty(entry.Icon))
        {
            item.Icon = CreateAccentMenuIcon(entry.Icon);
        }

        if (entry.CreateChildren != null)
        {
            item.ItemsSource = entry.CreateChildren().Select(CreateDestinationMenuItem).ToList();
        }

        if (entry.ExecuteAsync != null)
        {
            item.Click += async (_, _) => await entry.ExecuteAsync();
        }

        return item;
    }

    private static bool HasFlag<T>(T value, T flag) where T : struct, Enum =>
        (Convert.ToUInt64(value) & Convert.ToUInt64(flag)) == Convert.ToUInt64(flag);

    private static T ToggleFlag<T>(T value, T flag) where T : struct, Enum =>
        (T)Enum.ToObject(typeof(T), Convert.ToUInt64(value) ^ Convert.ToUInt64(flag));

    private MenuItem CreateTaskMenuItem(HotkeyType task, HotkeyType selectedTask, Action<HotkeyType> selectTask)
    {
        var support = TaskFeatureSupport.Get(task, _settings);
        MenuItem item = new()
        {
            Header = task.GetLocalizedDescription(),
            Icon = CreateTaskMenuIcon(task),
            ToggleType = MenuItemToggleType.Radio,
            IsChecked = task == selectedTask,
            IsEnabled = support.IsSupported
        };
        ToolTip.SetTip(item, support.IsSupported ? null : support.Reason);
        ToolTip.SetShowOnDisabled(item, true);
        item.Click += (_, _) => selectTask(task);
        return item;
    }

    private static IconPresenter CreateTaskMenuIcon(HotkeyType task)
        => CreateAccentMenuIcon(TaskHelpers.FindMenuIcon(task));

    private static IconPresenter CreateAccentMenuIcon(string icon)
    {
        IconPresenter presenter = new()
        {
            Icon = icon,
            FontSize = 16,
            Width = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        presenter.Classes.Add("accent-menu-icon");
        return presenter;
    }

    private static ComboBox ObjectCombo<T>(IEnumerable<T> values, Func<T> getter, Action<T> setter, Func<T, string>? title = null)
    {
        ChoiceOption<T>[] options = values.Select(value => new ChoiceOption<T>(value, title?.Invoke(value) ?? value?.ToString() ?? string.Empty)).ToArray();
        T current = getter();
        ChoiceOption<T> selected = options.FirstOrDefault(x => EqualityComparer<T>.Default.Equals(x.Value, current)) ?? options.First();
        BoundValue<ChoiceOption<T>> binding = new(selected, value => setter(value.Value));
        ComboBox comboBox = new()
        {
            ItemsSource = options,
            DataContext = binding
        };
        comboBox.Classes.Add("form-control");
        comboBox.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(BoundValue<ChoiceOption<T>>.Value))
        {
            Source = binding,
            Mode = BindingMode.TwoWay
        });
        return comboBox;
    }

    private Control SoundPath(string title, Func<bool> enabledGetter, Action<bool> enabledSetter, Func<string> pathGetter, Action<string> pathSetter)
    {
        BoundValue<bool> enabled = new(enabledGetter(), SetIfSoundSupported(enabledSetter));
        BoundValue<string> path = new(pathGetter(), SetIfSoundSupported(pathSetter));
        TextBox text = Text(path);
        Button browse = Button("...", async () =>
        {
            if (!PlatformServices.Current.Sounds.Support.IsSupported) return;
            string? selected = await PickFileAsync(Strings.TaskSettingsWindow_ChooseAudioFile, Strings.TaskSettingsWindow_WaveAudio, "*.wav");
            if (!string.IsNullOrEmpty(selected) && PlatformServices.Current.Sounds.Support.IsSupported)
            {
                path.Value = selected;
            }
        });
        BindEnabled(text, enabled);
        BindEnabled(browse, enabled);

        StackPanel panel = new() { Spacing = 3 };
        panel.Children.Add(Check(title, enabled));
        panel.Children.Add(InputWithButton(text, browse));
        return panel;
    }

    private static Grid InputWithButton(Control input, Button button)
    {
        Grid grid = new()
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 6
        };
        grid.Children.Add(input);
        Grid.SetColumn(button, 1);
        grid.Children.Add(button);
        return grid;
    }

    private static StackPanel ButtonRow(params Button[] buttons)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (Button button in buttons)
        {
            row.Children.Add(button);
        }
        return row;
    }

    private static Control CanvasFillColorPicker(ImageEditorOptions options)
    {
        var picker = new ShareX.ImageEditor.Presentation.Controls.ColorPickerDropdown
        {
            SelectedColorValue = options.CanvasFillColor,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 130
        };
        picker.ColorChanged += (_, brush) =>
        {
            if (brush is ISolidColorBrush solid)
            {
                options.CanvasFillColor = solid.Color;
            }
        };
        return picker;
    }

    private static Button Button(string text, Action action)
    {
        Button button = new() { Content = text };
        button.Classes.Add("compact");
        button.Click += (_, _) => action();
        return button;
    }

    private static Button Button(string text, Func<Task> action)
    {
        Button button = new() { Content = text };
        button.Classes.Add("compact");
        button.Click += async (_, _) => await action();
        return button;
    }

    private static void BindEnabled(Control control, BoundValue<bool> value, bool invert = false)
    {
        control.Bind(Control.IsEnabledProperty, new Binding(nameof(BoundValue<bool>.Value))
        {
            Source = value,
            Converter = invert ? InverseBooleanConverter.Instance : null
        });
    }

    private static Control WithSupport(Control control, FeatureSupport support)
    {
        if (support.IsSupported) return control;
        // Keep the tooltip surface enabled; the inner container also prevents bindings from re-enabling the control.
        Border wrapper = new()
        {
            Background = Brushes.Transparent,
            Child = new Border { Child = control, IsEnabled = false }
        };
        ToolTip.SetTip(wrapper, support.Reason);
        return wrapper;
    }

    private static Control WithCaptureSupport(Control control, ScreenCaptureFeatures feature)
    {
        FeatureSupport support = PlatformServices.Current.ScreenCapture.GetFeatureSupport(feature);
        // Keep dependency policy in the platform audit; the UI must not recommend installing legacy helpers.
        return WithSupport(control, support.IsSupported ? support :
            FeatureSupport.NotSupported(Strings.TaskSettingsWindow_CaptureOptionUnavailable));
    }

    private static Action<T> SetIfCaptureSupported<T>(ScreenCaptureFeatures feature, Action<T> setter) => value =>
    {
        if (PlatformServices.Current.ScreenCapture.GetFeatureSupport(feature).IsSupported) setter(value);
    };

    private static Control WithSoundSupport(Control control)
    {
        FeatureSupport support = PlatformServices.Current.Sounds.Support;
        return WithSupport(control, support.IsSupported ? support :
            FeatureSupport.NotSupported(Strings.TaskSettingsWindow_SoundUnavailable));
    }

    private static Action<T> SetIfSoundSupported<T>(Action<T> setter) => value =>
    {
        if (PlatformServices.Current.Sounds.Support.IsSupported) setter(value);
    };


    // Explains why a control is disabled. The tooltip only exists while the value that disables it is true.
    private static void BindDisabledTip(Control control, BoundValue<bool> disabledWhen, string tooltip)
    {
        ToolTip.SetShowOnDisabled(control, true);
        control.Bind(ToolTip.TipProperty, new Binding(nameof(BoundValue<bool>.Value))
        {
            Source = disabledWhen,
            Converter = new FuncValueConverter<bool, string?>(value => value ? tooltip : null)
        });
    }

    private async Task<string?> PickFolderAsync(string title)
    {
        IReadOnlyList<IStorageFolder> folders = await _window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task<string?> PickFileAsync(string title, string typeName, string pattern)
    {
        IReadOnlyList<IStorageFile> files = await _window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(typeName) { Patterns = [pattern] }]
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private static void AddGridLabel(Grid grid, string text, int row, int column) => AddGridControl(grid, Label(text), row, column);

    private static void AddGridControl(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static string SplitPascalCase(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        string result = System.Text.RegularExpressions.Regex.Replace(value, "([A-Z]+)([A-Z][a-z])", "$1 $2");
        return System.Text.RegularExpressions.Regex.Replace(result, "([a-z0-9])([A-Z])", "$1 $2");
    }
}

internal sealed class BoundValue<T> : INotifyPropertyChanged
{
    private T _value;
    private readonly Action<T> _setter;

    public T Value
    {
        get => _value;
        set
        {
            if (EqualityComparer<T>.Default.Equals(_value, value))
            {
                return;
            }

            _value = value;
            _setter(value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public BoundValue(T value, Action<T> setter)
    {
        _value = value;
        _setter = setter;
    }
}

internal sealed record ChoiceOption<T>(T Value, string Title)
{
    public override string ToString() => Title;
}

internal sealed class InverseBooleanConverter : Avalonia.Data.Converters.IValueConverter
{
    public static InverseBooleanConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value is bool boolean && !boolean;
    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value is bool boolean && !boolean;
}
