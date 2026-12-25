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

using ShareX.HelpersLib;
using ShareX.Localization;
using ShareX.Platform;
using System;
using System.Drawing;
using System.Threading.Tasks;
using MessageBox = ShareX.AvaloniaUI.MessageBox;
using MessageBoxButtons = ShareX.AvaloniaUI.MessageBoxButtons;
using MessageBoxIcon = ShareX.AvaloniaUI.MessageBoxIcon;

namespace ShareX
{
    public abstract class CaptureBase
    {
        public bool AllowAutoHideForm { get; set; } = true;
        public bool AllowAnnotation { get; set; } = true;

        public void Capture(bool autoHideForm)
        {
            Capture(null, autoHideForm);
        }

        public void Capture(TaskSettings taskSettings = null, bool autoHideForm = false)
        {
            if (taskSettings == null) taskSettings = TaskSettings.GetDefaultTaskSettings();

            _ = CaptureAsync(taskSettings, autoHideForm);
        }

        /// <summary>
        /// Takes the capture. Awaited on the UI thread: a portal screenshot (GNOME, KDE) answers over D-Bus while the dialog or the
        /// tray keeps running, so blocking the UI thread here deadlocks (R46).
        /// </summary>
        protected abstract Task<TaskMetadata> ExecuteAsync(TaskSettings taskSettings);

        private async Task CaptureAsync(TaskSettings taskSettings, bool autoHideForm)
        {
            try
            {
                if (taskSettings.CaptureSettings.ScreenshotDelay > 0)
                {
                    int delay = (int)(taskSettings.CaptureSettings.ScreenshotDelay * 1000);

                    if (taskSettings.UseDefaultCaptureSettings && ApplicationState.Settings.ScreenshotDelayJustOnce)
                    {
                        MainWindowIntegration.SetScreenshotDelay(0);
                    }

                    await Task.Delay(delay);
                }

                await CaptureInternalAsync(taskSettings, autoHideForm);
            }
            catch (Exception ex)
            {
                DebugHelper.WriteException(ex);
            }
        }

        private async Task CaptureInternalAsync(TaskSettings taskSettings, bool autoHideForm)
        {
            bool wait = false;
            bool showDesktopIcons = false;
            bool showMainForm = false;

            if (taskSettings.GeneralSettings.ToastWindowAutoHide)
            {
                await NotificationWindow.CloseActiveWindowAsync();
            }

            IShellService shell = PlatformServices.Current.Shell;

            // A setting saved on Windows is kept but ignored where the desktop cannot hide its icons.
            if (taskSettings.CaptureSettings.CaptureAutoHideDesktopIcons && shell.DesktopIconsSupport.IsSupported &&
                !CaptureHelpers.IsActiveWindowFullscreen() && shell.AreDesktopIconsVisible() == true)
            {
                shell.SetDesktopIconsVisible(false);
                showDesktopIcons = true;
                wait = true;
            }

            if (autoHideForm && AllowAutoHideForm)
            {
                MainWindowIntegration.Hide(temporary: true);
                showMainForm = true;
                wait = true;
            }

            if (wait)
            {
                await Task.Delay(250);
            }

            TaskMetadata metadata = null;

            try
            {
                AllowAnnotation = true;
                metadata = await ExecuteAsync(taskSettings);
            }
            catch (OperationCanceledException ex)
            {
                // The user cancelled, for example in the desktop's own screenshot dialog.
                DebugHelper.WriteException(ex);
            }
            catch (Exception ex)
            {
                DebugHelper.WriteException(ex);
                // Say why nothing happened: the desktop refused the screenshot, or its screenshot service did not answer.
                MessageBox.Show(ex.Message, "ShareX - " + Strings.ScreenCaptureFailed, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (showDesktopIcons)
                {
                    shell.SetDesktopIconsVisible(true);
                }

                if (showMainForm)
                {
                    MainWindowIntegration.Activate();
                }

                AfterCapture(metadata, taskSettings);
            }
        }

        private void AfterCapture(TaskMetadata metadata, TaskSettings taskSettings)
        {
            if (metadata != null && metadata.Image != null)
            {
                TaskHelpers.PlayNotificationSoundAsync(NotificationSound.Capture, taskSettings);

                if (taskSettings.AfterCaptureJob.HasFlag(AfterCaptureTasks.AnnotateImage) && !AllowAnnotation)
                {
                    taskSettings.AfterCaptureJob = taskSettings.AfterCaptureJob.Remove(AfterCaptureTasks.AnnotateImage);
                }

                if (taskSettings.ImageSettings.ImageEffectOnlyRegionCapture &&
                    GetType() != typeof(CaptureRegion) && GetType() != typeof(CaptureLastRegion) &&
                    GetType() != typeof(CaptureRegionTransparent))
                {
                    taskSettings.AfterCaptureJob = taskSettings.AfterCaptureJob.Remove(AfterCaptureTasks.AddImageEffects);
                }

                UploadManager.RunImageTask(metadata, taskSettings);
            }
        }

        protected TaskMetadata CreateMetadata()
        {
            return CreateMetadata(Rectangle.Empty, null);
        }

        protected TaskMetadata CreateMetadata(Rectangle insideRect)
        {
            return CreateMetadata(insideRect, "explorer");
        }

        protected TaskMetadata CreateMetadata(Rectangle insideRect, string ignoreProcess)
        {
            TaskMetadata metadata = new TaskMetadata();

            WindowDetails window = CaptureHelpers.GetActiveWindowDetails();

            if (window != null && (ignoreProcess == null || !string.Equals(window.ProcessName, ignoreProcess, StringComparison.OrdinalIgnoreCase)) &&
                (insideRect.IsEmpty || new Rectangle(window.Bounds.X, window.Bounds.Y, window.Bounds.Width, window.Bounds.Height).Contains(insideRect)))
            {
                metadata.UpdateInfo(window);
            }

            return metadata;
        }
    }
}
