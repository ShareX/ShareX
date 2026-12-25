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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ShareX.Platform.Linux;

/// <summary>Resolves folders with the XDG Base Directory specification and xdg-user-dirs.</summary>
public sealed class XdgPathService : IPathService
{
    private readonly Func<string, string?> getEnvironmentVariable;
    private readonly Func<string, string?> readFile;
    private readonly Func<string, bool> fileExists;
    private readonly Action<string, string> writeFile;
    private const string EarlierFolderNote = "earlier-folder";
    private readonly string home;

    public XdgPathService()
        : this(Environment.GetEnvironmentVariable, ReadFileOrNull, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
    {
    }

    public XdgPathService(Func<string, string?> getEnvironmentVariable, Func<string, string?> readFile, string home,
        Func<string, bool>? fileExists = null, Action<string, string>? writeFile = null)
    {
        this.writeFile = writeFile ?? TryWriteFile;
        this.fileExists = fileExists ?? File.Exists;
        this.getEnvironmentVariable = getEnvironmentVariable;
        this.readFile = readFile;
        this.home = string.IsNullOrEmpty(home) ? getEnvironmentVariable("HOME") ?? "/tmp" : home;
    }

    public string ConfigHome => GetBaseDirectory("XDG_CONFIG_HOME", ".config");

    public string DataHome => GetBaseDirectory("XDG_DATA_HOME", Path.Combine(".local", "share"));

    public string CacheHome => GetBaseDirectory("XDG_CACHE_HOME", ".cache");

    public string GetConfigDirectory(string applicationName) => Path.Combine(ConfigHome, applicationName);

    public string GetDataDirectory(string applicationName) => Path.Combine(DataHome, applicationName);

    public string GetCacheDirectory(string applicationName) => Path.Combine(CacheHome, applicationName);

    // Settings, history and logs live together in ShareX's personal folder, so the config directory is the natural home.
    // Earlier builds used the documents folder. Someone with settings there stays there: nothing is moved, because settings and
    // history hold full paths. The config directory can already exist (it holds secret.key and policy.json), so only the files
    // that show ShareX has been used there decide. The choice of the earlier folder is also noted in the config directory, so a
    // start while the documents folder is missing (a mount that is not up yet) does not move the user to the config directory
    // for good.
    public string GetDefaultPersonalFolder(string applicationName)
    {
        string folder = GetConfigDirectory(applicationName);
        string earlierFolder = Path.Combine(GetDocumentsDirectory(), applicationName);

        if (IsSetUp(folder))
        {
            return folder;
        }

        string note = Path.Combine(folder, EarlierFolderNote);

        if (IsSetUp(earlierFolder))
        {
            if (readFile(note)?.Trim() != earlierFolder)
            {
                writeFile(note, earlierFolder);
            }

            return earlierFolder;
        }

        string? noted = readFile(note)?.Trim();

        return !string.IsNullOrEmpty(noted) && Path.IsPathRooted(noted) ? noted : folder;
    }

    // Screenshots are the user's own files, so they do not belong in the hidden config directory.
    public string GetDefaultScreenshotsFolder(string applicationName, string personalFolder) =>
        string.Equals(Normalize(personalFolder), Normalize(GetConfigDirectory(applicationName)), StringComparison.Ordinal)
            ? Path.Combine(GetPicturesDirectory(), applicationName)
            : Path.Combine(personalFolder, "Screenshots");

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // Any of these means the user has data here, also after deleting ApplicationConfig.json to reset the settings.
    private static readonly string[] SetUpFiles =
    [
        "ApplicationConfig.json", "ApplicationConfig.json.temp", Path.Combine("Backup", "ApplicationConfig.json"),
        "UploadersConfig.json", "HotkeysConfig.json", "History.db", "History.json", "PersonalPath.cfg"
    ];

    private bool IsSetUp(string folder) => SetUpFiles.Any(file => fileExists(Path.Combine(folder, file)));

    private static void TryWriteFile(string path, string content)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public string GetPicturesDirectory() => GetUserDirectory("XDG_PICTURES_DIR", "Pictures");

    public string GetVideosDirectory() => GetUserDirectory("XDG_VIDEOS_DIR", "Videos");

    public string GetDocumentsDirectory() => GetUserDirectory("XDG_DOCUMENTS_DIR", "Documents");

    public string GetDesktopDirectory() => GetUserDirectory("XDG_DESKTOP_DIR", "Desktop");

    private string GetBaseDirectory(string variable, string fallbackRelativeToHome)
    {
        string? value = getEnvironmentVariable(variable);

        // The spec says relative paths are invalid and must be ignored.
        return !string.IsNullOrEmpty(value) && Path.IsPathRooted(value) ? value : Path.Combine(home, fallbackRelativeToHome);
    }

    /// <summary>Reads a folder from $XDG_CONFIG_HOME/user-dirs.dirs, which xdg-user-dirs localises (for example ~/Bilder).</summary>
    private string GetUserDirectory(string key, string fallbackName)
    {
        string? value = getEnvironmentVariable(key);

        if (string.IsNullOrEmpty(value))
        {
            string? content = readFile(Path.Combine(ConfigHome, "user-dirs.dirs"));

            if (content != null)
            {
                ParseUserDirs(content).TryGetValue(key, out value);
            }
        }

        if (!string.IsNullOrEmpty(value))
        {
            value = ExpandHome(value);

            // xdg-user-dirs points a disabled folder at $HOME itself. Treat that as unset.
            if (Path.IsPathRooted(value) && !string.Equals(value.TrimEnd('/'), home.TrimEnd('/'), StringComparison.Ordinal))
            {
                return value;
            }
        }

        return Path.Combine(home, fallbackName);
    }

    internal static Dictionary<string, string> ParseUserDirs(string content)
    {
        Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string rawLine in content.Split('\n'))
        {
            string line = rawLine.Trim();

            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            int equals = line.IndexOf('=');

            if (equals <= 0)
            {
                continue;
            }

            string key = line[..equals].Trim();
            string value = line[(equals + 1)..].Trim();

            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
            }

            result[key] = value;
        }

        return result;
    }

    private string ExpandHome(string value)
    {
        if (value.StartsWith("$HOME", StringComparison.Ordinal))
        {
            return home + value[5..];
        }

        if (value.StartsWith("${HOME}", StringComparison.Ordinal))
        {
            return home + value[7..];
        }

        if (value == "~" || value.StartsWith("~/", StringComparison.Ordinal))
        {
            return home + value[1..];
        }

        return value;
    }

    private static string? ReadFileOrNull(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
