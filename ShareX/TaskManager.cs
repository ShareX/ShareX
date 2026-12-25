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
using ShareX.HistoryLib;
using ShareX.Localization;
using ShareX.UploadersLib;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using Bitmap = SkiaSharp.SKBitmap;

namespace ShareX
{
    public static class TaskManager
    {
        public static event Action<WorkerTask> TaskAdded;
        public static event Action<WorkerTask> TaskRemoved;
        public static event Action<WorkerTask> TaskChanged;
        public static event Action<WorkerTask, Bitmap> TaskImageReady;
        public static event Action TaskCollectionChanged;

        public static List<WorkerTask> Tasks { get; } = new List<WorkerTask>();
        public static RecentTaskManager RecentManager { get; } = new RecentTaskManager();
        public static bool IsBusy => Tasks.Count > 0 && Tasks.Any(task => task.IsBusy);

        private static int lastIconStatus = -1;

        public static void Start(WorkerTask task)
        {
            if (task != null)
            {
                Tasks.Add(task);

                if (task.Status != TaskStatus.History)
                {
                    task.StatusChanged += Task_StatusChanged;
                    task.ImageReady += Task_ImageReady;
                    task.UploadStarted += Task_UploadStarted;
                    task.UploadProgressChanged += Task_UploadProgressChanged;
                    task.UploadCompleted += Task_UploadCompleted;
                    task.TaskCompleted += Task_TaskCompleted;
                    task.UploadersConfigWindowRequested += Task_UploadersConfigWindowRequested;
                }

                TaskAdded?.Invoke(task);
                TaskCollectionChanged?.Invoke();

                if (task.Status != TaskStatus.History)
                {
                    StartTasks();
                }
            }
        }

        public static void Remove(WorkerTask task)
        {
            if (task != null)
            {
                task.Stop();
                Tasks.Remove(task);

                TaskRemoved?.Invoke(task);
                TaskCollectionChanged?.Invoke();

                task.Dispose();
            }
        }

        public static void TrimTaskList()
        {
            if (!ApplicationState.Settings.TaskListLimitEnabled)
            {
                return;
            }

            WorkerTask[] finished = Tasks.Where(x => x.Status is TaskStatus.Completed or TaskStatus.Stopped or TaskStatus.History).ToArray();
            int removeCount = finished.Length - Math.Max(0, ApplicationState.Settings.TaskListLimit);

            foreach (WorkerTask task in finished.Take(removeCount))
            {
                Remove(task);
            }
        }

        private static void StartTasks()
        {
            int workingTasksCount = Tasks.Count(x => x.IsWorking);
            WorkerTask[] inQueueTasks = Tasks.Where(x => x.Status == TaskStatus.InQueue).ToArray();

            if (inQueueTasks.Length > 0)
            {
                int len;

                if (ApplicationState.Settings.UploadLimit == 0)
                {
                    len = inQueueTasks.Length;
                }
                else
                {
                    len = (ApplicationState.Settings.UploadLimit - workingTasksCount).Clamp(0, inQueueTasks.Length);
                }

                for (int i = 0; i < len; i++)
                {
                    inQueueTasks[i].Start();
                }
            }
        }

        public static void StopAllTasks()
        {
            foreach (WorkerTask task in Tasks.ToArray())
            {
                if (task != null) task.Stop();
            }
        }

        private static void Task_StatusChanged(WorkerTask task)
        {
            DebugHelper.WriteLine("Task status: " + task.Status);

            UpdateProgressUI();
            TaskChanged?.Invoke(task);
        }

        private static void Task_ImageReady(WorkerTask task, Bitmap image)
        {
            TaskChanged?.Invoke(task);
            TaskImageReady?.Invoke(task, image);
        }

        private static void Task_UploadStarted(WorkerTask task)
        {
            TaskInfo info = task.Info;

            string status = string.Format("Upload started. File name: {0}", info.FileName);
            if (!string.IsNullOrEmpty(info.FilePath)) status += ", File path: " + info.FilePath;
            DebugHelper.WriteLine(status);

            TaskChanged?.Invoke(task);
        }

        private static void Task_UploadProgressChanged(WorkerTask task)
        {
            if (task.Status == TaskStatus.Working)
            {
                UpdateProgressUI();
                TaskChanged?.Invoke(task);
            }
        }

        private static void Task_UploadCompleted(WorkerTask task)
        {
            TaskInfo info = task.Info;

            if (info != null && info.Result != null && !info.Result.IsError)
            {
                string url = info.Result.ToString();

                if (!string.IsNullOrEmpty(url))
                {
                    string text = string.Format(Strings.TaskManager_UploadCompletedURL, url);

                    if (info.UploadDuration != null)
                    {
                        text += $", Duration: {info.UploadDuration.ElapsedMilliseconds} ms";
                    }

                    DebugHelper.WriteLine(text);
                }
            }

            TaskChanged?.Invoke(task);
        }

        private static void Task_TaskCompleted(WorkerTask task)
        {
            try
            {
                if (task != null)
                {
                    task.KeepImage = false;

                    if (task.RequestSettingUpdate)
                    {
                        MainWindowIntegration.RefreshMenus();
                    }

                    TaskInfo info = task.Info;

                    if (info != null && info.Result != null)
                    {
                        string result = info.ToString();

                        if (!string.IsNullOrEmpty(result))
                        {
                            if (ApplicationState.Settings.HistorySaveTasks && (!ApplicationState.Settings.HistoryCheckURL ||
                                !string.IsNullOrEmpty(info.Result.URL) || !string.IsNullOrEmpty(info.Result.ShortenedURL)))
                            {
                                HistoryItem historyItem = info.GetHistoryItem();
                                AppendHistoryItemAsync(historyItem, info.HistoryOCRTask);
                            }

                            RecentManager.Add(task);
                        }

                        if (task.Status == TaskStatus.Stopped)
                        {
                            DebugHelper.WriteLine($"Task stopped. File name: {info.FileName}");
                        }
                        else if (task.Status == TaskStatus.Failed)
                        {
                            string errors = info.Result.Errors.ToString();

                            DebugHelper.WriteLine($"Task failed. File name: {info.FileName}, Errors:\r\n{errors}");

                            TaskHelpers.PlayNotificationSoundAsync(NotificationSound.Error, info.TaskSettings);

                            if (info.Result.Errors.Count > 0)
                            {
                                UploaderErrorInfo error = info.Result.Errors.Errors[0];

                                string title = error.Title;

                                if (string.IsNullOrEmpty(title))
                                {
                                    title = Strings.TaskManager_task_UploadCompleted_Error;
                                }

                                if (info.TaskSettings.GeneralSettings.ShowToastNotificationAfterTaskCompleted && !string.IsNullOrEmpty(error.Text) &&
                                    (!info.TaskSettings.GeneralSettings.DisableNotificationsOnFullscreen || !CaptureHelpers.IsActiveWindowFullscreen()))
                                {
                                    TaskHelpers.ShowNotificationTip(error.Text, "ShareX - " + title, 5000);
                                }
                            }
                        }
                        else
                        {
                            DebugHelper.WriteLine($"Task completed. File name: {info.FileName}, Duration: {(long)info.TaskDuration.TotalMilliseconds} ms");

                            bool hasResult = !string.IsNullOrEmpty(result);

                            // An image that was neither saved nor uploaded, such as one only copied to the clipboard,
                            // has no URL or file path but still gets a toast showing the image.
                            if (!task.StopRequested && info.Job != TaskJob.ShareURL && (hasResult || task.Image != null))
                            {
                                if (hasResult)
                                {
                                    TaskHelpers.PlayNotificationSoundAsync(NotificationSound.TaskCompleted, info.TaskSettings);

                                    if (!string.IsNullOrEmpty(info.TaskSettings.AdvancedSettings.BalloonTipContentFormat))
                                    {
                                        result = new UploadInfoParser().Parse(info, info.TaskSettings.AdvancedSettings.BalloonTipContentFormat);
                                    }
                                }

                                if (info.TaskSettings.GeneralSettings.ShowToastNotificationAfterTaskCompleted &&
                                    (!string.IsNullOrEmpty(result) || task.Image != null) &&
                                    (!info.TaskSettings.GeneralSettings.DisableNotificationsOnFullscreen || !CaptureHelpers.IsActiveWindowFullscreen()))
                                {
                                    task.KeepImage = true;

                                    NotificationWindowConfig toastConfig = new NotificationWindowConfig()
                                    {
                                        Duration = (int)(info.TaskSettings.GeneralSettings.ToastWindowDuration * 1000),
                                        FadeDuration = (int)(info.TaskSettings.GeneralSettings.ToastWindowFadeDuration * 1000),
                                        Placement = info.TaskSettings.GeneralSettings.ToastWindowPlacement,
                                        Monitor = info.TaskSettings.GeneralSettings.ToastWindowMonitor,
                                        MonitorDeviceName = info.TaskSettings.GeneralSettings.ToastWindowMonitorDeviceName,
                                        Size = info.TaskSettings.GeneralSettings.ToastWindowSize,
                                        LeftClickAction = info.TaskSettings.GeneralSettings.ToastWindowLeftClickAction,
                                        RightClickAction = info.TaskSettings.GeneralSettings.ToastWindowRightClickAction,
                                        MiddleClickAction = info.TaskSettings.GeneralSettings.ToastWindowMiddleClickAction,
                                        ActionButtonSize = info.TaskSettings.GeneralSettings.ToastWindowButtonSize,
                                        ActionButtons = NotificationActionButton.CloneButtons(info.TaskSettings.GeneralSettings.ToastWindowButtons),
                                        FilePath = info.FilePath,
                                        Image = task.Image,
                                        Title = "ShareX - " + Strings.TaskManager_task_UploadCompleted_ShareX___Task_completed,
                                        Text = result,
                                        URL = info.Result.ToString()
                                    };

                                    NotificationWindow.Show(toastConfig);

                                    if (info.TaskSettings.AfterUploadJob.HasFlag(AfterUploadTasks.ShowAfterUploadWindow) && info.IsUploadJob)
                                    {
                                        AfterUploadWindowIntegration.Show(info);
                                    }
                                }
                            }
                        }

                    }
                }
            }
            finally
            {
                TaskChanged?.Invoke(task);

                TrimTaskList();

                if (!IsBusy && StartupOptions.AutoClose)
                {
                    ApplicationLifecycle.Exit();
                }
                else
                {
                    StartTasks();
                    UpdateProgressUI();

                    if (ApplicationState.Settings.SaveSettingsAfterTaskCompleted && !IsBusy)
                    {
                        SettingManager.SaveAllSettingsAsync();
                    }
                }
            }
        }

        private static void Task_UploadersConfigWindowRequested(IUploaderService uploaderService)
        {
            TaskHelpers.OpenUploadersConfigWindow(uploaderService);
        }

        public static void UpdateProgressUI()
        {
            bool isTasksWorking = false;
            double averageProgress = 0;

            IEnumerable<WorkerTask> workingTasks = Tasks.Where(x => x != null && x.Status == TaskStatus.Working && x.Info != null);

            if (workingTasks.Count() > 0)
            {
                isTasksWorking = true;

                workingTasks = workingTasks.Where(x => x.Info.Progress != null);

                if (workingTasks.Count() > 0)
                {
                    averageProgress = workingTasks.Average(x => x.Info.Progress.Percentage);
                }
            }

            if (isTasksWorking)
            {
                string title = string.Format("{0} - {1:0.0}%", ApplicationInfo.Title, averageProgress);
                MainWindowIntegration.SetTitle(title);
                UpdateTrayIcon((int)averageProgress);
                TaskbarManager.SetProgressValue((int)averageProgress);
            }
            else
            {
                MainWindowIntegration.SetTitle(ApplicationInfo.Title);
                UpdateTrayIcon();
                TaskbarManager.SetProgressState(TaskbarProgressBarStatus.NoProgress);
            }
        }

        public static void UpdateTrayIcon(int progress = -1)
        {
            if (ApplicationState.Settings.TrayIconProgressEnabled && ApplicationState.Settings.ShowTray && lastIconStatus != progress)
            {
                byte[] icon;

                if (progress >= 0)
                {
                    try
                    {
                        icon = Helpers.GetProgressIconBytes(progress, Color.FromArgb(16, 116, 193));
                    }
                    catch (Exception e)
                    {
                        DebugHelper.WriteException(e);
                        progress = -1;
                        if (lastIconStatus == progress) return;
                        icon = ShareXResources.IconBytes;
                    }
                }
                else
                {
                    icon = ShareXResources.IconBytes;
                }

                MainWindowIntegration.SetTrayIcon(icon);

                lastIconStatus = progress;
            }
        }

        public static void AddTestTasks(int count)
        {
            for (int i = 0; i < count; i++)
            {
                WorkerTask task = WorkerTask.CreateHistoryTask(new RecentTask()
                {
                    FilePath = @"..\..\..\ShareX.HelpersLib\Resources\ShareX_Logo.png"
                });

                Start(task);
            }
        }

        public static async Task TestTrayIcon()
        {
            for (int i = 0; i <= 100; i++)
            {
                UpdateTrayIcon(i);

                await Task.Delay(50);
            }
        }

        /// <summary>Queued on the history manager, which finishes queued writes before the history is closed at exit.</summary>
        private static void AppendHistoryItemAsync(HistoryItem historyItem, Task<string> ocrTask = null)
        {
            if (ocrTask == null)
            {
                ApplicationState.HistoryManager?.AppendHistoryItemInBackground(historyItem);
                return;
            }

            _ = AttachHistoryTextAsync(historyItem, ocrTask);
        }

        private static async Task AttachHistoryTextAsync(HistoryItem historyItem, Task<string> ocrTask)
        {
            try
            {
                string text = await ocrTask;

                if (!string.IsNullOrWhiteSpace(text))
                {
                    historyItem.Tags ??= new Dictionary<string, string>();
                    historyItem.Tags["OCR"] = text;
                }
            }
            catch (Exception e)
            {
                // The item is still added without its text, e.g. when the OCR models are missing.
                DebugHelper.WriteException(e, "OCR for history failed.");
            }

            ApplicationState.HistoryManager?.AppendHistoryItemInBackground(historyItem);
        }

        public static void AddRecentTasksToMainWindow()
        {
            if (Tasks.Count == 0)
            {
                foreach (RecentTask recentTask in RecentManager.Tasks)
                {
                    WorkerTask task = WorkerTask.CreateHistoryTask(recentTask);
                    Start(task);
                }

                TrimTaskList();
            }
        }
    }
}
