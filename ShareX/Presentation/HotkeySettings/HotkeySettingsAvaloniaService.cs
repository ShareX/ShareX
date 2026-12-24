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
using ShareX.HelpersLib;
using ShareX.Platform;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ShareX;

internal sealed class HotkeySettingsAvaloniaService : IHotkeySettingsService
{
    private readonly HotkeyManager _manager;
    private readonly Action _closed;
    private readonly IReadOnlyList<HotkeyTaskOption> _taskOptions;
    private bool _disposed;

    public event EventHandler StateChanged;

    public bool AreHotkeysDisabled => InvokeOnMainThread(() => ApplicationState.Settings.DisableHotkeys);
    public FeatureSupport HotkeySupport => PlatformServices.Current.Hotkeys.Support;

    public HotkeySettingsAvaloniaService(HotkeyManager manager, Action closed)
    {
        _manager = manager;
        _closed = closed;
        _taskOptions = Helpers.GetEnums<HotkeyType>()
            .Select(value => new EnumInfo(value))
            .Select(info => new HotkeyTaskOption(
                Convert.ToInt32(info.Value),
                info.Description,
                info.Category ?? string.Empty,
                TaskHelpers.FindMenuIcon((HotkeyType)info.Value)))
            .ToArray();

        InvokeOnMainThread(() =>
        {
            _manager.HotkeysToggledTrigger += OnHotkeysToggled;
            _manager.RegisterFailedHotkeys();
        });
    }

    public IReadOnlyList<HotkeySettingsItem> GetItems()
    {
        HotkeySettings[] settings = InvokeOnMainThread(() => _manager.Hotkeys.ToArray());
        return settings.Select(CreateItem).ToArray();
    }

    public HotkeySettingsItem Add()
    {
        HotkeySettings settings = InvokeOnMainThread(() =>
        {
            HotkeySettings newSettings = new()
            {
                TaskSettings = TaskSettings.GetDefaultTaskSettings()
            };
            _manager.Hotkeys.Add(newSettings);
            return newSettings;
        });

        return CreateItem(settings);
    }

    public HotkeySettingsItem Duplicate(HotkeySettingsItem item)
    {
        HotkeySettings source = GetSettings(item);
        HotkeySettings duplicate = InvokeOnMainThread(() =>
        {
            HotkeySettings newSettings = new()
            {
                TaskSettings = source.TaskSettings.Copy()
            };
            newSettings.TaskSettings.WatchFolderEnabled = false;
            newSettings.TaskSettings.WatchFolderList = [];
            _manager.Hotkeys.Add(newSettings);
            return newSettings;
        });

        return CreateItem(duplicate);
    }

    public void Remove(HotkeySettingsItem item)
    {
        HotkeySettings settings = GetSettings(item);
        InvokeOnMainThread(() => _manager.UnregisterHotkey(settings));
    }

    public void Move(HotkeySettingsItem item, int offset)
    {
        HotkeySettings settings = GetSettings(item);
        InvokeOnMainThread(() =>
        {
            int oldIndex = _manager.Hotkeys.IndexOf(settings);
            if (oldIndex < 0 || _manager.Hotkeys.Count < 2)
            {
                return;
            }

            int newIndex = (oldIndex + offset + _manager.Hotkeys.Count) % _manager.Hotkeys.Count;
            _manager.Hotkeys.RemoveAt(oldIndex);
            _manager.Hotkeys.Insert(newIndex, settings);
        });
    }

    public void SetTask(HotkeySettingsItem item, int taskValue)
    {
        HotkeySettings settings = GetSettings(item);
        InvokeOnMainThread(() =>
        {
            HotkeyType newJob = (HotkeyType)taskValue;
            if (settings.TaskSettings.Job == newJob)
            {
                return;
            }

            settings.TaskSettings.Job = newJob;
            if (settings.HotkeyInfo.IsValidHotkey || settings.HotkeyInfo.Status == HotkeyStatus.Registered)
            {
                RegisterAndRetry(settings);
            }
        });
    }

    public void EditTask(HotkeySettingsItem item)
    {
        HotkeySettings settings = GetSettings(item);
        InvokeOnMainThread(() =>
        {
            TaskSettingsIntegration.Show(settings.TaskSettings, false, () =>
            {
                StateChanged?.Invoke(this, EventArgs.Empty);
                SettingManager.SaveHotkeysConfigAsync();
            });
        });
    }

    public bool SetHotkey(HotkeySettingsItem item, HotkeyGesture gesture, bool finalize)
    {
        HotkeySettings settings = GetSettings(item);
        return InvokeOnMainThread(() =>
        {
            settings.HotkeyInfo.Hotkey = ConvertGesture(gesture);
            settings.HotkeyInfo.Win = gesture.Win;

            if (finalize && settings.HotkeyInfo.IsOnlyModifiers)
            {
                settings.HotkeyInfo.Hotkey = InputKey.None;
                settings.HotkeyInfo.Win = false;
            }

            RegisterAndRetry(settings);
            return settings.HotkeyInfo.IsValidHotkey;
        });
    }

    public void FinalizeHotkey(HotkeySettingsItem item)
    {
        HotkeySettings settings = GetSettings(item);
        InvokeOnMainThread(() =>
        {
            if (settings.HotkeyInfo.IsOnlyModifiers)
            {
                settings.HotkeyInfo.Hotkey = InputKey.None;
                settings.HotkeyInfo.Win = false;
                RegisterAndRetry(settings);
                return;
            }

            if (settings.HotkeyInfo.IsValidHotkey && settings.TaskSettings.Job != HotkeyType.None && settings.HotkeyInfo.Status == HotkeyStatus.Registered)
            {
                return;
            }

            RegisterAndRetry(settings);
        });
    }

    public void SetCaptureMode(bool isCapturing)
    {
        InvokeOnMainThread(() => _manager.IgnoreHotkeys = isCapturing);
    }

    public void Refresh(HotkeySettingsItem item)
    {
        HotkeySettings settings = GetSettings(item);
        HotkeyItemSnapshot snapshot = InvokeOnMainThread(() => new HotkeyItemSnapshot(
            Convert.ToInt32(settings.TaskSettings.Job),
            settings.HotkeyInfo.ToString(),
            settings.HotkeyInfo.Status switch
            {
                HotkeyStatus.Registered => HotkeyRegistrationState.Registered,
                HotkeyStatus.Failed => HotkeyRegistrationState.Failed,
                _ => HotkeyRegistrationState.NotConfigured
            },
            !settings.TaskSettings.IsUsingDefaultSettings));

        item.SelectedTask = _taskOptions.FirstOrDefault(x => x.Value == snapshot.TaskValue);
        item.HotkeyText = snapshot.HotkeyText;
        item.RegistrationState = snapshot.State;
        item.IsCustomized = snapshot.IsCustomized;
    }

    public void Reset()
    {
        InvokeOnMainThread(_manager.ResetHotkeys);
    }

    public void EnableHotkeys()
    {
        InvokeOnMainThread(() =>
        {
            if (HotkeySupport.IsSupported)
            {
                TaskHelpers.ToggleHotkeys(false);
            }
        });
    }

    private HotkeySettingsItem CreateItem(HotkeySettings settings)
    {
        HotkeySettingsItem item = new(settings, _taskOptions);
        Refresh(item);
        return item;
    }

    private void RegisterAndRetry(HotkeySettings settings)
    {
        _manager.RegisterHotkey(settings);
        _manager.RegisterFailedHotkeys();
    }

    private static HotkeySettings GetSettings(HotkeySettingsItem item)
    {
        return (HotkeySettings)item.Source;
    }

    private static InputKey ConvertGesture(HotkeyGesture gesture)
    {
        InputKey key = gesture.KeyName switch
        {
            nameof(Avalonia.Input.Key.LeftCtrl) => InputKey.ControlKey,
            nameof(Avalonia.Input.Key.RightCtrl) => InputKey.ControlKey,
            nameof(Avalonia.Input.Key.LeftShift) => InputKey.ShiftKey,
            nameof(Avalonia.Input.Key.RightShift) => InputKey.ShiftKey,
            nameof(Avalonia.Input.Key.LeftAlt) => InputKey.Menu,
            nameof(Avalonia.Input.Key.RightAlt) => InputKey.Menu,
            nameof(Avalonia.Input.Key.Enter) => InputKey.Enter,
            nameof(Avalonia.Input.Key.CapsLock) => InputKey.CapsLock,
            nameof(Avalonia.Input.Key.PageUp) => InputKey.PageUp,
            nameof(Avalonia.Input.Key.PageDown) => InputKey.PageDown,
            nameof(Avalonia.Input.Key.PrintScreen) => InputKey.PrintScreen,
            // Avalonia reports the Print Screen key as Print on X11 and XWayland.
            nameof(Avalonia.Input.Key.Print) => InputKey.PrintScreen,
            _ when Enum.TryParse(gesture.KeyName, true, out InputKey parsed) => parsed,
            _ => InputKey.None
        };

        if (gesture.Control)
        {
            key |= InputKey.Control;
        }
        if (gesture.Shift)
        {
            key |= InputKey.Shift;
        }
        if (gesture.Alt)
        {
            key |= InputKey.Alt;
        }

        return key;
    }

    private void OnHotkeysToggled(bool hotkeysDisabled)
    {
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void InvokeOnMainThread(Action action)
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

    private T InvokeOnMainThread<T>(Func<T> action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            return action();
        }

        return Dispatcher.UIThread.Invoke(action);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        InvokeOnMainThread(() =>
        {
            _manager.IgnoreHotkeys = false;
            _manager.HotkeysToggledTrigger -= OnHotkeysToggled;
            _closed();
        });
    }

    private sealed record HotkeyItemSnapshot(
        int TaskValue,
        string HotkeyText,
        HotkeyRegistrationState State,
        bool IsCustomized);
}
