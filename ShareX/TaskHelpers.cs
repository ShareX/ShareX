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

using Avalonia.Threading;
using ShareX.AvaloniaUI.Windows;
using ShareX.HelpersLib;
using ShareX.HistoryLib;
using ShareX.Icons;
using ShareX.ImageEditor.Integration;
using ShareX.ImageEffectsLib;
using ShareX.Localization;
using ShareX.PhotoEditor.Integration;
using ShareX.PixelEditor.Integration;
using ShareX.Platform;
using ShareX.Properties;
using ShareX.ScreenCaptureLib;
using ShareX.Tools;
using ShareX.Tools.Integration;
using ShareX.UploadersLib;
using ShareX.UploadersLib.SharingServices;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using Bitmap = SkiaSharp.SKBitmap;
using Image = SkiaSharp.SKBitmap;
using ImageFormat = SkiaSharp.SKEncodedImageFormat;
using MessageBox = ShareX.AvaloniaUI.MessageBox;
using MessageBoxButtons = ShareX.AvaloniaUI.MessageBoxButtons;
using MessageBoxDefaultButton = ShareX.AvaloniaUI.MessageBoxDefaultButton;
using MessageBoxIcon = ShareX.AvaloniaUI.MessageBoxIcon;
using MessageBoxResult = ShareX.AvaloniaUI.DialogResult;

namespace ShareX
{
    public static class TaskHelpers
    {
        public static async Task ExecuteJob(HotkeyType job, string filePath = null)
        {
            await ExecuteJob(ApplicationState.DefaultTaskSettings, job, filePath);
        }

        public static async Task ExecuteJob(TaskSettings taskSettings)
        {
            await ExecuteJob(taskSettings, taskSettings.Job);
        }

        public static async Task ExecuteJob(TaskSettings taskSettings, HotkeyType job, string filePath = null)
        {
            if (job == HotkeyType.None) return;

            DebugHelper.WriteLine("Executing: " + job.GetLocalizedDescription());

            // Hotkeys, the command line and workflows can start a task the menus show as unavailable on this desktop.
            FeatureSupport support = TaskFeatureSupport.Get(job, taskSettings ?? ApplicationState.DefaultTaskSettings);
            if (!support.IsSupported)
            {
                DebugHelper.WriteLine($"Not available here: {job}. {support.Reason}");
                ShowNotificationTip(support.Reason ?? job.GetLocalizedDescription(), job.GetLocalizedDescription());
                return;
            }

            TaskSettings safeTaskSettings = TaskSettings.GetSafeTaskSettings(taskSettings);

            switch (job)
            {
                // Upload
                case HotkeyType.FileUpload:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        UploadManager.UploadFile(filePath, safeTaskSettings);
                    }
                    else
                    {
                        UploadManager.UploadFile(safeTaskSettings);
                    }
                    break;
                case HotkeyType.FolderUpload:
                    UploadManager.UploadFolder(safeTaskSettings);
                    break;
                case HotkeyType.ClipboardUpload:
                    UploadManager.ClipboardUpload(safeTaskSettings);
                    break;
                case HotkeyType.ClipboardUploadWithContentViewer:
                    UploadManager.ClipboardUploadWithContentViewer(safeTaskSettings);
                    break;
                case HotkeyType.UploadText:
                    await UploadManager.ShowTextUploadDialog(safeTaskSettings);
                    break;
                case HotkeyType.UploadURL:
                    await UploadManager.UploadURL(safeTaskSettings);
                    break;
                case HotkeyType.DragDropUpload:
                    OpenDropWindow(safeTaskSettings);
                    break;
                case HotkeyType.ShortenURL:
                    await UploadManager.ShowShortenURLDialog(safeTaskSettings);
                    break;
                case HotkeyType.StopUploads:
                    TaskManager.StopAllTasks();
                    break;
                // Screen capture
                case HotkeyType.PrintScreen:
                    new CaptureFullscreen().Capture(safeTaskSettings);
                    break;
                case HotkeyType.ActiveWindow:
                    new CaptureActiveWindow().Capture(safeTaskSettings);
                    break;
                case HotkeyType.ActiveMonitor:
                    new CaptureActiveMonitor().Capture(safeTaskSettings);
                    break;
                case HotkeyType.RectangleRegion:
                    new CaptureRegion().Capture(safeTaskSettings);
                    break;
                case HotkeyType.RectangleTransparent:
                    new CaptureRegionTransparent().Capture(safeTaskSettings);
                    break;
                case HotkeyType.CustomRegion:
                    new CaptureCustomRegion().Capture(safeTaskSettings);
                    break;
                case HotkeyType.CustomWindow:
                    new CaptureCustomWindow().Capture(safeTaskSettings);
                    break;
                case HotkeyType.LastRegion:
                    new CaptureLastRegion().Capture(safeTaskSettings);
                    break;
                case HotkeyType.ScrollingCapture:
                    await OpenScrollingCapture(safeTaskSettings);
                    break;
                case HotkeyType.AutoCapture:
                    OpenAutoCapture(safeTaskSettings);
                    break;
                case HotkeyType.StartAutoCapture:
                    StartAutoCapture(safeTaskSettings);
                    break;
                case HotkeyType.StopAutoCapture:
                    StopAutoCapture();
                    break;
                // Screen record
                case HotkeyType.ScreenRecorder:
                    StartScreenRecording(ScreenRecordOutput.FFmpeg, ScreenRecordStartMethod.Region, safeTaskSettings);
                    break;
                case HotkeyType.ScreenRecorderActiveWindow:
                    StartScreenRecording(ScreenRecordOutput.FFmpeg, ScreenRecordStartMethod.ActiveWindow, safeTaskSettings);
                    break;
                case HotkeyType.ScreenRecorderCustomRegion:
                    StartScreenRecording(ScreenRecordOutput.FFmpeg, ScreenRecordStartMethod.CustomRegion, safeTaskSettings);
                    break;
                case HotkeyType.StartScreenRecorder:
                    StartScreenRecording(ScreenRecordOutput.FFmpeg, ScreenRecordStartMethod.LastRegion, safeTaskSettings);
                    break;
                case HotkeyType.ScreenRecorderGIF:
                    StartScreenRecording(ScreenRecordOutput.GIF, ScreenRecordStartMethod.Region, safeTaskSettings);
                    break;
                case HotkeyType.ScreenRecorderGIFActiveWindow:
                    StartScreenRecording(ScreenRecordOutput.GIF, ScreenRecordStartMethod.ActiveWindow, safeTaskSettings);
                    break;
                case HotkeyType.ScreenRecorderGIFCustomRegion:
                    StartScreenRecording(ScreenRecordOutput.GIF, ScreenRecordStartMethod.CustomRegion, safeTaskSettings);
                    break;
                case HotkeyType.StartScreenRecorderGIF:
                    StartScreenRecording(ScreenRecordOutput.GIF, ScreenRecordStartMethod.LastRegion, safeTaskSettings);
                    break;
                case HotkeyType.StopScreenRecording:
                    StopScreenRecording();
                    break;
                case HotkeyType.PauseScreenRecording:
                    PauseScreenRecording();
                    break;
                case HotkeyType.AbortScreenRecording:
                    AbortScreenRecording();
                    break;
                // Tools
                case HotkeyType.ColorPicker:
                    ShowColorPickerDialog(safeTaskSettings);
                    break;
                case HotkeyType.ScreenColorPicker:
                    OpenScreenColorPicker(safeTaskSettings);
                    break;
                case HotkeyType.Ruler:
                    OpenRuler(safeTaskSettings);
                    break;
                case HotkeyType.ClassicRuler:
                    OpenClassicRuler(safeTaskSettings);
                    break;
                case HotkeyType.MouseHighlighter:
                    MouseHighlighterManager.Toggle(safeTaskSettings.ToolsSettingsReference.MouseHighlighterOptions);
                    break;
                case HotkeyType.PinToScreen:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        PinToScreen(filePath, safeTaskSettings);
                    }
                    else
                    {
                        PinToScreen(safeTaskSettings);
                    }
                    break;
                case HotkeyType.PinToScreenFromScreen:
                    await PinToScreenFromScreen(safeTaskSettings);
                    break;
                case HotkeyType.PinToScreenFromClipboard:
                    PinToScreenFromClipboard(safeTaskSettings);
                    break;
                case HotkeyType.PinToScreenFromFile:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        PinToScreen(filePath, safeTaskSettings);
                    }
                    else
                    {
                        PinToScreenFromFile(safeTaskSettings);
                    }
                    break;
                case HotkeyType.PinToScreenCloseAll:
                    PinToScreenCloseAll(safeTaskSettings);
                    break;
                case HotkeyType.ImageEditor:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        AnnotateImageFromFile(filePath, safeTaskSettings);
                    }
                    else
                    {
                        OpenImageEditor(safeTaskSettings);
                    }
                    break;
                case HotkeyType.PhotoEditor:
                    OpenPhotoEditor(filePath, safeTaskSettings);
                    break;
                case HotkeyType.PixelEditor:
                    OpenPixelEditor(filePath, safeTaskSettings);
                    break;
                case HotkeyType.ImageBeautifier:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        OpenImageBeautifier(filePath, safeTaskSettings);
                    }
                    else
                    {
                        OpenImageBeautifier(safeTaskSettings);
                    }
                    break;
                case HotkeyType.ImageEffects:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        OpenImageEffects(filePath, safeTaskSettings);
                    }
                    else
                    {
                        OpenImageEffects(safeTaskSettings);
                    }
                    break;
                case HotkeyType.ImageViewer:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        OpenImageViewer(filePath);
                    }
                    else
                    {
                        OpenImageViewer();
                    }
                    break;
                case HotkeyType.BackgroundRemover:
                    OpenBackgroundRemover(safeTaskSettings);
                    break;
                case HotkeyType.ImageComparer:
                    OpenImageComparer();
                    break;
                case HotkeyType.IconConverter:
                    OpenIconConverter();
                    break;
                case HotkeyType.ImageCombiner:
                    OpenImageCombiner(null, safeTaskSettings);
                    break;
                case HotkeyType.ImageSplitter:
                    OpenImageSplitter();
                    break;
                case HotkeyType.ImageResizer:
                    OpenImageResizer();
                    break;
                case HotkeyType.ImageConverter:
                    OpenImageConverter();
                    break;
                case HotkeyType.ImageWatermark:
                    OpenImageWatermark();
                    break;
                case HotkeyType.ImageThumbnailer:
                    OpenImageThumbnailer();
                    break;
                case HotkeyType.VideoConverter:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        OpenVideoConverter(filePath, safeTaskSettings);
                    }
                    else
                    {
                        OpenVideoConverter(safeTaskSettings);
                    }
                    break;
                case HotkeyType.VideoTrimmer:
                    OpenVideoTrimmer(safeTaskSettings, filePath);
                    break;
                case HotkeyType.AnimatedGifTrimmer:
                    OpenAnimatedGifTrimmer(filePath, safeTaskSettings);
                    break;
                case HotkeyType.VideoThumbnailer:
                    OpenVideoThumbnailer(safeTaskSettings);
                    break;
                case HotkeyType.AnalyzeImage:
                    AnalyzeImage(safeTaskSettings);
                    break;
                case HotkeyType.OCR:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        await OCRImage(filePath, safeTaskSettings);
                    }
                    else
                    {
                        await OCRImage(safeTaskSettings);
                    }
                    break;
                case HotkeyType.QRCode:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        OpenQRCodeScanFromImageFile(filePath);
                    }
                    else
                    {
                        OpenQRCode();
                    }
                    break;
                case HotkeyType.QRCodeDecodeFromScreen:
                    OpenQRCodeScanScreen();
                    break;
                case HotkeyType.QRCodeScanRegion:
                    OpenQRCodeScanRegion();
                    break;
                case HotkeyType.HashCheck:
                    OpenHashCheck(filePath, safeTaskSettings);
                    break;
                case HotkeyType.Metadata:
                    OpenMetadataWindow(filePath);
                    break;
                case HotkeyType.StripMetadata:
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        StripMetadata(filePath, safeTaskSettings);
                    }
                    else
                    {
                        StripMetadata(safeTaskSettings);
                    }
                    break;
                case HotkeyType.IndexFolder:
                    UploadManager.IndexFolder();
                    break;
                case HotkeyType.ClipboardViewer:
                    OpenClipboardViewer();
                    break;
                case HotkeyType.BorderlessWindow:
                    OpenBorderlessWindow(safeTaskSettings);
                    break;
                case HotkeyType.ActiveWindowBorderless:
                    MakeActiveWindowBorderless(safeTaskSettings);
                    break;
                case HotkeyType.ActiveWindowTopMost:
                    MakeActiveWindowTopMost(safeTaskSettings);
                    break;
                case HotkeyType.InspectWindow:
                    OpenInspectWindow();
                    break;
                case HotkeyType.NetworkMonitor:
                    OpenNetworkMonitor();
                    break;
                case HotkeyType.MonitorTest:
                    OpenMonitorTest();
                    break;
                // Other
                case HotkeyType.DisableHotkeys:
                    ToggleHotkeys(safeTaskSettings);
                    break;
                case HotkeyType.OpenMainWindow:
                    MainWindowIntegration.Activate();
                    break;
                case HotkeyType.OpenScreenshotsFolder:
                    OpenScreenshotsFolder();
                    break;
                case HotkeyType.OpenHistory:
                    OpenHistory();
                    break;
                case HotkeyType.OpenImageHistory:
                    OpenImageHistory();
                    break;
                case HotkeyType.ToggleActionsToolbar:
                    ToggleActionsToolbar();
                    break;
                case HotkeyType.ToggleTrayMenu:
                    ToggleTrayMenu();
                    break;
                case HotkeyType.ExitShareX:
                    ApplicationLifecycle.ForceClose();
                    break;
            }
        }

        public static ImageData PrepareImage(Image img, TaskSettings taskSettings)
        {
            ImageData imageData = new ImageData();
            EImageFormat imageFormat = Enum.IsDefined(taskSettings.ImageSettings.ImageFormat) ? taskSettings.ImageSettings.ImageFormat : EImageFormat.PNG;
            bool autoUseJPEG = taskSettings.ImageSettings.ImageAutoUseJPEG && imageFormat != EImageFormat.JPEG;
            long jpegSizeLimit = (long)taskSettings.ImageSettings.ImageAutoUseJPEGSize * 1000;
            imageData.ImageStream = SaveImageAsStream(img, imageFormat, taskSettings.ImageSettings.ImagePNGBitDepth,
                taskSettings.ImageSettings.ImageJPEGQuality, taskSettings.ImageSettings.ImageGIFQuality,
                GetPNGEncoderOptions(taskSettings.ImageSettings), taskSettings.ImageSettings.ImageJPEGSubsampling,
                taskSettings.ImageSettings.ImageBMPBitDepth, GetWebPEncoderOptions(taskSettings.ImageSettings),
                autoUseJPEG ? jpegSizeLimit : long.MaxValue, out bool pngSizeLimitExceeded);
            imageData.ImageFormat = imageFormat;

            if (autoUseJPEG && (pngSizeLimitExceeded || imageData.ImageStream.Length > jpegSizeLimit))
            {
                imageData.ImageStream.Dispose();

                using (Bitmap newImage = SkiaImageHelpers.FillBackground(img, Color.White))
                {
                    if (taskSettings.ImageSettings.ImageAutoJPEGQuality)
                    {
                        imageData.ImageStream = SkiaImageHelpers.SaveJPEGAutoQuality(newImage,
                            taskSettings.ImageSettings.ImageAutoUseJPEGSize * 1000, 2, 70, 100, taskSettings.ImageSettings.ImageJPEGSubsampling);
                    }
                    else
                    {
                        imageData.ImageStream = SkiaImageHelpers.SaveJPEG(newImage, taskSettings.ImageSettings.ImageJPEGQuality,
                            taskSettings.ImageSettings.ImageJPEGSubsampling);
                    }
                }

                imageData.ImageFormat = EImageFormat.JPEG;
            }

            return imageData;
        }

        public static string CreateThumbnail(Bitmap bmp, string folder, string fileName, TaskSettings taskSettings)
        {
            if ((taskSettings.ImageSettings.ThumbnailWidth > 0 || taskSettings.ImageSettings.ThumbnailHeight > 0) && (!taskSettings.ImageSettings.ThumbnailCheckSize ||
                (bmp.Width > taskSettings.ImageSettings.ThumbnailWidth && bmp.Height > taskSettings.ImageSettings.ThumbnailHeight)))
            {
                string thumbnailFileName = Path.GetFileNameWithoutExtension(fileName) + taskSettings.ImageSettings.ThumbnailName + ".jpg";
                string thumbnailFilePath = HandleExistsFile(folder, thumbnailFileName, taskSettings);

                if (!string.IsNullOrEmpty(thumbnailFilePath))
                {
                    using (SKBitmap thumbnail = CopyBitmap(bmp))
                    using (SKBitmap resizedImage = new Resize(taskSettings.ImageSettings.ThumbnailWidth, taskSettings.ImageSettings.ThumbnailHeight).Apply(thumbnail))
                    using (SKBitmap newImage = SkiaImageHelpers.FillBackground(resizedImage, Color.White))
                    {
                        newImage.Save(thumbnailFilePath, SKEncodedImageFormat.Jpeg, 90);
                        return thumbnailFilePath;
                    }
                }
            }

            return null;
        }

        public static MemoryStream SaveImageAsStream(Image img, EImageFormat imageFormat, TaskSettings taskSettings)
        {
            return SaveImageAsStream(img, imageFormat, taskSettings.ImageSettings.ImagePNGBitDepth,
                taskSettings.ImageSettings.ImageJPEGQuality, taskSettings.ImageSettings.ImageGIFQuality,
                GetPNGEncoderOptions(taskSettings.ImageSettings), taskSettings.ImageSettings.ImageJPEGSubsampling,
                taskSettings.ImageSettings.ImageBMPBitDepth, GetWebPEncoderOptions(taskSettings.ImageSettings), long.MaxValue, out _);
        }

        private static SKWebpEncoderOptions GetWebPEncoderOptions(TaskSettingsImage settings)
        {
            return SkiaImageHelpers.GetWebPEncoderOptions(settings.ImageWebPQuality, settings.ImageWebPLossless,
                settings.ImageWebPCompressionEffort);
        }

        private static SKPngEncoderOptions GetPNGEncoderOptions(TaskSettingsImage settings)
        {
            SKPngEncoderFilterFlags filter = settings.ImagePNGFilter switch
            {
                SKPngEncoderFilterFlags.None or SKPngEncoderFilterFlags.Sub or SKPngEncoderFilterFlags.Up or
                SKPngEncoderFilterFlags.Avg or SKPngEncoderFilterFlags.Paeth => settings.ImagePNGFilter,
                _ => SKPngEncoderFilterFlags.AllFilters
            };
            return new SKPngEncoderOptions(filter, Math.Clamp(settings.ImagePNGCompressionLevel, 0, 9));
        }

        public static MemoryStream SaveImageAsStream(Image img, EImageFormat imageFormat, PNGBitDepth pngBitDepth = PNGBitDepth.Automatic,
            int jpegQuality = 90, GIFQuality gifQuality = GIFQuality.Adaptive,
            SKJpegEncoderDownsample jpegSubsampling = SKJpegEncoderDownsample.Downsample420,
            BMPBitDepth bmpBitDepth = BMPBitDepth.Bit24)
        {
            return SaveImageAsStream(img, imageFormat, pngBitDepth, jpegQuality, gifQuality,
                SKPngEncoderOptions.Default, jpegSubsampling, bmpBitDepth, SkiaImageHelpers.GetWebPEncoderOptions(90, false, 75),
                long.MaxValue, out _);
        }

        private static MemoryStream SaveImageAsStream(Image img, EImageFormat imageFormat, PNGBitDepth pngBitDepth,
            int jpegQuality, GIFQuality gifQuality, SKPngEncoderOptions pngOptions, SKJpegEncoderDownsample jpegSubsampling,
            BMPBitDepth bmpBitDepth, SKWebpEncoderOptions webpOptions, long pngSizeLimit, out bool pngSizeLimitExceeded)
        {
            MemoryStream ms = new MemoryStream();
            pngSizeLimitExceeded = false;

            try
            {
                switch (imageFormat)
                {
                    default:
                    case EImageFormat.PNG:
                        if (ApplicationState.Settings.PNGStripColorSpaceInformation)
                        {
                            // Stripping chunks changes the size used for automatic JPEG selection, so check the complete stripped PNG.
                            SkiaImageHelpers.SavePNG(img, ms, pngBitDepth, long.MaxValue, pngOptions);
                            using (ms)
                            {
                                return SkiaImageHelpers.PNGStripColorSpaceInformation(ms);
                            }
                        }
                        else
                        {
                            pngSizeLimitExceeded = !SkiaImageHelpers.SavePNG(img, ms, pngBitDepth, pngSizeLimit, pngOptions);
                        }
                        break;
                    case EImageFormat.JPEG:
                        using (Bitmap newImage = SkiaImageHelpers.FillBackground(img, Color.White))
                        {
                            SkiaImageHelpers.SaveJPEG(newImage, ms, jpegQuality, jpegSubsampling);
                        }
                        break;
                    case EImageFormat.GIF:
                        SkiaImageHelpers.SaveGIF(img, ms, gifQuality);
                        break;
                    case EImageFormat.BMP:
                        SkiaImageHelpers.SaveBMP(img, ms, bmpBitDepth);
                        break;
                    case EImageFormat.WEBP:
                        SkiaImageHelpers.SaveWebP(img, ms, webpOptions);
                        break;
                }
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
                e.ShowError();
            }

            return ms;
        }

        public static void SaveImageAsFile(Bitmap bmp, TaskSettings taskSettings, bool overwriteFile = false)
        {
            using (ImageData imageData = PrepareImage(bmp, taskSettings))
            {
                string screenshotsFolder = GetScreenshotsFolder(taskSettings);
                string fileName = GetFileName(taskSettings, imageData.ImageFormat.GetFileExtension(), bmp);
                string filePath = Path.Combine(screenshotsFolder, fileName);

                if (!overwriteFile)
                {
                    filePath = HandleExistsFile(filePath, taskSettings);
                }

                if (!string.IsNullOrEmpty(filePath))
                {
                    imageData.Write(filePath);
                    DebugHelper.WriteLine("Image saved to file: " + filePath);
                }
            }
        }

        public static string GetFileName(TaskSettings taskSettings, string extension, Bitmap bmp)
        {
            TaskMetadata metadata = new TaskMetadata(bmp);
            return GetFileName(taskSettings, extension, metadata);
        }

        public static string GetFileName(TaskSettings taskSettings, string extension = null, TaskMetadata metadata = null)
        {
            string fileName;

            NameParser nameParser = new NameParser(NameParserType.FileName)
            {
                AutoIncrementNumber = ApplicationState.Settings.NameParserAutoIncrementNumber,
                MaxNameLength = taskSettings.AdvancedSettings.NamePatternMaxLength,
                MaxTitleLength = taskSettings.AdvancedSettings.NamePatternMaxTitleLength,
                CustomTimeZone = taskSettings.UploadSettings.UseCustomTimeZone ? taskSettings.UploadSettings.CustomTimeZone : null
            };

            if (metadata != null)
            {
                if (metadata.Image != null)
                {
                    nameParser.ImageWidth = metadata.Image.Width;
                    nameParser.ImageHeight = metadata.Image.Height;
                }

                nameParser.WindowText = metadata.WindowTitle;
                nameParser.ProcessName = metadata.ProcessName;
            }

            if (!string.IsNullOrEmpty(taskSettings.UploadSettings.NameFormatPatternActiveWindow) && !string.IsNullOrEmpty(nameParser.WindowText))
            {
                fileName = nameParser.Parse(taskSettings.UploadSettings.NameFormatPatternActiveWindow);
            }
            else
            {
                fileName = nameParser.Parse(taskSettings.UploadSettings.NameFormatPattern);
            }

            ApplicationState.Settings.NameParserAutoIncrementNumber = nameParser.AutoIncrementNumber;

            if (!string.IsNullOrEmpty(extension))
            {
                fileName += "." + extension.TrimStart('.');
            }

            return fileName;
        }

        public static string GetScreenshotsFolder(TaskSettings taskSettings = null, TaskMetadata metadata = null)
        {
            string screenshotsFolder;

            NameParser nameParser = new NameParser(NameParserType.FilePath);

            if (metadata != null)
            {
                if (metadata.Image != null)
                {
                    nameParser.ImageWidth = metadata.Image.Width;
                    nameParser.ImageHeight = metadata.Image.Height;
                }

                nameParser.WindowText = metadata.WindowTitle;
                nameParser.ProcessName = metadata.ProcessName;
            }

            if (taskSettings != null && taskSettings.OverrideScreenshotsFolder && !string.IsNullOrEmpty(taskSettings.ScreenshotsFolder))
            {
                screenshotsFolder = nameParser.Parse(taskSettings.ScreenshotsFolder);
            }
            else
            {
                string subFolderPattern;

                if (!string.IsNullOrEmpty(ApplicationState.Settings.SaveImageSubFolderPatternWindow) && !string.IsNullOrEmpty(nameParser.WindowText))
                {
                    subFolderPattern = ApplicationState.Settings.SaveImageSubFolderPatternWindow;
                }
                else
                {
                    subFolderPattern = ApplicationState.Settings.SaveImageSubFolderPattern;
                }

                string subFolderPath = nameParser.Parse(subFolderPattern);
                screenshotsFolder = Path.Combine(AppPaths.ScreenshotsParentFolder, subFolderPath);
            }

            return FileHelpers.GetAbsolutePath(screenshotsFolder);
        }

        public static void ShowAfterCaptureWindow(TaskSettings taskSettings, Action<AfterCaptureWindowResult> completed,
            TaskMetadata metadata = null, string filePath = null)
        {
            if (!taskSettings.AfterCaptureJob.HasFlag(AfterCaptureTasks.ShowAfterCaptureWindow))
            {
                completed(new AfterCaptureWindowResult(true, null));
                return;
            }

            AfterCaptureWindowIntegration.Show(taskSettings, metadata, filePath, result =>
            {
                if (!result.Accepted)
                {
                    metadata?.Dispose();
                }

                completed(result);
            });
        }

        /// <summary>
        /// Asks before deleting local files unless the user turned the confirmation off with "Don't remind me again"
        /// (it can be turned back on in Application settings).
        /// </summary>
        public static bool ConfirmFileDelete()
        {
            if (!ApplicationState.Settings.ShowFileDeleteConfirmation)
            {
                return true;
            }

            MessageBoxResult result = MessageBox.Show(Strings.MainForm_tsmiDeleteSelectedFile_Click_Do_you_really_want_to_delete_this_file_,
                "ShareX - " + Strings.MainForm_tsmiDeleteSelectedFile_Click_File_delete_confirmation,
                MessageBoxButtons.YesNo, Strings.FileDeleteConfirmation_DontRemindAgain, out bool dontRemindAgain);

            if (result != MessageBoxResult.Yes)
            {
                return false;
            }

            if (dontRemindAgain)
            {
                ApplicationState.Settings.ShowFileDeleteConfirmation = false;
            }

            return true;
        }

        public static void PrintImage(Image img)
        {
            if (ApplicationState.Settings.DontShowPrintSettingsDialog)
            {
                using (PrintHelper printHelper = new PrintHelper(img))
                {
                    printHelper.Settings = ApplicationState.Settings.PrintSettings;
                    printHelper.Print();
                }
            }
            else
            {
                PrintWindowIntegration.Show(
                    img,
                    ApplicationState.Settings.PrintSettings,
                    owner: MainWindowIntegration.Instance);
            }
        }

        // Reads the text of the image and hides passwords, keys, IP addresses, CPF numbers and the other kinds of data
        // chosen in the task settings, in place. Returns false with an error when the image could not be checked.
        public static bool CensorSensitiveData(Bitmap bmp, TaskSettings taskSettings, out string error)
        {
            error = null;

            try
            {
                SensitiveDataOptions options = taskSettings.ImageSettingsReference.SensitiveDataOptions ?? new SensitiveDataOptions();

                foreach ((string pattern, string message) in new SensitiveDataDetector(options).InvalidPatterns)
                {
                    DebugHelper.WriteLine($"Censor sensitive data: custom pattern \"{pattern}\" is not valid and was skipped: {message}");
                }

                IReadOnlyList<SensitiveDataArea> areas = SensitiveDataCensor.Censor(bmp, options);
                DebugHelper.WriteLine($"Censor sensitive data: {areas.Count} area(s) censored" +
                    (areas.Count > 0 ? $" ({string.Join(", ", areas.GroupBy(area => area.Type).Select(group => $"{group.Key}: {group.Count()}"))})." : "."));
                return true;
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Censor sensitive data failed");
                error = Strings.TaskHelpers_CensorSensitiveDataFailed + Environment.NewLine + e.Message;
                return false;
            }
        }

        // The after capture tasks in the order they are listed. Censoring runs before the other image tasks, so it is
        // listed with them rather than at the end, where its flag value would put it.
        public static AfterCaptureTasks[] GetAfterCaptureTasks()
        {
            List<AfterCaptureTasks> tasks = Helpers.GetEnums<AfterCaptureTasks>().ToList();
            tasks.Remove(AfterCaptureTasks.CensorSensitiveData);
            tasks.Insert(tasks.IndexOf(AfterCaptureTasks.BeautifyImage), AfterCaptureTasks.CensorSensitiveData);
            return tasks.ToArray();
        }

        public static Bitmap ApplyImageEffects(Bitmap bmp, TaskSettingsImage taskSettingsImage)
        {
            if (bmp != null)
            {
                if (taskSettingsImage.ShowImageEffectsWindowAfterCapture)
                {
                    ImageEffectsDialogResult result = ImageEffectsIntegration.ShowDialog(bmp,
                        taskSettingsImage.ImageEffectPresets, taskSettingsImage.SelectedImageEffectPreset,
                        ImageEffectsWindowMode.Editor);
                    taskSettingsImage.SelectedImageEffectPreset = result.SelectedPresetIndex;
                }

                ImageEffectPreset imageEffect = null;

                if (taskSettingsImage.UseRandomImageEffect)
                {
                    imageEffect = RandomFast.Pick(taskSettingsImage.ImageEffectPresets);
                }
                else if (taskSettingsImage.ImageEffectPresets.IsValidIndex(taskSettingsImage.SelectedImageEffectPreset))
                {
                    imageEffect = taskSettingsImage.ImageEffectPresets[taskSettingsImage.SelectedImageEffectPreset];
                }

                if (imageEffect != null)
                {
                    using (bmp)
                    {
                        return imageEffect.ApplyEffects(bmp);
                    }
                }
            }

            return bmp;
        }

        public static void AddDefaultExternalPrograms(TaskSettings taskSettings)
        {
            if (taskSettings.ExternalPrograms == null)
            {
                taskSettings.ExternalPrograms = new List<ExternalProgram>();
            }

            AddExternalProgramFromRegistry(taskSettings, "Paint", "mspaint.exe");
            AddExternalProgramFromRegistry(taskSettings, "Paint.NET", "PaintDotNet.exe");
            AddExternalProgramFromRegistry(taskSettings, "Adobe Photoshop", "Photoshop.exe");
            AddExternalProgramFromRegistry(taskSettings, "IrfanView", "i_view32.exe");
            AddExternalProgramFromRegistry(taskSettings, "XnView", "xnview.exe");
        }

        private static void AddExternalProgramFromRegistry(TaskSettings taskSettings, string name, string fileName)
        {
            if (!taskSettings.ExternalPrograms.Exists(x => x.Name == name))
            {
                try
                {
                    string filePath = PlatformServices.Current.Shell.FindProgram(fileName);

                    if (!string.IsNullOrEmpty(filePath))
                    {
                        ExternalProgram externalProgram = new ExternalProgram(name, filePath);
                        taskSettings.ExternalPrograms.Add(externalProgram);
                    }
                }
                catch (Exception e)
                {
                    DebugHelper.WriteException(e);
                }
            }
        }

        public static string HandleExistsFile(string folder, string fileName, TaskSettings taskSettings)
        {
            string filePath = Path.Combine(folder, fileName);
            return HandleExistsFile(filePath, taskSettings);
        }

        public static string HandleExistsFile(string filePath, TaskSettings taskSettings)
        {
            if (File.Exists(filePath))
            {
                switch (taskSettings.ImageSettings.FileExistAction)
                {
                    case FileExistAction.Ask:
                        filePath = FileExistWindowIntegration.Show(filePath);
                        break;
                    case FileExistAction.UniqueName:
                        filePath = FileHelpers.GetUniqueFilePath(filePath);
                        break;
                    case FileExistAction.Cancel:
                        filePath = "";
                        break;
                }
            }

            return filePath;
        }

        public static void OpenDropWindow(TaskSettings taskSettings = null)
        {
            DragDropUploadWindowIntegration.Show(
                ApplicationState.Settings.DropSize,
                ApplicationState.Settings.DropOffset,
                ApplicationState.Settings.DropAlignment,
                ApplicationState.Settings.DropOpacity,
                ApplicationState.Settings.DropHoverOpacity,
                taskSettings);
        }

        public static void StartScreenRecording(ScreenRecordOutput outputType, ScreenRecordStartMethod startMethod, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            ScreenRecordManager.StartStopRecording(outputType, startMethod, taskSettings);
        }

        public static void StopScreenRecording()
        {
            ScreenRecordManager.StopRecording();
        }

        public static void PauseScreenRecording()
        {
            ScreenRecordManager.PauseScreenRecording();
        }

        public static void AbortScreenRecording()
        {
            ScreenRecordManager.AbortRecording();
        }

        public static async Task OpenScrollingCapture(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            await ScrollingCaptureWindowIntegration.StartStopAsync(taskSettings.CaptureSettingsReference.ScrollingCaptureOptions,
                img => UploadManager.RunImageTask(img, taskSettings),
                () => PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings),
                taskSettings.CaptureSettingsReference.RegionCaptureOptions);
        }

        public static void OpenAutoCapture(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            AutoCaptureWindowIntegration.Show(taskSettings);
        }

        public static void StartAutoCapture(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            AutoCaptureWindowIntegration.Start(taskSettings);
        }

        public static void StopAutoCapture()
        {
            AutoCaptureWindowIntegration.Stop();
        }

        public static void OpenScreenshotsFolder()
        {
            string screenshotsFolder = GetScreenshotsFolder();

            if (Directory.Exists(screenshotsFolder))
            {
                FileHelpers.OpenFolder(screenshotsFolder);
            }
            else
            {
                FileHelpers.OpenFolder(AppPaths.ScreenshotsParentFolder);
            }
        }

        public static void OpenHistory()
        {
            HistoryIntegration.ShowHistoryWindow(ApplicationState.HistoryManager, ApplicationState.Settings.HistorySettings,
                new HistoryWindowServices
                {
                    UploadFile = filePath => UploadManager.UploadFile(filePath),
                    EditImage = filePath => AnnotateImageFromFile(filePath),
                    EditImageInPhotoEditor = filePath => OpenPhotoEditor(filePath),
                    TrimVideo = filePath => OpenVideoTrimmer(inputFilePath: filePath),
                    TrimAnimatedGif = filePath => OpenAnimatedGifTrimmer(filePath),
                    PinToScreen = filePath => PinToScreen(filePath),
                    AnalyzeImage = filePath => AnalyzeImage(filePath),
                    ShowImage = ImageViewerWindowIntegration.ShowImage,
                    ShowImages = ImageViewerWindowIntegration.ShowImage
                });
        }

        public static void OpenImageHistory()
        {
            HistoryIntegration.ShowImageHistoryWindow(ApplicationState.HistoryManager, ApplicationState.Settings.ImageHistorySettings,
                new HistoryWindowServices
                {
                    UploadFile = filePath => UploadManager.UploadFile(filePath),
                    EditImage = filePath => AnnotateImageFromFile(filePath),
                    EditImageInPhotoEditor = filePath => OpenPhotoEditor(filePath),
                    TrimVideo = filePath => OpenVideoTrimmer(inputFilePath: filePath),
                    TrimAnimatedGif = filePath => OpenAnimatedGifTrimmer(filePath),
                    PinToScreen = filePath => PinToScreen(filePath),
                    AnalyzeImage = filePath => AnalyzeImage(filePath),
                    ShowImage = ImageViewerWindowIntegration.ShowImage,
                    ShowImages = ImageViewerWindowIntegration.ShowImage
                });
        }

        public static void OpenStats()
        {
            HistoryIntegration.ShowStatsWindow(ApplicationState.HistoryManager,
                image => UploadManager.RunImageTask(new TaskMetadata(image) { ProcessName = "ShareX" }, TaskSettings.GetDefaultTaskSettings()));
        }

        public static void OpenDebugLog()
        {
            DebugLogWindowIntegration.Show(
                DebugHelper.Logger,
                text => UploadManager.UploadText(text),
                Strings.MainForm_UploadDebugLogWarning);
        }

        public static void ShowColorPickerDialog(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();
            ColorPickerWindowIntegration.Show(
                taskSettings.ToolsSettingsReference.ColorPickerOptions,
                taskSettings.ToolsSettingsReference.ScreenColorPickerOptions);
        }

        public static async void OpenScreenColorPicker(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();
            ScreenColorPickerOptions options = taskSettings.ToolsSettingsReference.ScreenColorPickerOptions;
            ScreenColorPickerResult result = await ToolsIntegration.PickScreenColorAsync(options);

            if (result != null)
            {
                string input = result.ControlPressed ? options.FormatCtrl : options.Format;

                if (!string.IsNullOrEmpty(input))
                {
                    Color color = Color.FromArgb(result.Color.A, result.Color.R, result.Color.G, result.Color.B);
                    Point position = new Point(result.Position.X, result.Position.Y);
                    string text = CodeMenuEntryPixelInfo.Parse(input, color, position);
                    ClipboardHelpers.CopyText(text);

                    PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);

                    if (taskSettings.GeneralSettings.ShowToastNotificationAfterTaskCompleted)
                    {
                        ShowNotificationTip(string.Format(Strings.TaskHelpers_OpenQuickScreenColorPicker_Copied_to_clipboard___0_, text),
                            "ShareX - " + Strings.ScreenColorPicker);
                    }
                }
            }
        }

        public static void OpenHashCheck(string filePath = null, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            ToolsIntegration.ShowHashCheckerWindow(
                CalculateFileHashAsync,
                () => PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings),
                filePath);
        }

        private static async Task<string> CalculateFileHashAsync(
            string filePath,
            HashCheckerAlgorithm algorithm,
            IProgress<double> progress,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            HashChecker hashChecker = new HashChecker();
            hashChecker.FileCheckProgressChanged += value => progress.Report(value);
            using CancellationTokenRegistration registration = cancellationToken.Register(hashChecker.Stop);
            return await hashChecker.Start(filePath, (HashType)algorithm);
        }

        public static void OpenMetadataWindow(string filePath = null)
        {
            ToolsIntegration.ShowMetadataWindow(filePath,
                () => PlayNotificationSoundAsync(NotificationSound.ActionCompleted));
        }

        public static bool StripMetadata(TaskSettings taskSettings = null)
        {
            string filePath = FileHelpers.BrowseFile();

            if (!string.IsNullOrEmpty(filePath))
            {
                return StripMetadata(filePath, taskSettings);
            }

            return false;
        }

        public static bool StripMetadata(string filePath = null, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            try
            {
                MetadataService.StripFileMetadata(filePath);

                PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
                e.ShowError();

                return false;
            }

            return true;
        }

        public static void OpenDirectoryIndexer(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            IndexerSettings indexerSettings = taskSettings.ToolsSettingsReference.IndexerSettings;
            indexerSettings.BinaryUnits = ApplicationState.Settings.BinaryUnits;
            ToolsIntegration.ShowDirectoryIndexerWindow(indexerSettings, (source, output) =>
            {
                WorkerTask task = WorkerTask.CreateTextUploaderTask(source, taskSettings);
                task.Info.FileName = Path.ChangeExtension(task.Info.FileName, output.ToString().ToLowerInvariant());
                TaskManager.Start(task);
                return Task.CompletedTask;
            });
        }

        public static void OpenImageCombiner(IEnumerable<string> imageFiles = null, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            TaskSettings activeTaskSettings = taskSettings;
            ToolsIntegration.ShowImageCombinerWindow(
                taskSettings.ToolsSettingsReference.ImageCombinerOptions,
                new ImageCombinerServices
                {
                    CreatePreviewAsync = CreateImageCombinerPreviewAsync,
                    ProcessAsync = request => ProcessCombinedImagesAsync(request, activeTaskSettings)
                },
                imageFiles?.ToArray());
        }

        private static Task<byte[]> CreateImageCombinerPreviewAsync(ImageCombineRequest request)
        {
            return Task.Run(() =>
            {
                using Bitmap output = CombineImages(request);
                if (output == null)
                {
                    return null;
                }

                using MemoryStream stream = new MemoryStream();
                output.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            });
        }

        private static async Task ProcessCombinedImagesAsync(ImageCombineRequest request, TaskSettings taskSettings)
        {
            Bitmap output = await Task.Run(() => CombineImages(request));
            if (output != null)
            {
                UploadManager.RunImageTask(output, taskSettings);
            }
        }

        private static Bitmap CombineImages(ImageCombineRequest request)
        {
            return SkiaImageHelpers.CombineImages(
                request.ImageFiles,
                (ImageOrientation)request.Options.Orientation,
                (ShareX.HelpersLib.ImageCombinerAlignment)request.Options.Alignment,
                request.Options.Space,
                request.Options.WrapAfter,
                request.Options.AutoFillBackground);
        }

        public static void OpenImageComparer()
        {
            ToolsIntegration.ShowImageComparerWindow();
        }

        public static void OpenIconConverter()
        {
            ToolsIntegration.ShowIconConverterWindow();
        }

        public static void OpenBackgroundRemover(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            ToolsIntegration.ShowBackgroundRemoverWindow(AppPaths.ModelsFolder, taskSettings.ToolsSettingsReference.BackgroundRemoverOptions);
        }

        public static void CombineImages(IEnumerable<string> imageFiles, ImageOrientation orientation, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            Bitmap output = SkiaImageHelpers.CombineImages(imageFiles, orientation,
                (ShareX.HelpersLib.ImageCombinerAlignment)taskSettings.ToolsSettings.ImageCombinerOptions.Alignment,
                taskSettings.ToolsSettings.ImageCombinerOptions.Space, taskSettings.ToolsSettings.ImageCombinerOptions.WrapAfter,
                taskSettings.ToolsSettings.ImageCombinerOptions.AutoFillBackground);

            if (output != null)
            {
                UploadManager.RunImageTask(output, taskSettings);
            }
        }

        public static void OpenImageSplitter()
        {
            ToolsIntegration.ShowImageSplitterWindow();
        }

        public static void OpenAnimatedGifMaker(IEnumerable<string> imageFiles = null)
        {
            ToolsIntegration.ShowAnimatedGifMakerWindow(imageFiles);
        }

        public static void OpenAnimatedGifTrimmer(string inputFilePath = null, TaskSettings taskSettings = null)
        {
            taskSettings ??= TaskSettings.GetDefaultTaskSettings();
            ToolsIntegration.ShowAnimatedGifTrimmerWindow(inputFilePath,
                () => PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings));
        }

        public static void OpenImageResizer(IEnumerable<string> imageFiles = null)
        {
            ToolsIntegration.ShowImageResizerWindow(imageFiles);
        }

        public static void OpenImageConverter()
        {
            ToolsIntegration.ShowImageConverterWindow();
        }

        public static void OpenImageWatermark()
        {
            ToolsIntegration.ShowImageWatermarkWindow();
        }

        public static void OpenImageThumbnailer()
        {
            ToolsIntegration.ShowImageThumbnailerWindow();
        }

        public static void OpenVideoConverter(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            if (!CheckFileMediaTools(taskSettings))
            {
                return;
            }

            ShowVideoConverter(taskSettings);
        }

        public static void OpenVideoConverter(string filePath, TaskSettings taskSettings = null)
        {
            if (!string.IsNullOrEmpty(filePath))
            {
                if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

                if (!CheckFileMediaTools(taskSettings))
                {
                    return;
                }

                ShowVideoConverter(taskSettings, filePath);
            }
        }

        private static void ShowVideoConverter(TaskSettings taskSettings, string inputFilePath = null)
        {
            string ffmpegFilePath = taskSettings.CaptureSettings.FFmpegOptions.FFmpegPath;
            ToolsIntegration.ShowVideoConverterWindow(
                taskSettings.ToolsSettingsReference.VideoConverterOptions,
                (request, progress, cancellationToken) => RunVideoConversionAsync(ffmpegFilePath, request, progress, cancellationToken),
                inputFilePath,
                getSupport: () => FileMediaFeatureSupport.Get(ffmpegFilePath));
        }

        private static Task<VideoConversionResult> RunVideoConversionAsync(
            string ffmpegFilePath,
            VideoConversionRequest request,
            IProgress<double> progress,
            CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                using FFmpegCLIManager ffmpeg = new FFmpegCLIManager(ffmpegFilePath)
                {
                    ShowError = false,
                    TrackEncodeProgress = true
                };

                ffmpeg.EncodeProgressChanged += percentage => progress.Report(percentage);
                using CancellationTokenRegistration registration = cancellationToken.Register(ffmpeg.Close);
                cancellationToken.ThrowIfCancellationRequested();
                FeatureSupport support = FileMediaFeatureSupport.Get(ffmpegFilePath);
                if (!support.IsSupported)
                {
                    return new VideoConversionResult(false, false, support.Reason);
                }

                bool succeeded = ffmpeg.Run(request.Arguments);
                bool wasCancelled = cancellationToken.IsCancellationRequested || ffmpeg.StopRequested;

                if (succeeded && !wasCancelled && request.AutoOpenFolder)
                {
                    FileHelpers.OpenFolderWithFile(request.OutputFilePath);
                }

                string errorMessage = null;
                if (!succeeded && !wasCancelled)
                {
                    errorMessage = ffmpeg.Output.ToString()
                        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .LastOrDefault();
                }

                VideoConversionOutputInfo outputInfo = null;
                if (succeeded && !wasCancelled)
                {
                    outputInfo = GetVideoConversionOutputInfo(ffmpegFilePath, request.OutputFilePath);
                }

                return new VideoConversionResult(succeeded, wasCancelled, errorMessage, outputInfo);
            }, cancellationToken);
        }

        private static VideoConversionOutputInfo GetVideoConversionOutputInfo(string ffmpegFilePath, string outputFilePath)
        {
            try
            {
                FileInfo fileInfo = new FileInfo(outputFilePath);
                if (!fileInfo.Exists)
                {
                    return null;
                }

                using FFmpegCLIManager probe = new FFmpegCLIManager(ffmpegFilePath)
                {
                    ShowError = false
                };

                // "ffmpeg -i" without an output exits with an error, but still prints the stream summary.
                probe.Run($"-hide_banner -i \"{outputFilePath}\"");
                return VideoConversionOutputInfo.FromFFmpegOutput(probe.Output.ToString(), fileInfo.Length);
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
                return null;
            }
        }

        public static void OpenVideoPlayer(string inputFilePath = null)
        {
            ToolsIntegration.ShowVideoPlayerWindow(inputFilePath);
        }

        public static void OpenVideoTrimmer(TaskSettings taskSettings = null, string inputFilePath = null)
        {
            taskSettings ??= TaskSettings.GetDefaultTaskSettings();
            // The system's video playback opens videos without FFmpeg, which is then resolved only to export.
            if (PlatformServices.Current.VideoPlayback.Support.IsSupported || CheckFileMediaTools(taskSettings))
            {
                ToolsIntegration.ShowVideoTrimmerWindow(
                    taskSettings.CaptureSettings.FFmpegOptions.FFmpegPath,
                    inputFilePath,
                    () => PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings),
                    () => CheckFFmpeg(taskSettings) ? taskSettings.CaptureSettings.FFmpegOptions.FFmpegPath : null);
            }
        }

        public static void OpenVideoThumbnailer(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            if (!CheckFileMediaTools(taskSettings))
            {
                return;
            }

            taskSettings.ToolsSettingsReference.VideoThumbnailOptions.DefaultOutputDirectory = GetScreenshotsFolder(taskSettings);
            ToolsIntegration.ShowVideoThumbnailerWindow(
                taskSettings.CaptureSettings.FFmpegOptions.FFmpegPath,
                taskSettings.ToolsSettingsReference.VideoThumbnailOptions,
                thumbnails =>
                {
                    if (taskSettings.ToolsSettingsReference.VideoThumbnailOptions.UploadThumbnails)
                    {
                        foreach (VideoThumbnailInfo thumbnailInfo in thumbnails)
                        {
                            UploadManager.UploadFile(thumbnailInfo.FilePath, taskSettings);
                        }
                    }
                });
        }

        public static void OpenBorderlessWindow(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            BorderlessWindowSettings settings = taskSettings.ToolsSettingsReference.BorderlessWindowSettings;

            ToolsIntegration.ShowBorderlessWindow(
                settings,
                BorderlessWindowManager.ToggleBorderlessWindow,
                playNotificationSound: () => PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings));
        }

        public static void MakeActiveWindowBorderless(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            try
            {
                IntPtr handle = new IntPtr(PlatformServices.Current.Windows.GetActiveWindowHandle());

                if (handle != IntPtr.Zero)
                {
                    BorderlessWindowManager.ToggleBorderlessWindow(handle, taskSettings.ToolsSettings.BorderlessWindowSettings.ExcludeTaskbarArea);

                    PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);
                }
            }
            catch (Exception e)
            {
                e.ShowError();
            }
        }

        public static void MakeActiveWindowTopMost(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            try
            {
                IWindowManagementService windowManagement = PlatformServices.Current.WindowManagement;
                long handle = PlatformServices.Current.Windows.GetActiveWindowHandle();

                if (handle != 0 && windowManagement.GetDetails(handle)?.IsTopMost is bool topMost)
                {
                    windowManagement.SetTopMost(handle, !topMost);

                    PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);
                }
            }
            catch (Exception e)
            {
                e.ShowError();
            }
        }

        public static void OpenInspectWindow()
        {
            ToolsIntegration.ShowInspectWindowWindow();
        }

        public static void OpenClipboardViewer()
        {
            ToolsIntegration.ShowClipboardViewerWindow();
        }

        public static void OpenImageEditor(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            AnnotateImageAsync(null, null, taskSettings);
        }

        public static void AnnotateImageFromFile(string filePath, TaskSettings taskSettings = null)
        {
            if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

                Bitmap bmp = SkiaImageHelpers.LoadImage(filePath);

                AnnotateImageAsync(bmp, filePath, taskSettings);
            }
            else
            {
                MessageBox.Show(string.Format(Strings.TaskHelpers_FileDoesNotExist, filePath), "ShareX", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // Takes ownership of bmp; the editor works on its own copy.
        public static void AnnotateImageAsync(Bitmap bmp, string filePath, TaskSettings taskSettings)
        {
            ThreadWorker worker = new ThreadWorker();

            worker.DoWork += () =>
            {
                using Bitmap source = bmp;
                bmp = AnnotateImage(source, filePath, taskSettings);
            };

            worker.Completed += () =>
            {
                if (bmp != null)
                {
                    UploadManager.RunImageTask(bmp, taskSettings);
                }
            };

            worker.Start(ApartmentState.STA);
        }

        public static Bitmap AnnotateImage(Bitmap bmp, string filePath, TaskSettings taskSettings, bool taskMode = false)
        {
            return AnnotateImageModern(bmp, filePath, taskSettings, taskMode);
        }

        private static Bitmap AnnotateImageModern(Bitmap bmp, string filePath, TaskSettings taskSettings, bool taskMode = false,
            bool openBackgroundPanel = false)
        {
            Bitmap bmpResult = null;

            ImageEditorCallbacks events = new ImageEditorCallbacks
            {
                CopyImageRequested = (skBitmap) =>
                {
                    using Bitmap img = skBitmap.Copy();
                    CopyImageOnUiThread(img);
                },
                SaveImageRequested = (skBitmap, newFilePath) =>
                {
                    using Bitmap img = skBitmap.Copy();

                    if (string.IsNullOrEmpty(newFilePath))
                    {
                        string screenshotsFolder = GetScreenshotsFolder(taskSettings);
                        string fileName = GetFileName(taskSettings, taskSettings.ImageSettings.ImageFormat.GetFileExtension(), img);
                        newFilePath = Path.Combine(screenshotsFolder, fileName);
                    }

                    SkiaImageHelpers.SaveImage(img, newFilePath);
                    return newFilePath;
                },
                SaveImageAsRequested = (skBitmap, newFilePath) =>
                {
                    using Bitmap img = skBitmap.Copy();

                    if (string.IsNullOrEmpty(newFilePath))
                    {
                        string screenshotsFolder = GetScreenshotsFolder(taskSettings);
                        string fileName = GetFileName(taskSettings, taskSettings.ImageSettings.ImageFormat.GetFileExtension(), img);
                        newFilePath = Path.Combine(screenshotsFolder, fileName);
                    }

                    newFilePath = SkiaImageHelpers.SaveImageFileDialog(img, newFilePath);
                    return newFilePath;
                },
                PrintImageRequested = (skBitmap) =>
                {
                    Bitmap bmp = skBitmap.Copy();
                    PrintImageOnUiThread(bmp);
                },
                PinImageRequested = (skBitmap) =>
                {
                    Bitmap bmp = skBitmap.Copy();
                    PinToScreen(bmp, taskSettings);
                },
                UploadImageRequested = (skBitmap) =>
                {
                    Bitmap bmp = skBitmap.Copy();
                    UploadImageOnUiThread(bmp, taskSettings);
                },
                CaptureRegionRequested = async () => await RegionCaptureTasks.GetRegionImageAsync(taskSettings.CaptureSettings.RegionCaptureOptions),
                CaptureFullscreenRequested = () => Task.FromResult(GetScreenshot(taskSettings).CaptureFullscreen())
            };

            SKBitmap skBitmapResult = null;

            if (bmp != null)
            {
                using SKBitmap skBitmap = CopyBitmapForEditor(bmp);
                skBitmapResult = ImageEditorIntegration.ShowEditorDialog(skBitmap, taskSettings.ToolsSettingsReference.ImageEditorOptions,
                    events, taskMode, filePath, openBackgroundPanel);
            }
            else
            {
                skBitmapResult = ImageEditorIntegration.ShowEditorDialog(taskSettings.ToolsSettingsReference.ImageEditorOptions,
                    events, taskMode, filePath, openBackgroundPanel);
            }

            if (skBitmapResult != null)
            {
                using (skBitmapResult)
                {
                    bmpResult = skBitmapResult.Copy();
                }
            }

            return bmpResult;
        }

        // Give the editor an independent copy of the captured pixels.
        private static SKBitmap CopyBitmapForEditor(Bitmap bitmap) => bitmap.Copy();
        private static SKBitmap CopyBitmap(SKBitmap bitmap) => bitmap.Copy();

        private static void CopyImageOnUiThread(Bitmap bmp)
        {
            InvokeOnUiThread(() => ClipboardHelpers.CopyImage(bmp));
        }

        private static void UploadImageOnUiThread(Bitmap bmp, TaskSettings taskSettings = null)
        {
            InvokeOnUiThread(() => UploadManager.UploadImage(bmp, taskSettings));
        }

        private static void PrintImageOnUiThread(Bitmap bmp)
        {
            InvokeOnUiThread(() =>
            {
                using (bmp)
                {
                    PrintImage(bmp);
                }
            });
        }

        private static void InvokeOnUiThread(Action action)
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

        public static void OpenPhotoEditor(string filePath = null, TaskSettings taskSettings = null)
        {
            OpenPhotoEditor(string.IsNullOrEmpty(filePath) ? null : [filePath], null, taskSettings);
        }

        public static void OpenPhotoEditor(IEnumerable<string> filePaths, Bitmap image, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            PhotoEditorIntegration.Show(CreatePhotoEditorServices(taskSettings), filePaths, image, image != null ? "Screenshot" : null);
        }

        // Blocks until the Photo editor window closes and returns the edited image.
        public static Bitmap OpenPhotoEditorTask(Bitmap image, TaskSettings taskSettings)
        {
            return PhotoEditorIntegration.ShowTaskDialog(CreatePhotoEditorServices(taskSettings), image, "Screenshot");
        }

        private static PhotoEditorServices CreatePhotoEditorServices(TaskSettings taskSettings)
        {
            return new PhotoEditorServices
            {
                SettingsFilePath = StartupOptions.Sandbox ? null : Path.Combine(AppPaths.PersonalFolder, "PhotoEditor.json"),
                DefaultFolder = GetScreenshotsFolder(taskSettings),
                UploadImage = skBitmap => UploadImageOnUiThread(skBitmap.Copy(), taskSettings),
                CopyImage = skBitmap => CopyImageOnUiThread(skBitmap),
                PinImage = skBitmap => PinToScreen(skBitmap.Copy(), taskSettings),
                PrintImage = skBitmap => PrintImageOnUiThread(skBitmap.Copy()),
                RunImageTask = (skBitmap, path) =>
                {
                    Bitmap copy = skBitmap.Copy();
                    InvokeOnUiThread(() => UploadManager.RunImageTask(copy, taskSettings));
                },
                CaptureRegion = async () => await RegionCaptureTasks.GetRegionImageAsync(taskSettings.CaptureSettings.RegionCaptureOptions),
                CaptureFullscreen = () => Task.FromResult(GetScreenshot(taskSettings).CaptureFullscreen())
            };
        }

        public static void OpenPixelEditor(string filePath = null, TaskSettings taskSettings = null)
        {
            OpenPixelEditor(string.IsNullOrEmpty(filePath) ? null : [filePath], taskSettings);
        }

        public static void OpenPixelEditor(IEnumerable<string> filePaths, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            PixelEditorServices services = new PixelEditorServices
            {
                SettingsFilePath = StartupOptions.Sandbox ? null : Path.Combine(AppPaths.PersonalFolder, "PixelEditor.json"),
                DefaultFolder = GetScreenshotsFolder(taskSettings),
                UploadImage = skBitmap => UploadImageOnUiThread(skBitmap.Copy(), taskSettings)
            };

            PixelEditorIntegration.Show(services, filePaths);
        }

        public static void OpenImageBeautifier(TaskSettings taskSettings = null)
        {
            string filePath = SkiaImageHelpers.OpenImageFileDialog();

            OpenImageBeautifier(filePath, taskSettings);
        }

        public static void OpenImageBeautifier(string filePath, TaskSettings taskSettings = null)
        {
            if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

                Bitmap bmp = SkiaImageHelpers.LoadImage(filePath);
                Bitmap bmpResult = null;
                ThreadWorker worker = new ThreadWorker();

                worker.DoWork += () =>
                {
                    using (bmp)
                    {
                        bmpResult = AnnotateImageModern(bmp, filePath, taskSettings, openBackgroundPanel: true);
                    }
                };

                worker.Completed += () =>
                {
                    if (bmpResult != null)
                    {
                        UploadManager.RunImageTask(bmpResult, taskSettings);
                    }
                };

                worker.Start(ApartmentState.STA);
            }
        }

        public static Bitmap BeautifyImage(Bitmap bmp, TaskSettings taskSettings = null)
        {
            if (bmp != null)
            {
                if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

                try
                {
                    return AnnotateImageModern(bmp, null, taskSettings, taskMode: true, openBackgroundPanel: true);
                }
                finally
                {
                    bmp.Dispose();
                }
            }

            return null;
        }

        public static void OpenImageEffects(TaskSettings taskSettings = null)
        {
            string filePath = SkiaImageHelpers.OpenImageFileDialog();

            OpenImageEffects(filePath, taskSettings);
        }

        public static void OpenImageEffects(string filePath, TaskSettings taskSettings = null)
        {
            if (!string.IsNullOrEmpty(filePath))
            {
                Bitmap bmp = SkiaImageHelpers.LoadImage(filePath);

                if (bmp != null)
                {
                    if (taskSettings == null) taskSettings = ApplicationState.DefaultTaskSettings;

                    using (bmp)
                    {
                        using SKBitmap skiaSource = CopyBitmap(bmp);
                        ImageEffectsIntegration.ShowToolWindow(skiaSource,
                            taskSettings.ImageSettingsReference.ImageEffectPresets,
                            taskSettings.ImageSettings.SelectedImageEffectPreset,
                            CreateImageEffectsCallbacks(taskSettings), filePath,
                            selectedIndex => taskSettings.ImageSettingsReference.SelectedImageEffectPreset = selectedIndex);
                    }
                }
            }
        }

        public static void OpenImageEffectsSingleton(TaskSettings taskSettings = null, string importJson = null)
        {
            if (taskSettings == null) taskSettings = ApplicationState.DefaultTaskSettings;

            ImageEffectsIntegration.ShowPresetWindow(taskSettings.ImageSettings.ImageEffectPresets,
                taskSettings.ImageSettings.SelectedImageEffectPreset,
                selectedIndex => taskSettings.ImageSettings.SelectedImageEffectPreset = selectedIndex,
                importJson, CreateImageEffectsCallbacks(taskSettings));
        }

        private static ImageEffectsCallbacks CreateImageEffectsCallbacks(TaskSettings taskSettings)
        {
            return new ImageEffectsCallbacks
            {
                LoadImageFromFile = () =>
                {
                    string path = SkiaImageHelpers.OpenImageFileDialog();
                    SKBitmap image = !string.IsNullOrWhiteSpace(path) ? SkiaImageHelpers.LoadImage(path) : null;
                    return image != null ? new ImageEffectsSource(image, path) : null;
                },
                LoadImageFromClipboard = () =>
                {
                    Bitmap image = ClipboardHelpers.GetImage();
                    return image != null ? new ImageEffectsSource(image) : null;
                },
                SaveImage = (image, path) =>
                {
                    return SkiaImageHelpers.SaveImageFileDialog(image, path);
                },
                UploadImage = image => UploadManager.RunImageTask(image.Copy(), taskSettings),
                OpenImageEffectsPage = () => URLHelpers.OpenURL(Links.ImageEffects)
            };
        }

        public static void OpenImageViewer()
        {
            ImageViewerWindowIntegration.ShowImage();
        }

        public static void OpenImageViewer(string filePath)
        {
            if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                ImageViewerWindowIntegration.ShowImage(filePath);
            }
        }

        public static void OpenMonitorTest()
        {
            ToolsIntegration.ShowMonitorTestWindow();
        }

        public static void OpenNetworkMonitor()
        {
            string logFilePath = AppPaths.LogsFilePath != null
                ? Path.Combine(AppPaths.LogsFolder, "NetworkMonitor.log")
                : null;
            ToolsIntegration.ShowNetworkMonitorWindow(new NetworkMonitorServices
            {
                LogFilePath = logFilePath,
                CopyText = text => ClipboardHelpers.CopyText(text),
                OpenFile = path => FileHelpers.OpenFile(path)
            });
        }

        public static void OpenRemoteStorageBrowser()
        {
            SettingManager.WaitUploadersConfig();

            UploadersConfig config = ApplicationState.UploadersConfig;
            List<IRemoteStorageProvider> providers = new List<IRemoteStorageProvider>();

            if (UploadersConfigValidator.Validate(FileDestination.AmazonS3, config))
            {
                providers.Add(new AmazonS3RemoteStorageProvider(config.AmazonS3Settings, !SystemOptions.DisableUpload));
            }

            if (config.FTPAccountList != null)
            {
                foreach (FTPAccount account in config.FTPAccountList)
                {
                    if (!UploadersConfigValidator.IsValidRemoteStorageAccount(account))
                    {
                        continue;
                    }

                    if (account.Protocol is FTPProtocol.FTP or FTPProtocol.FTPS)
                    {
                        providers.Add(new FTPRemoteStorageProvider(account, !SystemOptions.DisableUpload));
                    }
                    else
                    {
                        providers.Add(new SFTPRemoteStorageProvider(account, !SystemOptions.DisableUpload));
                    }
                }
            }

            if (providers.Count == 0)
            {
                MessageBox.Show(Strings.TaskHelpers_RemoteStorageNotConfigured,
                    "ShareX - " + Strings.MainMenuBuilder_RemoteStorageBrowser.TrimEnd('.', '…'),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            ToolsIntegration.ShowRemoteStorageBrowserWindow(providers, new RemoteStorageBrowserServices
            {
                OpenUrl = URLHelpers.OpenURL
            });
        }

        public static void OpenQRCode(string text = null)
        {
            if (text == null)
            {
                string clipboardText = ClipboardHelpers.GetText(true);
                if (CheckQRCodeContent(clipboardText))
                {
                    text = clipboardText;
                }
            }

            ShowQRCodeWindow(new QRCodeWindowOptions { InitialText = text });
        }

        public static void OpenQRCodeScanFromImageFile(string filePath)
        {
            ShowQRCodeWindow(new QRCodeWindowOptions { InitialImageFilePath = filePath });
        }

        public static void OpenQRCodeScanScreen()
        {
            ShowQRCodeWindow(new QRCodeWindowOptions { InitialScanMode = QRCodeScanMode.Screen });
        }

        public static void OpenQRCodeScanRegion()
        {
            ShowQRCodeWindow(new QRCodeWindowOptions { InitialScanMode = QRCodeScanMode.Region });
        }

        private static void ShowQRCodeWindow(QRCodeWindowOptions options)
        {
            ToolsIntegration.ShowQRCodeWindow(new QRCodeServices
            {
                GeneratePreviewAsync = GenerateQRCodePreviewAsync,
                ScanAsync = ScanQRCodeAsync,
                SaveAsync = SaveQRCodeAsync,
                CopyImage = CopyQRCodeImage,
                UploadImage = UploadQRCodeImage,
                PlayNotificationSound = () => PlayNotificationSoundAsync(NotificationSound.ActionCompleted)
            }, options);
        }

        private static Task<byte[]> GenerateQRCodePreviewAsync(string text, int size)
        {
            return Task.Run(() =>
            {
                using Image image = GenerateQRCode(text, size);
                if (image == null)
                {
                    return null;
                }

                using MemoryStream stream = new MemoryStream();
                image.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            });
        }

        private static async Task<string[]> ScanQRCodeAsync(QRCodeScanMode mode, string filePath)
        {
            using Bitmap bitmap = mode switch
            {
                QRCodeScanMode.Screen => await new Screenshot().CaptureFullscreenAsync(),
                QRCodeScanMode.Region => await RegionCaptureTasks.GetRegionImageAsync(
                    TaskSettings.GetDefaultTaskSettings().CaptureSettings.RegionCaptureOptions),
                QRCodeScanMode.ImageFile when !string.IsNullOrWhiteSpace(filePath) => SkiaImageHelpers.LoadImage(filePath),
                _ => null
            };

            return bitmap != null ? BarcodeScan(bitmap) : null;
        }

        private static Task SaveQRCodeAsync(string text, int size, string filePath)
        {
            return Task.Run(() =>
            {
                if (filePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                {
                    BarcodeWriterSvg writer = new BarcodeWriterSvg
                    {
                        Format = BarcodeFormat.QR_CODE,
                        Options = new QrCodeEncodingOptions
                        {
                            Width = size,
                            Height = size,
                            CharacterSet = "UTF-8"
                        }
                    };
                    var svgImage = writer.Write(text);
                    File.WriteAllText(filePath, svgImage.Content, Encoding.UTF8);
                }
                else
                {
                    using Image image = GenerateQRCode(text, size);
                    if (image != null)
                    {
                        SkiaImageHelpers.SaveImage(image, filePath);
                    }
                }
            });
        }

        private static void CopyQRCodeImage(string text, int size)
        {
            using Image image = GenerateQRCode(text, size);
            if (image != null)
            {
                ClipboardHelpers.CopyImage(image);
            }
        }

        private static void UploadQRCodeImage(string text, int size)
        {
            using Image image = GenerateQRCode(text, size);
            if (image != null)
            {
                UploadImageOnUiThread(image.Copy());
            }
        }

        public static void OpenRuler(TaskSettings taskSettings = null)
        {
            ToolsIntegration.ShowRulerWindow();
        }

        public static void OpenClassicRuler(TaskSettings taskSettings = null)
        {
            taskSettings ??= ApplicationState.DefaultTaskSettings;
            RegionCaptureOptions options = taskSettings.CaptureSettings.RegionCaptureOptions;

            ToolsIntegration.ShowClassicRulerWindow(new ClassicRulerOptions
            {
                ShowInfo = options.ShowInfo,
                UseCustomInfoText = options.UseCustomInfoText,
                CustomInfoText = options.CustomInfoText,
                ShowMagnifier = options.ShowMagnifier,
                UseSquareMagnifier = options.UseSquareMagnifier,
                MagnifierSize = options.MagnifierSize,
                MagnifierPixelCount = options.MagnifierPixelCount,
                BackgroundDimStrength = options.BackgroundDimStrength,
                DimAllExceptSelection = options.DimAllExceptSelection,
                ShowCenterCrosshair = options.ShowCenterCrosshair,
                ShowScreenCrosshair = options.ShowScreenCrosshair,
                // Window snapping goes through the platform window service, as in region capture.
                GetWindowRectangles = options.DetectWindows && PlatformServices.Current.Windows.Support.IsSupported ? ignoredHandle =>
                {
                    bool detectControls = options.DetectControls &&
                        PlatformServices.Current.WindowManagement.GetSupport(WindowManagementFeature.ChildControls).IsSupported;
                    // Enumerating child controls of a hung application can stall; give up after five seconds.
                    using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

                    return PlatformServices.Current.Windows.GetSnapTargets(detectControls, ignoredHandle.ToInt64(), timeout.Token)
                        .Select(target => new Rectangle(target.Bounds.X, target.Bounds.Y, target.Bounds.Width, target.Bounds.Height))
                        .ToList();
                } : null
            });
        }

        public static void OpenMouseHighlighter(TaskSettings taskSettings = null)
        {
            taskSettings ??= ApplicationState.DefaultTaskSettings;
            ToolsIntegration.ShowMouseHighlighterWindow(taskSettings.ToolsSettingsReference.MouseHighlighterOptions,
                () => SettingManager.SaveApplicationConfigAsync());
        }

        public static Task<UploadResult> SearchImageUsingGoogleLensAsync(string url)
        {
            return new GoogleLensSharingService().CreateSharer(null, null).ShareURLAsync(url);
        }

        public static Task<UploadResult> SearchImageUsingBingAsync(string url)
        {
            return new BingVisualSearchSharingService().CreateSharer(null, null).ShareURLAsync(url);
        }

        public static void AnalyzeImage(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            ShowAnalyzeImageWindow(null, taskSettings);
        }

        public static void AnalyzeImage(string filePath, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            ShowAnalyzeImageWindow(filePath, taskSettings);
        }

        private static void ShowAnalyzeImageWindow(string filePath, TaskSettings taskSettings)
        {
            AIOptions options = taskSettings.ToolsSettingsReference.AIOptions;

            ToolsIntegration.ShowAnalyzeImageWindow(
                filePath,
                options,
                async () =>
                {
                    using Bitmap region = await RegionCaptureTasks.GetRegionImageAsync(taskSettings.CaptureSettings.RegionCaptureOptions);
                    if (region == null)
                    {
                        return null;
                    }

                    using MemoryStream stream = new MemoryStream();
                    region.Save(stream, ImageFormat.Png);
                    return stream.ToArray();
                },
                () => PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings));
        }

        public static async Task OCRImage(TaskSettings taskSettings = null, bool autoHideMainWindow = false)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            Bitmap bmp;

            if (autoHideMainWindow)
            {
                MainWindowIntegration.Hide(temporary: true);
                await Task.Delay(250);
            }

            try
            {
                bmp = await RegionCaptureTasks.GetRegionImageAsync(taskSettings.CaptureSettings.RegionCaptureOptions);
            }
            finally
            {
                if (autoHideMainWindow)
                {
                    MainWindowIntegration.Activate();
                }
            }

            using (bmp)
            {
                await OCRImage(bmp, taskSettings);
            }
        }

        public static async Task OCRImage(string filePath, TaskSettings taskSettings = null)
        {
            if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                using (Bitmap bmp = SkiaImageHelpers.LoadImage(filePath))
                {
                    await OCRImage(bmp, filePath, taskSettings);
                }
            }
        }

        public static async Task OCRImage(Bitmap bmp, TaskSettings taskSettings = null)
        {
            await OCRImage(bmp, null, taskSettings);
        }

        public static async Task OCRImage(Bitmap bmp, string filePath = null, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            OCROptions options = taskSettings.CaptureSettingsReference.OCROptions;

            try
            {
                if (bmp != null)
                {
                    if (options.Silent)
                    {
                        await AsyncOCRImage(bmp, filePath, taskSettings);
                    }
                    else
                    {
                        if (Helpers.IsDefaultSettings(options.ServiceLinks, OCROptions.DefaultServiceLinks, (x, y) => x.Name == y.Name))
                        {
                            options.ServiceLinks = OCROptions.DefaultServiceLinks;
                        }

                        using MemoryStream imageStream = new MemoryStream();
                        bmp.Save(imageStream, ImageFormat.Png);

                        string result = await ToolsIntegration.ShowOCRWindowAsync(
                            imageStream.ToArray(),
                            options,
                            async imageData =>
                            {
                                using Bitmap source = SkiaImageHelpers.ByteArrayToBitmap(imageData);
                                return await OCRHelper.Recognize(source);
                            },
                            async () =>
                            {
                                using Bitmap region = await RegionCaptureTasks.GetRegionImageAsync(taskSettings.CaptureSettings.RegionCaptureOptions);
                                if (region == null)
                                {
                                    return null;
                                }

                                using MemoryStream regionStream = new MemoryStream();
                                region.Save(regionStream, ImageFormat.Png);
                                return regionStream.ToArray();
                            });

                        if (!string.IsNullOrEmpty(result) && !string.IsNullOrEmpty(filePath))
                        {
                            string textFilePath = Path.ChangeExtension(filePath, "txt");
                            File.WriteAllText(textFilePath, result, Encoding.UTF8);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                e.ShowError(false);
            }
        }

        private static async Task AsyncOCRImage(Bitmap bmp, string filePath = null, TaskSettings taskSettings = null)
        {
            if (bmp != null)
            {
                if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

                OCROptions options = taskSettings.CaptureSettingsReference.OCROptions;

                string result = await OCRHelper.OCR(bmp, options.SingleLine, options.SeparateParagraphs);

                if (!string.IsNullOrEmpty(result))
                {
                    InvokeOnUiThread(() => ClipboardHelpers.CopyText(result));

                    if (!string.IsNullOrEmpty(filePath))
                    {
                        string textFilePath = Path.ChangeExtension(filePath, "txt");
                        File.WriteAllText(textFilePath, result, Encoding.UTF8);
                    }
                }
                else
                {
                    InvokeOnUiThread(() => ClipboardHelpers.Clear());
                }

                PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);
            }
        }

        // Takes ownership of the image. The text is kept on one line, so it stays one line in the history tag editor.
        public static async Task<string> RecognizeTextForHistoryAsync(Bitmap image)
        {
            if (image == null)
            {
                return null;
            }

            using (image)
            {
                return await OCRHelper.OCR(image, true);
            }
        }

        public static void PinToScreen(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            PinToScreenOptions options = taskSettings.ToolsSettingsReference.PinToScreenOptions;
            ToolsIntegration.ShowPinToScreenWindow(new PinToScreenServices
            {
                CaptureRegionAsync = async () =>
                {
                    var selection = await RegionCaptureTasks.GetRegionImageWithRectangleAsync();
                    if (selection == null)
                    {
                        return null;
                    }

                    using Image image = selection.Value.Image;
                    return CreatePinToScreenSource(image, selection.Value.Rectangle.Location);
                },
                GetClipboardImageAsync = () =>
                {
                    using Image image = ClipboardHelpers.TryGetImage();
                    return Task.FromResult(CreatePinToScreenSource(image));
                },
                SelectImageFileAsync = () =>
                {
                    using Image image = SkiaImageHelpers.LoadImageWithFileDialog();
                    return Task.FromResult(CreatePinToScreenSource(image));
                },
                CopyImage = CopyPinnedImage,
                ImagePinned = () => PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings)
            }, options);
        }

        public static void PinToScreen(Image image, TaskSettings taskSettings = null)
        {
            PinToScreen(image, null, taskSettings);
        }

        public static void PinToScreen(Image image, Point? location, TaskSettings taskSettings = null)
        {
            if (image != null)
            {
                if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

                PinToScreenOptions options = taskSettings.ToolsSettingsReference.PinToScreenOptions;
                PinToScreenSource source;
                using (image)
                {
                    source = CreatePinToScreenSource(image, location);
                }

                if (source == null)
                {
                    return;
                }

                ToolsIntegration.PinToScreen(source.ImageData, options, CopyPinnedImage, source.Location);

                PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);
            }
        }

        public static void PinToScreen(string filePath, TaskSettings taskSettings = null)
        {
            Image image = SkiaImageHelpers.LoadImage(filePath);

            PinToScreen(image, taskSettings);
        }

        public static async Task PinToScreenFromScreen(TaskSettings taskSettings = null)
        {
            var selection = await RegionCaptureTasks.GetRegionImageWithRectangleAsync();
            if (selection == null)
            {
                return;
            }

            PinToScreen(selection.Value.Image, selection.Value.Rectangle.Location, taskSettings);
        }

        public static void PinToScreenFromClipboard(TaskSettings taskSettings = null)
        {
            Image image = ClipboardHelpers.TryGetImage();

            if (image != null)
            {
                PinToScreen(image, taskSettings);
            }
            else
            {
                MessageBox.Show(Strings.ClipboardDoesNotContainAnImage, "ShareX - " + Strings.PinToScreen, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static void PinToScreenFromFile(TaskSettings taskSettings = null)
        {
            Image image = SkiaImageHelpers.LoadImageWithFileDialog();

            if (image != null)
            {
                PinToScreen(image, taskSettings);
            }
        }

        public static void PinToScreenCloseAll(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            ToolsIntegration.CloseAllPinnedImages();

            PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);
        }

        private static PinToScreenSource CreatePinToScreenSource(Image image, Point? location = null)
        {
            if (image == null)
            {
                return null;
            }

            using MemoryStream stream = new MemoryStream();
            image.Save(stream, ImageFormat.Png);
            return new PinToScreenSource(stream.ToArray(), location);
        }

        private static void CopyPinnedImage(byte[] imageData)
        {
            using Bitmap image = SkiaImageHelpers.ByteArrayToBitmap(imageData);
            ClipboardHelpers.CopyImage(image);
        }

        public static EDataType FindDataType(string filePath, TaskSettings taskSettings)
        {
            if (FileHelpers.CheckExtension(filePath, taskSettings.AdvancedSettings.ImageExtensions))
            {
                return EDataType.Image;
            }

            if (FileHelpers.CheckExtension(filePath, taskSettings.AdvancedSettings.TextExtensions))
            {
                return EDataType.Text;
            }

            return EDataType.File;
        }

        public static bool ToggleHotkeys(TaskSettings taskSettings = null)
        {
            bool disableHotkeys = !ApplicationState.Settings.DisableHotkeys;
            ToggleHotkeys(disableHotkeys, taskSettings);
            return disableHotkeys;
        }

        public static void ToggleHotkeys(bool disableHotkeys, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            ApplicationState.Settings.DisableHotkeys = disableHotkeys;
            ApplicationState.HotkeyManager.ToggleHotkeys(disableHotkeys);
            MainWindowIntegration.RefreshMenus();

            PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);

            if (taskSettings.GeneralSettings.ShowToastNotificationAfterTaskCompleted)
            {
                ShowNotificationTip(disableHotkeys ? Strings.TaskHelpers_ToggleHotkeys_Hotkeys_disabled_ : Strings.TaskHelpers_ToggleHotkeys_Hotkeys_enabled_);
            }
        }

        /// <summary>
        /// For the file video tools: the platform must support them (R41), then the usual FFmpeg checks apply. Used by the menu, hotkey,
        /// command line and file-open paths alike.
        /// </summary>
        public static bool CheckFileMediaTools(TaskSettings taskSettings)
        {
            FeatureSupport support = PlatformServices.Current.ScreenRecording.GetFileMediaSupport(taskSettings.CaptureSettings.FFmpegOptions.FFmpegPath);

            if (!support.IsSupported)
            {
                DebugHelper.WriteLine("Video tools unavailable: " + support.Reason);
                MessageBox.Show(support.Reason, "ShareX - " + Strings.FFmpegIsMissing, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            return CheckFFmpeg(taskSettings);
        }

        public static bool CheckFFmpeg(TaskSettings taskSettings)
        {
            if (!Environment.Is64BitOperatingSystem && !taskSettings.CaptureSettings.FFmpegOptions.OverrideCLIPath)
            {
                MessageBox.Show(Strings.FFmpegOnlySupports64BitOperatingSystems,
                    "ShareX - " + Strings.FFmpegIsMissing, MessageBoxButtons.OK, MessageBoxIcon.Warning);

                return false;
            }

            string ffmpegPath = taskSettings.CaptureSettings.FFmpegOptions.FFmpegPath;

            if (!File.Exists(ffmpegPath))
            {
                MessageBox.Show(Strings.FFmpegDoesNotExistAtTheFollowingPath + "\r\n" + ffmpegPath,
                    "ShareX - " + Strings.FFmpegIsMissing, MessageBoxButtons.OK, MessageBoxIcon.Warning);

                return false;
            }

            return true;
        }

        public static void PlayNotificationSoundAsync(NotificationSound notificationSound, TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            switch (notificationSound)
            {
                case NotificationSound.Capture:
                    if (taskSettings.GeneralSettings.PlaySoundAfterCapture)
                    {
                        if (taskSettings.GeneralSettings.UseCustomCaptureSound && !string.IsNullOrEmpty(taskSettings.GeneralSettings.CustomCaptureSoundPath))
                        {
                            Helpers.PlaySoundAsync(taskSettings.GeneralSettings.CustomCaptureSoundPath);
                        }
                        else
                        {
                            Helpers.PlaySoundSync(Resources.CaptureSound);
                        }
                    }
                    break;
                case NotificationSound.TaskCompleted:
                    if (taskSettings.GeneralSettings.PlaySoundAfterUpload)
                    {
                        if (taskSettings.GeneralSettings.UseCustomTaskCompletedSound && !string.IsNullOrEmpty(taskSettings.GeneralSettings.CustomTaskCompletedSoundPath))
                        {
                            Helpers.PlaySoundAsync(taskSettings.GeneralSettings.CustomTaskCompletedSoundPath);
                        }
                        else
                        {
                            Helpers.PlaySoundSync(Resources.TaskCompletedSound);
                        }
                    }
                    break;
                case NotificationSound.ActionCompleted:
                    if (taskSettings.GeneralSettings.PlaySoundAfterAction)
                    {
                        if (taskSettings.GeneralSettings.UseCustomActionCompletedSound && !string.IsNullOrEmpty(taskSettings.GeneralSettings.CustomActionCompletedSoundPath))
                        {
                            Helpers.PlaySoundAsync(taskSettings.GeneralSettings.CustomActionCompletedSoundPath);
                        }
                        else
                        {
                            Helpers.PlaySoundSync(Resources.ActionCompletedSound);
                        }
                    }
                    break;
                case NotificationSound.Error:
                    if (taskSettings.GeneralSettings.PlaySoundAfterUpload)
                    {
                        if (taskSettings.GeneralSettings.UseCustomErrorSound && !string.IsNullOrEmpty(taskSettings.GeneralSettings.CustomErrorSoundPath))
                        {
                            Helpers.PlaySoundAsync(taskSettings.GeneralSettings.CustomErrorSoundPath);
                        }
                        else
                        {
                            Helpers.PlaySoundSync(Resources.ErrorSound);
                        }
                    }
                    break;
            }
        }

        public static void OpenUploadersConfigWindow(IUploaderService uploaderService = null)
        {
            SettingManager.WaitUploadersConfig();
            DestinationSettingsIntegration.Show(ApplicationState.UploadersConfig, uploaderService,
                () => SettingManager.SaveUploadersConfigAsync(), OpenRemoteStorageBrowser);
        }

        public static void OpenCustomUploaderSettingsWindow()
        {
            CustomUploaderSettingsIntegration.Show();
        }

        public static string FindMenuIcon(HotkeyType hotkeyType)
        {
            return hotkeyType switch
            {
                HotkeyType.None => AppIcons.CircleDashed,

                // Upload
                HotkeyType.FileUpload => AppIcons.FileUpload,
                HotkeyType.FolderUpload => AppIcons.FolderUpload,
                HotkeyType.ClipboardUpload => AppIcons.UploadClipboard,
                HotkeyType.ClipboardUploadWithContentViewer => AppIcons.ClipboardViewer,
                HotkeyType.UploadText => AppIcons.FileText,
                HotkeyType.UploadURL => AppIcons.Link,
                HotkeyType.DragDropUpload => AppIcons.DragDropUpload,
                HotkeyType.ShortenURL => AppIcons.ShortLink,
                HotkeyType.StopUploads => AppIcons.CircleStop,

                // Screen capture
                HotkeyType.PrintScreen => AppIcons.Fullscreen,
                HotkeyType.ActiveWindow => AppIcons.Window,
                HotkeyType.CustomWindow => AppIcons.Window,
                HotkeyType.ActiveMonitor => AppIcons.Monitor,
                HotkeyType.RectangleRegion => AppIcons.Region,
                HotkeyType.RectangleTransparent => AppIcons.RegionTransparent,
                HotkeyType.CustomRegion => AppIcons.Crop,
                HotkeyType.LastRegion => AppIcons.LastRegion,
                HotkeyType.ScrollingCapture => AppIcons.ScrollingCapture,
                HotkeyType.AutoCapture => AppIcons.AutoCapture,
                HotkeyType.StartAutoCapture => AppIcons.CirclePlay,
                HotkeyType.StopAutoCapture => AppIcons.TimerOff,

                // Screen record
                HotkeyType.ScreenRecorder => AppIcons.ScreenRecording,
                HotkeyType.ScreenRecorderActiveWindow => AppIcons.Window,
                HotkeyType.ScreenRecorderCustomRegion => AppIcons.Crop,
                HotkeyType.StartScreenRecorder => AppIcons.CirclePlay,
                HotkeyType.ScreenRecorderGIF => AppIcons.Film,
                HotkeyType.ScreenRecorderGIFActiveWindow => AppIcons.Film,
                HotkeyType.ScreenRecorderGIFCustomRegion => AppIcons.Crop,
                HotkeyType.StartScreenRecorderGIF => AppIcons.CirclePlay,
                HotkeyType.StopScreenRecording => AppIcons.CircleStop,
                HotkeyType.PauseScreenRecording => AppIcons.CirclePause,
                HotkeyType.AbortScreenRecording => AppIcons.CircleX,

                // Tools
                HotkeyType.ColorPicker => AppIcons.Palette,
                HotkeyType.ScreenColorPicker => AppIcons.ScreenColorPicker,
                HotkeyType.Ruler => AppIcons.Measure,
                HotkeyType.ClassicRuler => AppIcons.Ruler,
                HotkeyType.MouseHighlighter => AppIcons.MouseHighlighter,
                HotkeyType.PinToScreen => AppIcons.Pin,
                HotkeyType.PinToScreenFromScreen => AppIcons.PictureInPicture,
                HotkeyType.PinToScreenFromClipboard => AppIcons.Clipboard,
                HotkeyType.PinToScreenFromFile => AppIcons.FileImage,
                HotkeyType.PinToScreenCloseAll => AppIcons.Unpin,
                HotkeyType.ImageEditor => AppIcons.ImageEditor,
                HotkeyType.PhotoEditor => AppIcons.Layers,
                HotkeyType.PixelEditor => AppIcons.PixelEditor,
                HotkeyType.ImageBeautifier => AppIcons.ImageBeautifier,
                HotkeyType.ImageEffects => AppIcons.MagicWand,
                HotkeyType.ImageViewer => AppIcons.Eye,
                HotkeyType.BackgroundRemover => AppIcons.BackgroundRemover,
                HotkeyType.ImageComparer => AppIcons.ImageComparer,
                HotkeyType.IconConverter => AppIcons.IconConverter,
                HotkeyType.ImageCombiner => AppIcons.Combine,
                HotkeyType.ImageSplitter => AppIcons.Split,
                HotkeyType.ImageResizer => AppIcons.Resize,
                HotkeyType.ImageConverter => AppIcons.ImageConverter,
                HotkeyType.ImageWatermark => AppIcons.Stamp,
                HotkeyType.ImageThumbnailer => AppIcons.ImageThumbnailer,
                HotkeyType.VideoConverter => AppIcons.VideoConverter,
                HotkeyType.VideoTrimmer => AppIcons.Scissors,
                HotkeyType.AnimatedGifTrimmer => AppIcons.ScissorsFrame,
                HotkeyType.VideoThumbnailer => AppIcons.Clapperboard,
                HotkeyType.AnalyzeImage => AppIcons.Robot,
                HotkeyType.OCR => AppIcons.TextRecognition,
                HotkeyType.QRCode => AppIcons.QrCode,
                HotkeyType.QRCodeDecodeFromScreen => AppIcons.ScanEye,
                HotkeyType.QRCodeScanRegion => AppIcons.QrScan,
                HotkeyType.HashCheck => AppIcons.Hash,
                HotkeyType.Metadata => AppIcons.Tag,
                HotkeyType.StripMetadata => AppIcons.FileDelete,
                HotkeyType.IndexFolder => AppIcons.FolderTree,
                HotkeyType.ClipboardViewer => AppIcons.ClipboardViewer,
                HotkeyType.BorderlessWindow => AppIcons.BorderlessWindow,
                HotkeyType.ActiveWindowBorderless => AppIcons.BorderlessWindow,
                HotkeyType.ActiveWindowTopMost => AppIcons.Pin,
                HotkeyType.InspectWindow => AppIcons.InspectWindow,
                HotkeyType.NetworkMonitor => AppIcons.Activity,
                HotkeyType.MonitorTest => AppIcons.MonitorTest,

                // Other
                HotkeyType.DisableHotkeys => AppIcons.KeyboardOff,
                HotkeyType.OpenMainWindow => AppIcons.Window,
                HotkeyType.OpenScreenshotsFolder => AppIcons.ScreenshotsFolder,
                HotkeyType.OpenHistory => AppIcons.History,
                HotkeyType.OpenImageHistory => AppIcons.ImageHistory,
                HotkeyType.ToggleActionsToolbar => AppIcons.Toolbar,
                HotkeyType.ToggleTrayMenu => AppIcons.Menu,
                HotkeyType.ExitShareX => AppIcons.Exit,
                _ => AppIcons.Circle
            };
        }

        public static Screenshot GetScreenshot(TaskSettings taskSettings = null)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            Screenshot screenshot = new Screenshot()
            {
                CaptureCursor = taskSettings.CaptureSettings.ShowCursor,
                CaptureClientArea = taskSettings.CaptureSettings.CaptureClientArea,
                RemoveOutsideScreenArea = true,
                CaptureShadow = taskSettings.CaptureSettings.CaptureShadow,
                ShadowOffset = taskSettings.CaptureSettings.CaptureShadowOffset,
                AutoHideTaskbar = taskSettings.CaptureSettings.CaptureAutoHideTaskbar,
                HDRScreenshotColorCorrection = taskSettings.CaptureSettings.HDRScreenshotColorCorrection
            };

            return screenshot;
        }

        public static void ImportCustomUploader(string filePath)
        {
            if (ApplicationState.UploadersConfigOrNull != null)
            {
                try
                {
                    CustomUploaderItem cui = JsonHelpers.DeserializeFromFile<CustomUploaderItem>(filePath);

                    if (cui != null)
                    {
                        bool activate = false;

                        if (cui.DestinationType == CustomUploaderDestinationType.None)
                        {
                            MessageBoxResult result = MessageBox.Show(string.Format(Strings.TaskHelpers_AddCustomUploaderConfirmation, cui),
                                Strings.TaskHelpers_CustomUploaderConfirmationTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);

                            if (result == MessageBoxResult.No)
                            {
                                return;
                            }
                        }
                        else
                        {
                            List<string> destinations = new List<string>();
                            if (cui.DestinationType.HasFlag(CustomUploaderDestinationType.ImageUploader)) destinations.Add("images");
                            if (cui.DestinationType.HasFlag(CustomUploaderDestinationType.TextUploader)) destinations.Add("texts");
                            if (cui.DestinationType.HasFlag(CustomUploaderDestinationType.FileUploader)) destinations.Add("files");
                            if (cui.DestinationType.HasFlag(CustomUploaderDestinationType.URLShortener) ||
                                cui.DestinationType.HasFlag(CustomUploaderDestinationType.URLSharingService)) destinations.Add("urls");

                            string destinationsText = string.Join("/", destinations);

                            MessageBoxResult result = MessageBox.Show(string.Format(Strings.TaskHelpers_SetActiveCustomUploaderConfirmation, cui, destinationsText),
                                Strings.TaskHelpers_CustomUploaderConfirmationTitle, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);

                            if (result == MessageBoxResult.Yes)
                            {
                                activate = true;
                            }
                            else if (result == MessageBoxResult.Cancel)
                            {
                                return;
                            }
                        }

                        cui.CheckBackwardCompatibility();
                        ApplicationState.UploadersConfig.CustomUploadersList.Add(cui);

                        if (activate)
                        {
                            int index = ApplicationState.UploadersConfig.CustomUploadersList.Count - 1;

                            if (cui.DestinationType.HasFlag(CustomUploaderDestinationType.ImageUploader))
                            {
                                ApplicationState.UploadersConfig.CustomImageUploaderSelected = index;
                                ApplicationState.DefaultTaskSettings.ImageDestination = ImageDestination.CustomImageUploader;
                            }

                            if (cui.DestinationType.HasFlag(CustomUploaderDestinationType.TextUploader))
                            {
                                ApplicationState.UploadersConfig.CustomTextUploaderSelected = index;
                                ApplicationState.DefaultTaskSettings.TextDestination = TextDestination.CustomTextUploader;
                            }

                            if (cui.DestinationType.HasFlag(CustomUploaderDestinationType.FileUploader))
                            {
                                ApplicationState.UploadersConfig.CustomFileUploaderSelected = index;
                                ApplicationState.DefaultTaskSettings.FileDestination = FileDestination.CustomFileUploader;
                            }

                            if (cui.DestinationType.HasFlag(CustomUploaderDestinationType.URLShortener))
                            {
                                ApplicationState.UploadersConfig.CustomURLShortenerSelected = index;
                                ApplicationState.DefaultTaskSettings.URLShortenerDestination = UrlShortenerType.CustomURLShortener;
                            }

                            if (cui.DestinationType.HasFlag(CustomUploaderDestinationType.URLSharingService))
                            {
                                ApplicationState.UploadersConfig.CustomURLSharingServiceSelected = index;
                                ApplicationState.DefaultTaskSettings.URLSharingServiceDestination = URLSharingServices.CustomURLSharingService;
                            }

                            MainWindowIntegration.RefreshMenus();
                        }

                        CustomUploaderSettingsIntegration.Refresh(true);
                    }
                }
                catch (Exception e)
                {
                    DebugHelper.WriteException(e);
                    e.ShowError(false);
                }
            }
        }

        public static void ImportImageEffect(string filePath)
        {
            string configJson = null;

            try
            {
                configJson = ImageEffectPackager.ExtractPackage(filePath, AppPaths.ImageEffectsFolder);
            }
            catch (Exception ex)
            {
                ex.ShowError(false);
            }

            if (!string.IsNullOrEmpty(configJson))
            {
                OpenImageEffectsSingleton(ApplicationState.DefaultTaskSettings, configJson);

                if (!ApplicationState.DefaultTaskSettings.AfterCaptureJob.HasFlag(AfterCaptureTasks.AddImageEffects) &&
                    MessageBox.Show(Strings.WouldYouLikeToEnableImageEffects,
                    "ShareX", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == MessageBoxResult.Yes)
                {
                    ApplicationState.DefaultTaskSettings.AfterCaptureJob = ApplicationState.DefaultTaskSettings.AfterCaptureJob.Add(AfterCaptureTasks.AddImageEffects);
                    MainWindowIntegration.RefreshMenus();
                }
            }
        }

        public static async Task HandleNativeMessagingInput(string filePath, TaskSettings taskSettings = null)
        {
            if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                NativeMessagingInput nativeMessagingInput = null;

                try
                {
                    nativeMessagingInput = JsonHelpers.DeserializeFromFile<NativeMessagingInput>(filePath);
                }
                catch (Exception e)
                {
                    DebugHelper.WriteException(e);
                }
                finally
                {
                    File.Delete(filePath);
                }

                if (nativeMessagingInput != null)
                {
                    if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

                    PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);

                    switch (nativeMessagingInput.Action)
                    {
                        // TEMP: For backward compatibility
                        default:
                            if (!string.IsNullOrEmpty(nativeMessagingInput.URL))
                            {
                                UploadManager.DownloadAndUploadFile(nativeMessagingInput.URL, taskSettings);
                            }
                            else if (!string.IsNullOrEmpty(nativeMessagingInput.Text))
                            {
                                UploadManager.UploadText(nativeMessagingInput.Text, taskSettings);
                            }
                            break;
                        case NativeMessagingAction.UploadImage:
                            if (!string.IsNullOrEmpty(nativeMessagingInput.URL))
                            {
                                Bitmap bmp = WebHelpers.DataURLToImage(nativeMessagingInput.URL);

                                if (bmp == null && taskSettings.AdvancedSettings.ProcessImagesDuringExtensionUpload)
                                {
                                    try
                                    {
                                        bmp = await WebHelpers.DownloadImageAsync(nativeMessagingInput.URL);
                                    }
                                    catch
                                    {
                                    }
                                }

                                if (bmp != null)
                                {
                                    UploadManager.RunImageTask(bmp, taskSettings);
                                }
                                else
                                {
                                    UploadManager.DownloadAndUploadFile(nativeMessagingInput.URL, taskSettings);
                                }
                            }
                            break;
                        case NativeMessagingAction.UploadVideo:
                        case NativeMessagingAction.UploadAudio:
                            if (!string.IsNullOrEmpty(nativeMessagingInput.URL))
                            {
                                UploadManager.DownloadAndUploadFile(nativeMessagingInput.URL, taskSettings);
                            }
                            break;
                        case NativeMessagingAction.UploadText:
                            if (!string.IsNullOrEmpty(nativeMessagingInput.Text))
                            {
                                UploadManager.UploadText(nativeMessagingInput.Text, taskSettings);
                            }
                            break;
                        case NativeMessagingAction.ShortenURL:
                            if (!string.IsNullOrEmpty(nativeMessagingInput.URL))
                            {
                                UploadManager.ShortenURL(nativeMessagingInput.URL, taskSettings);
                            }
                            break;
                    }
                }
            }
        }

        public static void OpenActionsToolbar()
        {
            ActionsToolbarWindowIntegration.Show();
        }

        public static void ToggleActionsToolbar()
        {
            ActionsToolbarWindowIntegration.Toggle();
        }

        public static async Task DownloadDevBuild()
        {
            GitHubUpdateChecker updateChecker = new GitHubUpdateChecker("ShareX", "DevBuilds")
            {
                PackageSuffix = PlatformServices.Current.SystemInfo.UpdatePackageSuffix,
                IsDev = true,
                IsPortable = ShareXUpdateManager.OpensReleasePage
            };

            await updateChecker.CheckUpdateAsync();

            if (updateChecker.Status == UpdateStatus.UpdateAvailable)
            {
                await UpdateMessageWindow.StartAsync(updateChecker);
            }
            else if (updateChecker.Status == UpdateStatus.UpToDate)
            {
                MessageBox.Show(Strings.ShareXIsUpToDate, "ShareX", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static async Task DownloadAppVeyorBuild()
        {
            AppVeyorUpdateChecker updateChecker = new AppVeyorUpdateChecker()
            {
                IsDev = true,
                IsPortable = StartupOptions.Portable,
                Branch = "develop"
            };

            await updateChecker.CheckUpdateAsync();

            await UpdateMessageWindow.StartAsync(updateChecker);
        }

        public static Image GenerateQRCode(string text, int size)
        {
            if (CheckQRCodeContent(text))
            {
                try
                {
                    BarcodeWriterGeneric writer = new BarcodeWriterGeneric()
                    {
                        Format = BarcodeFormat.QR_CODE,
                        Options = new QrCodeEncodingOptions
                        {
                            Width = size,
                            Height = size,
                            CharacterSet = "UTF-8",
                            PureBarcode = true,
                            NoPadding = false,
                            Margin = 1
                        }
                    };

                    BitMatrix matrix = writer.Encode(text);
                    SKBitmap image = SkiaImageHelpers.CreateBitmap(matrix.Width, matrix.Height);
                    using SKCanvas canvas = new(image);
                    using SKPaint paint = new() { Color = SKColors.Black, IsAntialias = false };
                    canvas.Clear(SKColors.White);
                    for (int y = 0; y < matrix.Height; y++)
                        for (int x = 0; x < matrix.Width; x++)
                            if (matrix[x, y]) canvas.DrawRect(x, y, 1, 1, paint);
                    return image;
                }
                catch (Exception e)
                {
                    e.ShowError();
                }
            }

            return null;
        }

        public static string[] BarcodeScan(Bitmap bmp, bool scanQRCodeOnly = false)
        {
            try
            {
                BarcodeReaderGeneric barcodeReader = new BarcodeReaderGeneric()
                {
                    AutoRotate = true,
                    Options = new DecodingOptions
                    {
                        TryHarder = true,
                        TryInverted = true
                    }
                };

                if (scanQRCodeOnly)
                {
                    barcodeReader.Options.PossibleFormats = new List<BarcodeFormat>() { BarcodeFormat.QR_CODE };
                }

                using SKBitmap pixels = new(new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
                using (SKPixmap source = bmp.PeekPixels())
                    if (!source.ReadPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes)) return null;
                byte[] bytes = new byte[pixels.ByteCount];
                Marshal.Copy(pixels.GetPixels(), bytes, 0, bytes.Length);
                Result[] results = barcodeReader.DecodeMultiple(bytes, pixels.Width, pixels.Height, RGBLuminanceSource.BitmapFormat.BGRA32);

                if (results != null)
                {
                    return results.Where(x => x != null && !string.IsNullOrEmpty(x.Text)).Select(x => x.Text).ToArray();
                }
            }
            catch (Exception e)
            {
                e.ShowError();
            }

            return null;
        }

        public static bool CheckQRCodeContent(string content)
        {
            return !string.IsNullOrEmpty(content) && Encoding.UTF8.GetByteCount(content) <= 2952;
        }

        public static void ShowNotificationTip(string text, string title = "ShareX", int duration = -1)
        {
            if (duration < 0)
            {
                duration = (int)(ApplicationState.DefaultTaskSettings.GeneralSettings.ToastWindowDuration * 1000);
            }

            NotificationWindowConfig toastConfig = new NotificationWindowConfig()
            {
                Duration = duration,
                FadeDuration = (int)(ApplicationState.DefaultTaskSettings.GeneralSettings.ToastWindowFadeDuration * 1000),
                Placement = ApplicationState.DefaultTaskSettings.GeneralSettings.ToastWindowPlacement,
                Monitor = ApplicationState.DefaultTaskSettings.GeneralSettings.ToastWindowMonitor,
                MonitorDeviceName = ApplicationState.DefaultTaskSettings.GeneralSettings.ToastWindowMonitorDeviceName,
                Size = ApplicationState.DefaultTaskSettings.GeneralSettings.ToastWindowSize,
                ActionButtonSize = ApplicationState.DefaultTaskSettings.GeneralSettings.ToastWindowButtonSize,
                ActionButtons = NotificationActionButton.CloneButtons(ApplicationState.DefaultTaskSettings.GeneralSettings.ToastWindowButtons),
                Title = title,
                Text = text
            };

            NotificationWindow.Show(toastConfig);
        }

        public static void ToggleTrayMenu()
        {
            MainWindowIntegration.ShowTrayMenu();
        }

        public static bool IsUploadAllowed()
        {
            if (SystemOptions.DisableUpload)
            {
                MessageBox.Show(Strings.YourSystemAdminDisabledTheUploadFeature, "ShareX", MessageBoxButtons.OK, MessageBoxIcon.Information);

                return false;
            }

            if (ApplicationState.Settings.DisableUpload)
            {
                MessageBox.Show(Strings.ThisFeatureWillNotWorkWhenDisableUploadOptionIsEnabled, "ShareX", MessageBoxButtons.OK, MessageBoxIcon.Information);

                return false;
            }

            return true;
        }
    }
}
