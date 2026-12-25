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

using ShareX.Platform.Diagnostics;
using ShareX.Platform.Linux.DBus;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Tmds.DBus.Protocol;

namespace ShareX.Platform.Linux;

/// <summary>xdg-open for URLs and files, and org.freedesktop.FileManager1 to select a file in Nautilus, Dolphin, Nemo or Thunar.</summary>
public sealed class LinuxShellService : IShellService
{
    private readonly ICommandRunner runner;

    public LinuxShellService(ICommandRunner runner)
    {
        this.runner = runner;
    }

    public bool OpenUrl(string url) => Open(url);

    public bool OpenPath(string path) => Open(path);

    // Desktop icons belong to the file manager or desktop shell here, which offers no common switch.
    public FeatureSupport DesktopIconsSupport { get; } = FeatureSupport.NotSupported("Hiding desktop icons during capture is only available on Windows.");

    public bool? AreDesktopIconsVisible() => null;

    public bool SetDesktopIconsVisible(bool visible) => false;

    public string? FindProgram(string executableName) => ShareX.Platform.Diagnostics.CommandRunner.FindOnPath(executableName);

    public string? GetMimeType(string extension) => MimeDatabase.Default.GetMimeType(extension);

    public bool RevealInFileManager(string path)
    {
        if (DBusSession.IsAvailable)
        {
            try
            {
                Task<bool> task = Task.Run(() => ShowItemsAsync(path));

                if (task.Wait(TimeSpan.FromSeconds(3)) && task.Result)
                {
                    return true;
                }
            }
            catch (AggregateException e) when (e.InnerException != null && DBusSession.IsExpectedFailure(e.InnerException))
            {
            }
        }

        // Without FileManager1 the best we can do is open the folder.
        string? folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        return folder != null && Open(folder);
    }

    private static async Task<bool> ShowItemsAsync(string path)
    {
        DBusConnection bus = await DBusSession.GetConnectionAsync().ConfigureAwait(false);
        string uri = new Uri(Path.GetFullPath(path)).AbsoluteUri;

        MessageBuffer call = DBusSession.CreateMethodCall(bus, "org.freedesktop.FileManager1", "/org/freedesktop/FileManager1",
            "org.freedesktop.FileManager1", "ShowItems", "ass",
            (ref MessageWriter writer) =>
            {
                writer.WriteArray(new[] { uri });
                writer.WriteString("");
            });

        await bus.CallMethodAsync(call).ConfigureAwait(false);
        return true;
    }

    private static readonly TimeSpan OpenGracePeriod = TimeSpan.FromMilliseconds(1500);

    private bool Open(string target)
    {
        // gio works inside Flatpak through the OpenURI portal, xdg-open covers everything else.
        foreach ((string command, string[] prefix) in new[] { ("xdg-open", Array.Empty<string>()), ("gio", new[] { "open" }) })
        {
            if (runner.Exists(command) && TryOpenDetached(command, [.. prefix, target], OpenGracePeriod))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Starts an opener without killing it on timeout: on tiling compositors xdg-open often runs the target application in the
    /// foreground until it closes. Staying alive past <paramref name="gracePeriod"/> counts as a successful launch.
    /// </summary>
    internal static bool TryOpenDetached(string command, IReadOnlyList<string> arguments, TimeSpan gracePeriod)
    {
        ProcessStartInfo startInfo = new ProcessStartInfo(command)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using Process? process = Process.Start(startInfo);
            if (process == null)
            {
                return false;
            }

            process.StandardInput.Close();

            if (!process.WaitForExit((int)Math.Clamp(gracePeriod.TotalMilliseconds, 0, int.MaxValue)))
            {
                return true;
            }

            return process.ExitCode == 0;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
