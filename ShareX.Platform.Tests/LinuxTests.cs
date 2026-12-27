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

using ShareX.Platform.Imaging;
using ShareX.Platform.Linux;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Tmds.DBus.Protocol;
using Xunit;

namespace ShareX.Platform.Tests;

public class DesktopEntryTests
{
    [Theory]
    [InlineData("/usr/bin/sharex", "/usr/bin/sharex")]
    [InlineData("/opt/Share X/sharex", "\"/opt/Share X/sharex\"")]
    [InlineData("100%", "100%%")]
    [InlineData("a\"b$c", "\"a\\\"b\\$c\"")]
    [InlineData("", "\"\"")]
    public void QuoteArgument_FollowsSpecification(string argument, string expected)
    {
        Assert.Equal(expected, DesktopEntry.QuoteArgument(argument));
    }

    [Theory]
    [InlineData("/usr/bin/sharex")]
    [InlineData("/opt/Share X/sharex", "-silent")]
    [InlineData("/usr/bin/sharex", "-ImageEditor", "with \"quotes\" and `ticks`", "50%", "back\\slash")]
    [InlineData("/usr/bin/sharex", "")]
    public void BuildExec_RoundTripsThroughParseExec(string executable, params string[] arguments)
    {
        string exec = DesktopEntry.BuildExec(executable, arguments, appendFileCode: true);

        Assert.EndsWith(" %F", exec);
        Assert.Equal(new[] { executable }.Concat(arguments), DesktopEntry.ParseExec(exec));
    }

    [Fact]
    public void Parse_ReadsOnlyRequestedGroup()
    {
        const string content = "# comment\r\n[Desktop Entry]\r\nName=ShareX\r\nName[de]=ShareX DE\r\nExec=sharex\r\n\r\n[Desktop Action edit]\r\nName=Edit\r\n";

        Dictionary<string, string> entry = DesktopEntry.Parse(content);

        Assert.Equal("ShareX", entry["Name"]);
        Assert.Equal("ShareX DE", entry["Name[de]"]);
        Assert.Equal(3, entry.Count);
        Assert.Equal("Edit", DesktopEntry.Parse(content, "Desktop Action edit")["Name"]);
    }

    [Fact]
    public void EscapeValue_EscapesControlCharacters()
    {
        Assert.Equal("a\\\\b\\nc", DesktopEntry.EscapeValue("a\\b\nc"));
    }
}

public class XdgPathServiceTests
{
    private const string Home = "/home/user";

    private static XdgPathService Create(Dictionary<string, string>? environment = null, string? userDirs = null) =>
        new XdgPathService(name => environment?.GetValueOrDefault(name), path => path == "/home/user/.config/user-dirs.dirs" ? userDirs : null, Home);

    [UnixFact]
    public void BaseDirectories_FallBackToHome()
    {
        XdgPathService paths = Create();

        Assert.Equal("/home/user/.config", paths.ConfigHome);
        Assert.Equal("/home/user/.local/share", paths.DataHome);
        Assert.Equal("/home/user/.cache/ShareX", paths.GetCacheDirectory("ShareX"));
        Assert.Equal("/home/user/.config/ShareX", paths.GetDefaultPersonalFolder("ShareX"));
    }

    private static XdgPathService WithFiles(params string[] files) =>
        new XdgPathService(_ => null, path => path == "/home/user/.config/user-dirs.dirs" ? "XDG_DOCUMENTS_DIR=\"$HOME/Dokumente\"" : null,
            Home, files.Contains, (_, _) => { });

    [UnixTheory]
    // A new user, even though the config directory already holds secret.key.
    [InlineData("/home/user/.config/ShareX", "/home/user/.config/ShareX/secret.key")]
    // Settings from an earlier build stay in the (localised) documents folder.
    [InlineData("/home/user/Dokumente/ShareX", "/home/user/Dokumente/ShareX/ApplicationConfig.json", "/home/user/.config/ShareX/secret.key")]
    // So does the file that points to a custom personal folder.
    [InlineData("/home/user/Dokumente/ShareX", "/home/user/Dokumente/ShareX/PersonalPath.cfg")]
    // Settings reset by deleting ApplicationConfig.json: the other files still count.
    [InlineData("/home/user/Dokumente/ShareX", "/home/user/Dokumente/ShareX/History.db")]
    [InlineData("/home/user/Dokumente/ShareX", "/home/user/Dokumente/ShareX/Backup/ApplicationConfig.json")]
    // Settings in both: the config directory wins.
    [InlineData("/home/user/.config/ShareX", "/home/user/.config/ShareX/ApplicationConfig.json", "/home/user/Dokumente/ShareX/ApplicationConfig.json")]
    public void DefaultPersonalFolder_IsTheConfigDirectoryUnlessEarlierSettingsExist(string expected, params string[] files)
    {
        Assert.Equal(expected, WithFiles(files).GetDefaultPersonalFolder("ShareX"));
    }

    [UnixFact]
    public void DefaultPersonalFolder_StaysOnTheEarlierFolderWhileItIsUnavailable()
    {
        Dictionary<string, string> written = [];
        HashSet<string> files = ["/home/user/Documents/ShareX/ApplicationConfig.json"];
        XdgPathService paths = new(_ => null, path => written.GetValueOrDefault(path), Home, files.Contains,
            (path, content) => written[path] = content);

        Assert.Equal("/home/user/Documents/ShareX", paths.GetDefaultPersonalFolder("ShareX"));

        files.Clear();
        Assert.Equal("/home/user/Documents/ShareX", paths.GetDefaultPersonalFolder("ShareX"));

        files.Add("/home/user/.config/ShareX/ApplicationConfig.json");
        Assert.Equal("/home/user/.config/ShareX", paths.GetDefaultPersonalFolder("ShareX"));
    }

    [UnixFact]
    public void DefaultScreenshotsFolder_IsNotInsideTheConfigDirectory()
    {
        XdgPathService paths = WithFiles();

        Assert.Equal("/home/user/Pictures/ShareX", paths.GetDefaultScreenshotsFolder("ShareX", "/home/user/.config/ShareX"));
        Assert.Equal("/home/user/Pictures/ShareX", paths.GetDefaultScreenshotsFolder("ShareX", "/home/user/.config/ShareX/"));
        Assert.Equal("/home/user/Dokumente/ShareX/Screenshots", paths.GetDefaultScreenshotsFolder("ShareX", "/home/user/Dokumente/ShareX"));
        Assert.Equal("/mnt/portable/Screenshots", paths.GetDefaultScreenshotsFolder("ShareX", "/mnt/portable"));
    }

    [UnixFact]
    public void BaseDirectories_IgnoreRelativeValues()
    {
        XdgPathService paths = Create(new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = "relative/config", ["XDG_DATA_HOME"] = "/data" });

        Assert.Equal("/home/user/.config", paths.ConfigHome);
        Assert.Equal("/data", paths.DataHome);
    }

    [UnixFact]
    public void UserDirectories_ReadLocalisedUserDirs()
    {
        const string userDirs = "# written by xdg-user-dirs-update\nXDG_DESKTOP_DIR=\"$HOME/Schreibtisch\"\nXDG_PICTURES_DIR=\"$HOME/Bilder\"\nXDG_VIDEOS_DIR=\"$HOME/\"\nXDG_DOCUMENTS_DIR=\"/mnt/docs\"\n";
        XdgPathService paths = Create(userDirs: userDirs);

        Assert.Equal("/home/user/Bilder", paths.GetPicturesDirectory());
        Assert.Equal("/home/user/Schreibtisch", paths.GetDesktopDirectory());
        Assert.Equal("/mnt/docs", paths.GetDocumentsDirectory());
        // A folder pointing at $HOME is disabled, so the default name is used.
        Assert.Equal("/home/user/Videos", paths.GetVideosDirectory());
    }

    [UnixFact]
    public void UserDirectories_PreferEnvironment()
    {
        XdgPathService paths = Create(new Dictionary<string, string> { ["XDG_PICTURES_DIR"] = "~/Shots" }, "XDG_PICTURES_DIR=\"$HOME/Bilder\"");

        Assert.Equal("/home/user/Shots", paths.GetPicturesDirectory());
    }
}

public sealed class XdgAutostartServiceTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "sharex-autostart-" + Guid.NewGuid().ToString("N"));

    private static readonly StartupRegistration Registration = new StartupRegistration("ShareX", "Share X", "/opt/Share X/ShareX", ["-silent"]) { IconName = "sharex" };

    [Fact]
    public void CreateEntry_WritesQuotedExec()
    {
        string entry = XdgAutostartService.CreateEntry(Registration);

        Assert.Contains("Exec=\"/opt/Share X/ShareX\" -silent\n", entry);
        Assert.Contains("Name=Share X\n", entry);
        Assert.Contains("Icon=sharex\n", entry);
    }

    [Fact]
    public void SetEnabled_RoundTripsState()
    {
        XdgAutostartService service = new XdgAutostartService(directory);

        Assert.Equal(StartupRegistrationState.Disabled, service.GetState(Registration));

        service.SetEnabled(Registration, true);
        Assert.Equal(StartupRegistrationState.Enabled, service.GetState(Registration));
        Assert.Equal(StartupRegistrationState.Disabled, service.GetState(Registration with { ExecutablePath = "/usr/bin/other" }));

        File.AppendAllText(service.GetEntryPath(Registration), "Hidden=true\n");
        Assert.Equal(StartupRegistrationState.DisabledByUser, service.GetState(Registration));

        service.SetEnabled(Registration, false);
        Assert.False(File.Exists(service.GetEntryPath(Registration)));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }
}

public class LinuxShellIntegrationTests
{
    private static readonly ShellMenuEntry Upload = new ShellMenuEntry("ShareX", "Upload with ShareX", "/opt/Share X/ShareX", [], ShellMenuTarget.FilesAndFolders) { Icon = "sharex" };

    private static readonly ShellMenuEntry Edit = new ShellMenuEntry("ShareXImageEditor", "Edit with ShareX", "/usr/bin/sharex", ["-ImageEditor"], ShellMenuTarget.Images);

    [Fact]
    public void CreateScript_QuotesForShell()
    {
        string script = LinuxShellIntegrationService.CreateScript(Upload);

        Assert.StartsWith("#!/bin/sh\n", script);
        Assert.EndsWith("exec '/opt/Share X/ShareX' \"$@\"\n", script);
        Assert.DoesNotContain("case", script);
    }

    [Fact]
    public void CreateScript_FiltersImages()
    {
        string script = LinuxShellIntegrationService.CreateScript(Edit);

        Assert.Contains("*.png|*.jpg", script);
        Assert.EndsWith("exec '/usr/bin/sharex' '-ImageEditor' \"$@\"\n", script);
    }

    [Fact]
    public void ShellQuote_EscapesSingleQuotes()
    {
        Assert.Equal("'it'\\''s'", LinuxShellIntegrationService.ShellQuote("it's"));
    }

    [Fact]
    public void CreateDolphinServiceMenu_UsesMimeTypes()
    {
        string upload = LinuxShellIntegrationService.CreateDolphinServiceMenu(Upload);
        string edit = LinuxShellIntegrationService.CreateDolphinServiceMenu(Edit);

        Assert.Contains("MimeType=all/allfiles;inode/directory;\n", upload);
        Assert.Contains("Exec=\"/opt/Share X/ShareX\" %F\n", upload);
        Assert.Contains("Icon=sharex\n", upload);
        Assert.Contains("MimeType=image/png;", edit);
        Assert.Contains("Exec=/usr/bin/sharex -ImageEditor %F\n", edit);
    }

    [Fact]
    public void NautilusAndCajaScriptsGoInAShareXSubmenu()
    {
        string root = Path.Combine(Path.GetTempPath(), "sharex-tests-" + Guid.NewGuid().ToString("N"));

        try
        {
            LinuxShellIntegrationService service = new LinuxShellIntegrationService(Path.Combine(root, "data"), Path.Combine(root, "config"));
            service.Register(Edit);

            Assert.Equal(Path.Combine(root, "data", "nautilus", "scripts", "ShareX", "Edit with ShareX"), service.NautilusScriptPath(Edit));
            Assert.True(File.Exists(service.NautilusScriptPath(Edit)));
            Assert.True(File.Exists(service.CajaScriptPath(Edit)));
            Assert.True(service.IsRegistered(Edit));

            service.Unregister(Edit);

            Assert.False(Directory.Exists(Path.GetDirectoryName(service.NautilusScriptPath(Edit))));
            Assert.False(Directory.Exists(Path.GetDirectoryName(service.CajaScriptPath(Edit))));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ScriptsFromEarlierBuildsAreMovedButTheUsersOwnAreKept()
    {
        string root = Path.Combine(Path.GetTempPath(), "sharex-tests-" + Guid.NewGuid().ToString("N"));

        try
        {
            LinuxShellIntegrationService service = new LinuxShellIntegrationService(Path.Combine(root, "data"), Path.Combine(root, "config"));
            Directory.CreateDirectory(Path.GetDirectoryName(service.LegacyNautilusScriptPath(Edit))!);
            Directory.CreateDirectory(Path.GetDirectoryName(service.LegacyCajaScriptPath(Edit))!);
            File.WriteAllText(service.LegacyNautilusScriptPath(Edit), LinuxShellIntegrationService.CreateScript(Edit));
            File.WriteAllText(service.LegacyCajaScriptPath(Edit), "#!/bin/sh\nexec my-editor \"$@\"\n");

            Assert.True(service.IsRegistered(Edit));

            service.Register(Edit);

            Assert.False(File.Exists(service.LegacyNautilusScriptPath(Edit)));
            Assert.True(File.Exists(service.LegacyCajaScriptPath(Edit)));
            Assert.True(File.Exists(service.NautilusScriptPath(Edit)));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void CreateNemoAction_UsesExtensions()
    {
        Assert.Contains("Extensions=any;dir;\n", LinuxShellIntegrationService.CreateNemoAction(Upload));
        Assert.Contains("Extensions=png;jpg;", LinuxShellIntegrationService.CreateNemoAction(Edit));
    }
}

public class LinuxFileAssociationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "sharex-tests-" + Guid.NewGuid().ToString("N"));

    private static readonly FileAssociation CustomUploader = new FileAssociation(".sxcu", "ShareX.sxcu", "ShareX custom uploader & more",
        "application/x-sharex-custom-uploader", "/opt/Share X/ShareX", ["-CustomUploader"]);

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private LinuxShellIntegrationService Create() =>
        new LinuxShellIntegrationService(Path.Combine(root, "data"), Path.Combine(root, "config"), Path.Combine(root, "home"), new MissingToolsRunner());

    [Fact]
    public void MimePackage_DeclaresTheGlobAndEscapes()
    {
        string xml = LinuxShellIntegrationService.CreateMimePackage(CustomUploader);

        Assert.Contains("<mime-type type=\"application/x-sharex-custom-uploader\">", xml);
        Assert.Contains("<glob pattern=\"*.sxcu\"/>", xml);
        Assert.Contains("ShareX custom uploader &amp; more", xml);
        System.Xml.Linq.XDocument.Parse(xml);
    }

    [Fact]
    public void DesktopEntry_OpensOneFileAndStaysOutOfTheLauncher()
    {
        string entry = LinuxShellIntegrationService.CreateAssociationDesktopEntry(CustomUploader);

        Assert.Contains("Exec=\"/opt/Share X/ShareX\" -CustomUploader %f\n", entry);
        Assert.Contains("MimeType=application/x-sharex-custom-uploader;\n", entry);
        Assert.Contains("NoDisplay=true\n", entry);
    }

    [Fact]
    public void Associate_ThenRemove()
    {
        LinuxShellIntegrationService service = Create();

        service.Associate(CustomUploader);
        Assert.True(service.IsAssociated(CustomUploader));
        Assert.True(File.Exists(Path.Combine(root, "data", "mime", "packages", "sharex-sharex_sxcu.xml")));

        service.RemoveAssociation(CustomUploader);
        Assert.False(service.IsAssociated(CustomUploader));
    }

    [Fact]
    public void BrowserHosts_GoToInstalledBrowsersWithAnAbsolutePath()
    {
        string manifest = Path.Combine(root, "host-manifest-chrome.json");
        Directory.CreateDirectory(root);
        File.WriteAllText(manifest, """{ "name": "x", "path": "ShareX_NativeMessagingHost.exe", "type": "stdio", "allowed_origins": ["chrome-extension://abc/"] }""");
        Directory.CreateDirectory(Path.Combine(root, "config", "chromium"));
        Directory.CreateDirectory(Path.Combine(root, "config", "BraveSoftware", "Brave-Browser"));
        BrowserHost host = new BrowserHost(BrowserFamily.Chromium, "com.getsharex.sharex", manifest, Path.Combine(root, "ShareX_NativeMessagingHost"));
        LinuxShellIntegrationService service = Create();

        Assert.Equal(2, service.GetBrowserHostManifestPaths(host).Count);
        Assert.False(service.IsBrowserHostRegistered(host));

        service.RegisterBrowserHost(host);
        string written = File.ReadAllText(Path.Combine(root, "config", "chromium", "NativeMessagingHosts", "com.getsharex.sharex.json"));

        Assert.True(service.IsBrowserHostRegistered(host));
        using JsonDocument document = JsonDocument.Parse(written);
        string hostPath = document.RootElement.GetProperty("path").GetString()!;
        Assert.True(Path.IsPathFullyQualified(hostPath));
        Assert.Equal(host.HostExecutablePath, hostPath);
        Assert.Contains("\"name\": \"com.getsharex.sharex\"", written);
        Assert.Contains("chrome-extension://abc/", written);

        service.UnregisterBrowserHost(host);
        Assert.False(service.IsBrowserHostRegistered(host));
    }

    // AppImages are Linux only, and the launcher's paths and file mode are Unix ones.
    [LinuxFact]
    public void BrowserHosts_FromAnAppImageGoThroughALauncherThatSurvivesTheNextMount()
    {
        string manifest = Path.Combine(root, "host-manifest-chrome.json");
        Directory.CreateDirectory(root);
        File.WriteAllText(manifest, """{ "name": "x", "path": "ShareX_NativeMessagingHost.exe", "type": "stdio", "allowed_origins": ["chrome-extension://abc/"] }""");
        string appImage = Path.Combine(root, "Apps", "Share X's.AppImage");
        LinuxShellIntegrationService mounted(string mount) => new(Path.Combine(root, "data"), Path.Combine(root, "config"), Path.Combine(root, "home"), new MissingToolsRunner())
        {
            AppImagePath = appImage,
            AppImageMount = mount
        };
        BrowserHost hostIn(string mount) => new(BrowserFamily.Chromium, "com.getsharex.sharex", manifest, Path.Combine(mount, "usr/lib/sharex/app/ShareX_NativeMessagingHost"));

        LinuxShellIntegrationService first = mounted("/tmp/.mount_ShareXaaaa");
        first.RegisterBrowserHost(hostIn("/tmp/.mount_ShareXaaaa"));

        string launcher = Path.Combine(root, "data", "sharex", "browser-host");
        string written = File.ReadAllText(Path.Combine(root, "config", "google-chrome", "NativeMessagingHosts", "com.getsharex.sharex.json"));
        using (JsonDocument document = JsonDocument.Parse(written))
        {
            Assert.Equal(launcher, document.RootElement.GetProperty("path").GetString());
        }
        Assert.Contains("exec '" + appImage.Replace("'", "'\\''") + "' --browser-host \"$@\"", File.ReadAllText(launcher));
        Assert.True(File.GetUnixFileMode(launcher).HasFlag(UnixFileMode.UserExecute));

        // The next start mounts the image somewhere else; the registration still counts.
        LinuxShellIntegrationService second = mounted("/tmp/.mount_ShareXbbbb");
        Assert.True(second.IsBrowserHostRegistered(hostIn("/tmp/.mount_ShareXbbbb")));

        second.UnregisterBrowserHost(hostIn("/tmp/.mount_ShareXbbbb"));
        Assert.False(second.IsBrowserHostRegistered(hostIn("/tmp/.mount_ShareXbbbb")));
        Assert.False(File.Exists(launcher));
    }

    [Fact]
    public void FirefoxHost_DefaultsToMozillaFolder()
    {
        BrowserHost host = new BrowserHost(BrowserFamily.Firefox, "ShareX", "unused.json", "/opt/sharex/host");

        Assert.Equal(Path.Combine(root, "home", ".mozilla", "native-messaging-hosts", "ShareX.json"), Assert.Single(Create().GetBrowserHostManifestPaths(host)));
    }

    private sealed class MissingToolsRunner : ShareX.Platform.Diagnostics.ICommandRunner
    {
        public bool Exists(string command) => false;

        public System.Threading.Tasks.Task<ShareX.Platform.Diagnostics.CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) => throw new InvalidOperationException();

        public System.Threading.Tasks.Task<int> RunForkingAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) => throw new InvalidOperationException();
    }
}

public class PolicyTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "sharex-policy-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    [Fact]
    public void SystemFileWinsOverUserFile()
    {
        Directory.CreateDirectory(root);
        string system = Path.Combine(root, "system.json"), user = Path.Combine(root, "user.json");
        File.WriteAllText(system, """{ "DisableUpload": true }""");
        File.WriteAllText(user, """{ "DisableUpload": false, "PersonalPath": "/data/sharex", "DisableLogging": 1 }""");
        DefaultSystemPreferencesService preferences = new DefaultSystemPreferencesService(system, user, Path.Combine(root, "missing.json"));

        Assert.Equal(true, preferences.GetPolicy("DisableUpload"));
        Assert.Equal("/data/sharex", preferences.GetPolicy("PersonalPath"));
        Assert.True(Convert.ToBoolean(preferences.GetPolicy("DisableLogging")));
        Assert.Null(preferences.GetPolicy("DisableUpdateCheck"));
    }

    [Fact]
    public void BrokenFileIsIgnored()
    {
        Directory.CreateDirectory(root);
        string broken = Path.Combine(root, "broken.json");
        File.WriteAllText(broken, "{ not json");

        Assert.Null(new DefaultSystemPreferencesService(broken).GetPolicy("DisableUpload"));
    }
}

public class LinuxParsingTests
{
    [Fact]
    public void MimeDatabase_ReadsGlobs2AndMimeTypes_FirstDefinitionWins()
    {
        Dictionary<string, string> types = new Dictionary<string, string>();
        MimeDatabase.ParseGlobs2Line("# comment", types);
        MimeDatabase.ParseGlobs2Line("50:image/png:*.png", types);
        MimeDatabase.ParseGlobs2Line("50:text/x-readme:README", types);
        MimeDatabase.ParseGlobs2Line("50:application/x-tar:*.tar.*", types);
        MimeDatabase.ParseMimeTypesLine("image/x-png png", types);
        MimeDatabase.ParseMimeTypesLine("video/webm\twebm WEBMX", types);

        Assert.Equal("image/png", types["png"]);
        Assert.Equal("video/webm", types["webm"]);
        Assert.Equal("video/webm", types["webmx"]);
        Assert.False(types.ContainsKey("readme"));
        Assert.Equal(3, types.Count);
    }

    [Theory]
    [InlineData("mike wheel video", true)]
    [InlineData("mike sudo", true)]
    [InlineData("staff admin", true)]
    [InlineData("mike video audio", false)]
    [InlineData("", false)]
    public void UnixSystemInfo_RecognisesAdministratorGroups(string groups, bool expected)
    {
        Assert.Equal(expected, UnixSystemInfoService.IsAdministratorGroupList(groups));
    }

    [Theory]
    [InlineData("2874, 144", 2874, 144)]
    [InlineData("-1920, 30.6", -1920, 31)]
    [InlineData(" 10,20 \n", 10, 20)]
    public void ParseHyprlandCursorPosition_ReadsLayoutCoordinates(string output, int x, int y)
    {
        Assert.Equal(new PlatformPoint(x, y), LinuxWindowService.ParseHyprlandCursorPosition(output));
    }

    [Theory]
    [InlineData("")]
    [InlineData("error: no monitors")]
    [InlineData("1, 2, 3")]
    public void ParseHyprlandCursorPosition_RejectsAnythingElse(string output)
    {
        Assert.Null(LinuxWindowService.ParseHyprlandCursorPosition(output));
    }

    private sealed class FakeRunner(params string[] commands) : Diagnostics.ICommandRunner
    {
        public bool Exists(string command) => Array.IndexOf(commands, command) >= 0;

        public System.Threading.Tasks.Task<Diagnostics.CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public System.Threading.Tasks.Task<int> RunForkingAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static readonly PlatformInfo Wayland = new PlatformInfo(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Gnome, "GNOME", false);
    private static readonly PlatformInfo Sway = new PlatformInfo(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Sway, "sway", false);
    private static readonly PlatformInfo X11Session = new PlatformInfo(OperatingSystemKind.Linux, DisplayServer.X11, DesktopEnvironment.Xfce, "XFCE", false);

    [UnixFact]
    public void TryOpenDetached_TreatsStillRunningProcessAsSuccessWithoutKillingIt()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "sharex-shell-open-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string pidFile = Path.Combine(tempDir, "pid");
            string hangScript = Path.Combine(tempDir, "hang.sh");
            File.WriteAllText(hangScript, $"#!/bin/sh\necho $$ > \"{pidFile}\"\nexec sleep 10\n");
            File.SetUnixFileMode(hangScript, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            string failScript = Path.Combine(tempDir, "fail.sh");
            File.WriteAllText(failScript, "#!/bin/sh\nexit 1\n");
            File.SetUnixFileMode(failScript, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            string okScript = Path.Combine(tempDir, "ok.sh");
            File.WriteAllText(okScript, "#!/bin/sh\nexit 0\n");
            File.SetUnixFileMode(okScript, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            Assert.True(LinuxShellService.TryOpenDetached(okScript, [], TimeSpan.FromMilliseconds(500)));
            Assert.False(LinuxShellService.TryOpenDetached(failScript, [], TimeSpan.FromMilliseconds(500)));
            Assert.False(LinuxShellService.TryOpenDetached(Path.Combine(tempDir, "missing"), [], TimeSpan.FromMilliseconds(500)));

            Assert.True(LinuxShellService.TryOpenDetached(hangScript, [], TimeSpan.FromMilliseconds(200)));
            int pid = int.Parse(File.ReadAllText(pidFile).Trim(), System.Globalization.CultureInfo.InvariantCulture);

            using System.Diagnostics.Process child = System.Diagnostics.Process.GetProcessById(pid);
            Assert.False(child.HasExited);
            child.Kill(true);
            child.WaitForExit(2000);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [UnixFact]
    public void WallpaperCacheDirectory_UsesUserCacheWithOwnerOnlyPermissions()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "sharex-wallpaper-cache-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string expected = Path.Combine(tempRoot, "ShareX", "wallpapers");
            Assert.Equal(expected, LinuxDesktopWallpaperService.GetWallpaperConversionCacheDirectory(tempRoot, "/home/ignored"));
            Assert.Equal(Path.Combine("/home/test", ".cache", "ShareX", "wallpapers"),
                LinuxDesktopWallpaperService.GetWallpaperConversionCacheDirectory("", "/home/test"));

            LinuxDesktopWallpaperService.EnsurePrivateCacheDirectory(expected);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(expected));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, true);
            }
        }
    }

    [UnixFact]
    public void ParseUriList_ReadsFilesAndSkipsComments()
    {
        IReadOnlyList<string> paths = LinuxClipboardService.ParseUriList("copy\n# comment\nfile:///home/user/My%20Pictures/a.png\r\nhttps://example.com/b.png\nfile:///tmp/c.txt\n");

        Assert.Equal(new[] { "/home/user/My Pictures/a.png", "/tmp/c.txt" }, paths);
    }

    [Fact]
    public void ClipboardBackend_PrefersWlClipboardOnWayland()
    {
        Assert.Equal(LinuxClipboardService.Backend.WlClipboard, LinuxClipboardService.SelectBackend(Wayland, new FakeRunner("wl-copy", "wl-paste", "xclip")));
        Assert.Equal(LinuxClipboardService.Backend.Xclip, LinuxClipboardService.SelectBackend(Wayland, new FakeRunner("xclip")));
        Assert.Equal(LinuxClipboardService.Backend.Xclip, LinuxClipboardService.SelectBackend(X11Session, new FakeRunner("wl-copy", "wl-paste", "xclip")));
        Assert.Equal(LinuxClipboardService.Backend.Xsel, LinuxClipboardService.SelectBackend(X11Session, new FakeRunner("xsel")));
        Assert.Equal(LinuxClipboardService.Backend.None, LinuxClipboardService.SelectBackend(X11Session, new FakeRunner()));
    }

    [Fact]
    public async System.Threading.Tasks.Task ClipboardGetText_RequestsTextMimeTypeFromWlPaste()
    {
        RecordingRunner runner = new("wl-copy", "wl-paste");
        LinuxClipboardService clipboard = new(Wayland, runner);

        _ = await clipboard.GetTextAsync();

        (string command, IReadOnlyList<string> arguments, _) = Assert.Single(runner.Calls);
        Assert.Equal("wl-paste", command);
        Assert.Equal(new[] { "--no-newline", "--type", "text" }, arguments);
    }

    [Fact]
    public void CaptureBackend_DependsOnSession()
    {
        Assert.Equal(LinuxScreenCaptureService.Backend.X11, LinuxScreenCaptureService.SelectBackend(X11Session, false, false));
        Assert.Equal(LinuxScreenCaptureService.Backend.Grim, LinuxScreenCaptureService.SelectBackend(Sway, true, true));
        Assert.Equal(LinuxScreenCaptureService.Backend.Portal, LinuxScreenCaptureService.SelectBackend(Sway, false, true));
        Assert.Equal(LinuxScreenCaptureService.Backend.Portal, LinuxScreenCaptureService.SelectBackend(Wayland, true, true));
        Assert.Equal(LinuxScreenCaptureService.Backend.None, LinuxScreenCaptureService.SelectBackend(Wayland, false, false));
    }

    [Fact]
    public void Geometry_RoundTrips()
    {
        PlatformRectangle area = new PlatformRectangle(-1920, 10, 800, 600);

        Assert.Equal("-1920,10 800x600", LinuxScreenCaptureService.FormatGeometry(area));
        Assert.Equal(area, LinuxScreenCaptureService.ParseGeometry("-1920,10 800x600\n"));
    }

    [Fact]
    public void ResolveArea_UnionsScreensForFullScreen()
    {
        ScreenInfo left = new ScreenInfo("DP-1", "Left", new PlatformRectangle(0, 0, 1920, 1080), new PlatformRectangle(0, 0, 1920, 1080), true, 1);
        ScreenInfo right = new ScreenInfo("DP-2", "Right", new PlatformRectangle(1920, 0, 2560, 1440), new PlatformRectangle(1920, 0, 2560, 1440), false, 1);
        ScreenInfo[] screens = [left, right];

        Assert.Equal(new PlatformRectangle(0, 0, 4480, 1440), LinuxScreenCaptureService.ResolveArea(ScreenCaptureRequest.FullScreen(), screens, PlatformRectangle.Empty));
        Assert.Equal(right.Bounds, LinuxScreenCaptureService.ResolveArea(ScreenCaptureRequest.ForScreen("DP-2"), screens, PlatformRectangle.Empty));
        Assert.Throws<ArgumentException>(() => LinuxScreenCaptureService.ResolveArea(ScreenCaptureRequest.ForScreen("HDMI-1"), screens, PlatformRectangle.Empty));
    }

    [Fact]
    public void ParseHyprlandMonitors_ConvertsToLogicalSize()
    {
        using JsonDocument json = JsonDocument.Parse("""
            [
              { "name": "eDP-1", "description": "BOE panel", "x": 0, "y": 0, "width": 2880, "height": 1800, "scale": 2.0, "focused": true },
              { "name": "HDMI-A-1", "x": 1440, "y": 0, "width": 1920, "height": 1080, "scale": 1.0, "focused": false, "disabled": false },
              { "name": "DP-3", "x": 0, "y": 0, "width": 1920, "height": 1080, "disabled": true }
            ]
            """);

        IReadOnlyList<ScreenInfo> screens = LinuxScreenCaptureService.ParseHyprlandMonitors(json.RootElement);

        Assert.Equal(2, screens.Count);
        Assert.Equal(new PlatformRectangle(0, 0, 1440, 900), screens[0].Bounds);
        Assert.True(screens[0].IsPrimary);
        Assert.Equal("BOE panel", screens[0].Name);
        Assert.Equal(new PlatformRectangle(1440, 0, 1920, 1080), screens[1].Bounds);
    }

    [Theory]
    [InlineData(0, 1920, 1080)]
    [InlineData(1, 1080, 1920)]
    [InlineData(2, 1920, 1080)]
    [InlineData(3, 1080, 1920)]
    [InlineData(5, 1080, 1920)]
    [InlineData(7, 1080, 1920)]
    public void ParseHyprlandMonitors_SwapsDimensionsForRotatedTransforms(int transform, int expectedWidth, int expectedHeight)
    {
        string payload = $"[{{ \"name\": \"DP-1\", \"x\": 0, \"y\": 0, \"width\": 3840, \"height\": 2160, \"scale\": 2.0, \"transform\": {transform}, \"focused\": true }}]";
        using JsonDocument json = JsonDocument.Parse(payload);

        ScreenInfo screen = Assert.Single(LinuxScreenCaptureService.ParseHyprlandMonitors(json.RootElement));

        Assert.Equal(new PlatformRectangle(0, 0, expectedWidth, expectedHeight), screen.Bounds);
    }

    [Fact]
    public void ParseSwayOutputs_SkipsInactive()
    {
        using JsonDocument json = JsonDocument.Parse("""
            [
              { "name": "DP-1", "make": "Dell", "model": "U2720Q", "active": true, "focused": true, "scale": 1.5, "rect": { "x": 0, "y": 0, "width": 2560, "height": 1440 } },
              { "name": "HDMI-A-1", "active": false, "rect": { "x": 0, "y": 0, "width": 0, "height": 0 } }
            ]
            """);

        ScreenInfo screen = Assert.Single(LinuxScreenCaptureService.ParseSwayOutputs(json.RootElement));

        Assert.Equal("Dell U2720Q", screen.Name);
        Assert.Equal(1.5, screen.ScaleFactor);
        Assert.Equal(new PlatformRectangle(0, 0, 2560, 1440), screen.Bounds);
    }

    [Fact]
    public void ParseHyprlandClients_OrdersByFocusHistory()
    {
        using JsonDocument json = JsonDocument.Parse("""
            [
              { "address": "0x10", "mapped": true, "hidden": false, "at": [0, 0], "size": [800, 600], "class": "kitty", "title": "Terminal", "pid": -1, "focusHistoryID": 1 },
              { "address": "0x20", "mapped": true, "hidden": false, "at": [10, 20], "size": [640, 480], "class": "firefox", "title": "Browser", "pid": -1, "focusHistoryID": 0 },
              { "address": "0x30", "mapped": false, "at": [0, 0], "size": [1, 1], "class": "x", "title": "Unmapped", "pid": -1, "focusHistoryID": 2 }
            ]
            """);

        IReadOnlyList<PlatformWindow> windows = LinuxWindowService.ParseHyprlandClients(json.RootElement);

        Assert.Equal(new[] { "Browser", "Terminal" }, windows.Select(w => w.Title));
        Assert.Equal(0x20, windows[0].Handle);
        Assert.Equal("firefox", windows[0].ProcessName);
        Assert.Equal(new PlatformRectangle(10, 20, 640, 480), windows[0].Bounds);
    }

    [Fact]
    public void ParseHyprlandClients_KeepsOnlyVisibleWorkspaces()
    {
        using JsonDocument monitors = JsonDocument.Parse("""
            [
              { "name": "eDP-1", "activeWorkspace": { "id": 2, "name": "2" }, "specialWorkspace": { "id": 0, "name": "" } },
              { "name": "DP-1", "activeWorkspace": { "id": 5, "name": "5" }, "specialWorkspace": { "id": -98, "name": "special:magic" } }
            ]
            """);
        using JsonDocument clients = JsonDocument.Parse("""
            [
              { "address": "0x10", "mapped": true, "at": [0, 0], "size": [800, 600], "title": "Hidden workspace", "pid": -1, "workspace": { "id": 1 } },
              { "address": "0x20", "mapped": true, "at": [0, 0], "size": [800, 600], "title": "On screen", "pid": -1, "workspace": { "id": 2 } },
              { "address": "0x30", "mapped": true, "at": [0, 0], "size": [800, 600], "title": "Scratchpad", "pid": -1, "workspace": { "id": -98 } }
            ]
            """);

        IReadOnlyCollection<int> visible = LinuxWindowService.ParseHyprlandVisibleWorkspaces(monitors.RootElement);
        IReadOnlyList<PlatformWindow> windows = LinuxWindowService.ParseHyprlandClients(clients.RootElement, visible);

        Assert.Equal(new[] { 2, 5, -98 }.Order(), visible.Order());
        Assert.Equal(new[] { "On screen", "Scratchpad" }, windows.Select(w => w.Title).Order());
    }

    [Fact]
    public void ParseHyprlandDetails_FloatingPinnedWindowIsTopMost()
    {
        using JsonDocument json = JsonDocument.Parse("""
            { "address": "0x20", "mapped": true, "at": [10, 20], "size": [640, 480], "class": "firefox", "title": "Browser", "pid": -1,
              "floating": true, "pinned": true, "fullscreen": 0, "xwayland": false, "workspace": { "id": 2, "name": "2" } }
            """);

        WindowDetails details = LinuxWindowManagementService.ParseHyprlandDetails(json.RootElement);

        Assert.Equal("firefox", details.ClassName);
        Assert.True(details.IsTopMost);
        Assert.Null(details.Opacity);
        Assert.Equal(new[] { "floating", "pinned", "workspace 2" }, details.Styles);
    }

    [Fact]
    public void ParseHyprlandDetails_TiledWindowCannotBePinned()
    {
        using JsonDocument json = JsonDocument.Parse("""
            { "address": "0x20", "at": [0, 0], "size": [10, 10], "title": "T", "pid": -1, "floating": false, "pinned": false }
            """);

        Assert.Null(LinuxWindowManagementService.ParseHyprlandDetails(json.RootElement).IsTopMost);
    }

    [Fact]
    public void ParseNetWmIcon_PicksSmallestAtLeastPreferred()
    {
        nuint[] data =
        [
            1, 1, 0xFF000000,
            2, 1, 0x80FF0000, 0xFF00FF00,
            4, 1, 0, 0, 0, 0
        ];

        PixelBuffer? icon = LinuxWindowManagementService.ParseNetWmIcon(data, 2);

        Assert.NotNull(icon);
        Assert.Equal(2, icon.Width);
        // 0x80FF0000 is half transparent red: B, G, R, A.
        Assert.Equal(new byte[] { 0, 0, 255, 128, 0, 255, 0, 255 }, icon.Pixels);
    }

    [Fact]
    public void ParseNetWmIcon_RejectsTruncatedData()
    {
        Assert.Null(LinuxWindowManagementService.ParseNetWmIcon([16, 16, 0], 32));
    }

    [Fact]
    public void FormatHyprlandAddress_IsHex()
    {
        Assert.Equal("address:0x55d0c2a6e3c0", LinuxWindowService.FormatHyprlandAddress(0x55d0c2a6e3c0));
    }

    [Fact]
    public void ParseSwayTree_FindsNestedAndFloatingViews()
    {
        using JsonDocument json = JsonDocument.Parse("""
            {
              "id": 1, "type": "root", "rect": { "x": 0, "y": 0, "width": 1920, "height": 1080 },
              "nodes": [
                { "id": 2, "type": "output", "nodes": [
                  { "id": 3, "type": "workspace", "nodes": [
                    { "id": 10, "pid": 999999, "app_id": "foot", "name": "foot", "visible": true, "rect": { "x": 0, "y": 0, "width": 960, "height": 1080 } }
                  ], "floating_nodes": [
                    { "id": 11, "pid": 999998, "app_id": null, "name": "Floating", "visible": false, "rect": { "x": 100, "y": 100, "width": 300, "height": 200 } }
                  ] }
                ] }
              ]
            }
            """);

        IReadOnlyList<PlatformWindow> windows = LinuxWindowService.ParseSwayTree(json.RootElement);

        Assert.Equal(2, windows.Count);
        Assert.Equal("foot", windows[0].ProcessName);
        Assert.False(windows[0].IsMinimized);
        Assert.True(windows[1].IsMinimized);
        Assert.Equal(11, windows[1].Handle);
    }

    [Fact]
    public void X11Grab_UsesRegionAndDisplay()
    {
        ScreenRecordingRequest request = new ScreenRecordingRequest { Region = new PlatformRectangle(100, 50, 801, 601), FrameRate = 60, DrawCursor = false };

        FFmpegVideoInput input = LinuxScreenRecordingService.CreateX11GrabInput(request, ":1", PlatformRectangle.Empty);

        Assert.Equal("x11grab", input.Device);
        Assert.Equal("-f x11grab -thread_queue_size 1024 -framerate 60 -draw_mouse 0 -video_size 800x600 -i :1+100,50", input.InputArguments);
    }

    [Fact]
    public void X11Grab_FallsBackToRootWindow()
    {
        FFmpegVideoInput input = LinuxScreenRecordingService.CreateX11GrabInput(new ScreenRecordingRequest(), ":0", new PlatformRectangle(0, 0, 3840, 2160));

        Assert.EndsWith("-video_size 3840x2160 -i :0+0,0", input.InputArguments);
    }

    [Fact]
    public void TrayHostMonitor_KeepsTheTrayWhileTheScreenIsLockedAndJustAfter()
    {
        bool host = true, locked = false;
        DateTime time = new DateTime(2026, 11, 13, 9, 0, 0, DateTimeKind.Utc);
        Linux.Desktop.TrayHostMonitor monitor = new Linux.Desktop.TrayHostMonitor(() => host, () => locked, () => time, TimeSpan.FromSeconds(20));
        Assert.True(monitor.IsHostAvailable());

        // GNOME switches the AppIndicator extension off with the lock screen, for as long as it shows.
        host = false;
        locked = true;
        time = time.AddHours(2);
        Assert.True(monitor.IsHostAvailable());

        // Unlocked: the extension comes back a moment later.
        locked = false;
        time = time.AddSeconds(5);
        Assert.True(monitor.IsHostAvailable());
        host = true;
        Assert.True(monitor.IsHostAvailable());

        // The user removes the tray host for good.
        host = false;
        Assert.True(monitor.IsHostAvailable());
        time = time.AddSeconds(21);
        Assert.False(monitor.IsHostAvailable());
    }

    [Fact]
    public void TrayHostMonitor_ReportsNoTrayAtOnceWhenThereNeverWasOne()
    {
        Linux.Desktop.TrayHostMonitor monitor = new Linux.Desktop.TrayHostMonitor(() => false, () => true);
        Assert.False(monitor.IsHostAvailable());
    }

    [Theory]
    [InlineData(VirtualKeys.A, HotkeyModifiers.Control | HotkeyModifiers.Shift, "CTRL+SHIFT+a")]
    [InlineData(VirtualKeys.F1 + 11, HotkeyModifiers.Super, "LOGO+F12")]
    [InlineData(VirtualKeys.D0 + 5, HotkeyModifiers.Alt, "ALT+5")]
    [InlineData(VirtualKeys.NumPad0 + 3, HotkeyModifiers.None, "KP_3")]
    [InlineData(VirtualKeys.PrintScreen, HotkeyModifiers.Shift, "SHIFT+Print")]
    [InlineData(0x2A, HotkeyModifiers.None, "Print")] // saved by builds that stored Avalonia's Print key as VK_PRINT
    public void XKeyMap_FormatsPortalTriggers(int key, HotkeyModifiers modifiers, string expected)
    {
        Assert.Equal(expected, Linux.Native.XKeyMap.ToShortcutTrigger(new PlatformHotkey(key, modifiers)));
    }

    [Theory]
    [InlineData(VirtualKeys.D0 + 1, HotkeyModifiers.Control | HotkeyModifiers.Shift, "CTRL+exclam")]
    [InlineData(VirtualKeys.D0 + 4, HotkeyModifiers.Control | HotkeyModifiers.Shift, "CTRL+dollar")]
    [InlineData(VirtualKeys.D0, HotkeyModifiers.Shift, "parenright")]
    [InlineData(VirtualKeys.OemMinus, HotkeyModifiers.Control | HotkeyModifiers.Shift, "CTRL+underscore")]
    [InlineData(VirtualKeys.A, HotkeyModifiers.Control | HotkeyModifiers.Shift, "CTRL+SHIFT+a")]
    [InlineData(VirtualKeys.PrintScreen, HotkeyModifiers.Control | HotkeyModifiers.Shift, "CTRL+SHIFT+Print")]
    [InlineData(VirtualKeys.D0 + 1, HotkeyModifiers.Control, "CTRL+1")]
    public void XKeyMap_ConsumesShiftForShiftedSymbolsWhenRequestedForKde(int key, HotkeyModifiers modifiers, string expected)
    {
        Assert.Equal(expected, Linux.Native.XKeyMap.ToShortcutTrigger(new PlatformHotkey(key, modifiers), consumeShiftForSymbols: true));
    }

    [Fact]
    public void XKeyMap_MapsPrintScreen()
    {
        Assert.True(Linux.Native.XKeyMap.TryGetKeysym(VirtualKeys.PrintScreen, out uint keysym, out string name));
        Assert.Equal(0xFF61u, keysym);
        Assert.Equal("Print", name);
        Assert.False(Linux.Native.XKeyMap.TryGetKeysym(0, out _, out _));
    }

    [Fact]
    public void EscapeBody_EscapesMarkup()
    {
        Assert.Equal("a &lt;b&gt; &amp; c", FreedesktopNotificationService.EscapeBody("a <b> & c"));
    }
}

public class UnityLauncherTaskbarTests
{
    [Fact]
    public void PropertiesCarryProgressAndVisibility()
    {
        var properties = UnityLauncherTaskbarService.CreateProperties(0.5, true);

        Assert.Equal(0.5, properties["progress"].GetDouble());
        Assert.True(properties["progress-visible"].GetBool());
    }

    [Fact]
    public void ZeroMaximumIsIgnored()
    {
        // Must not divide by zero or throw, with or without a session bus.
        new UnityLauncherTaskbarService().SetProgressValue(5, 0);
    }
}

public class WindowDetailsTests
{
    [Fact]
    public void ClientBoundsAreInClientCoordinates()
    {
        Assert.Equal(new PlatformRectangle(0, 0, 800, 600), LinuxWindowManagementService.ToClientCoordinates(new PlatformRectangle(-1920, 40, 800, 600)));
        Assert.Null(LinuxWindowManagementService.ToClientCoordinates(null));
    }
}

public class XcursorGraphicsTests
{
    [Fact]
    public void EveryCursorHasNames()
    {
        foreach (SystemCursor cursor in Enum.GetValues<SystemCursor>())
        {
            Assert.NotEmpty(XcursorGraphicsService.GetCursorNames(cursor));
        }
    }

    [Fact]
    public void PremultipliedArgbBecomesStraightBgra()
    {
        // Opaque red, half transparent white (premultiplied 0x80), fully transparent.
        PixelBuffer buffer = XcursorGraphicsService.FromPremultipliedArgb([0xFFFF0000, 0x80808080, 0x00000000], 3, 1);

        Assert.Equal(new byte[] { 0, 0, 255, 255, 255, 255, 255, 128, 0, 0, 0, 0 }, buffer.Pixels);
    }

    [Fact]
    public void LoadsArrowFromInstalledTheme()
    {
        XcursorGraphicsService service = new XcursorGraphicsService(null, "32");

        if (!OperatingSystem.IsLinux() || !service.CursorSupport.IsSupported)
        {
            return;
        }

        SystemCursorImage? arrow = service.GetSystemCursor(SystemCursor.Arrow);

        // A machine without any cursor theme has no arrow; when there is one, it has pixels and a hotspot inside it.
        if (arrow != null)
        {
            Assert.InRange(arrow.Hotspot.X, 0, arrow.Image.Width - 1);
            Assert.InRange(arrow.Hotspot.Y, 0, arrow.Image.Height - 1);
            Assert.Contains(arrow.Image.Pixels.Where((_, i) => i % 4 == 3), alpha => alpha != 0);

            string? dump = Environment.GetEnvironmentVariable("SHAREX_CURSOR_DUMP");
            if (!string.IsNullOrEmpty(dump))
            {
                foreach (SystemCursor cursor in Enum.GetValues<SystemCursor>())
                {
                    SystemCursorImage? image = service.GetSystemCursor(cursor);
                    if (image != null) File.WriteAllBytes(Path.Combine(dump, cursor + ".png"), PngCodec.Encode(image.Image));
                }
            }
        }
    }
}

public class GrimRegionTests
{
    private static readonly ScreenInfo[] Screens =
    [
        new ScreenInfo("DP-1", "DP-1", new PlatformRectangle(0, 0, 3072, 1728), new PlatformRectangle(0, 0, 3072, 1728), true, 1.25),
        new ScreenInfo("HDMI-A-1", "HDMI-A-1", new PlatformRectangle(3072, 0, 1920, 1080), new PlatformRectangle(3072, 0, 1920, 1080), false, 1)
    ];

    [Fact]
    public void PartlyVisibleWindowIsClipped() =>
        Assert.Equal(new PlatformRectangle(0, 100, 300, 200), LinuxScreenCaptureService.ClipToScreens(new PlatformRectangle(-100, 100, 400, 200), Screens));

    [Fact]
    public void WindowOffEveryScreenIsNothingToCapture() =>
        Assert.Throws<ArgumentException>(() => LinuxScreenCaptureService.ClipToScreens(new PlatformRectangle(-25600, -25600, 640, 640), Screens));

    [Fact]
    public void UnknownLayoutPassesThrough() =>
        Assert.Equal(new PlatformRectangle(-5, -5, 10, 10), LinuxScreenCaptureService.ClipToScreens(new PlatformRectangle(-5, -5, 10, 10), []));
}

public class WaylandRecordingTests
{
    [Fact]
    public void WfRecorderFeedsFFmpegThroughThePipe()
    {
        ScreenRecordingRequest request = new ScreenRecordingRequest { Region = new PlatformRectangle(10, 20, 301, 201), FrameRate = 30 };

        FFmpegVideoInput input = LinuxScreenRecordingService.CreateWfRecorderInput(request, "/run/user/1000/rec.mkv", new PlatformRectangle(0, 0, 3072, 1728));

        Assert.Equal("wf-recorder", input.Device);
        Assert.Equal("-thread_queue_size 1024 -f matroska -i \"/run/user/1000/rec.mkv\"", input.InputArguments);
        Assert.Equal(["crop=trunc(iw/2)*2:trunc(ih/2)*2"], input.VideoFilters);
        Assert.IsType<WfRecorderSource>(input.Source);
    }

    [Fact]
    public void WfRecorderRecordsTheEvenRegionLosslessly()
    {
        IReadOnlyList<string> arguments = WfRecorderSource.CreateArguments("/tmp/p.mkv", new PlatformRectangle(10, 20, 300, 200), 30);

        Assert.Equal(["-g", "10,20 300x200", "-r", "30", "-c", "libx264", "-p", "preset=ultrafast", "-p", "qp=0", "-x", "yuv444p",
            "-m", "matroska", "-y", "-f", "/tmp/p.mkv"], arguments);
    }

    [Fact]
    public void WholeDesktopWhenNoRegion()
    {
        FFmpegVideoInput input = LinuxScreenRecordingService.CreateWfRecorderInput(new ScreenRecordingRequest(), "/tmp/p.mkv", new PlatformRectangle(0, 0, 3072, 1728));

        Assert.Contains("0,0 3072x1728", ((WfRecorderSource)input.Source!).ToString() + string.Join(" ", typeof(WfRecorderSource)
            .GetField("arguments", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(input.Source) as IReadOnlyList<string> ?? []));
    }
}

public class HyprlandOptionTests
{
    [Theory]
    [InlineData("{\"option\": \"xwayland:force_zero_scaling\", \"bool\": true, \"set\": true}", true)]
    [InlineData("{\"option\": \"xwayland:force_zero_scaling\", \"int\": 0, \"set\": false}", false)]
    [InlineData("{\"option\": \"xwayland:force_zero_scaling\", \"int\": 1}", true)]
    [InlineData("{\"option\": \"x\"}", null)]
    public void ReadsBooleanOption(string json, bool? expected)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        Assert.Equal(expected, LinuxWindowService.ParseHyprlandBoolOption(document.RootElement));
    }
}

public class LinuxDesktopWallpaperTests
{
    [UnixFact]
    public void LookupOnThisDesktopReturnsAnExistingFileOrNothing()
    {
        LinuxDesktopWallpaperService service = new LinuxDesktopWallpaperService(ShareX.Platform.Diagnostics.CommandRunner.Default);

        DesktopWallpaper? wallpaper = service.Support.IsSupported ? service.GetWallpaper() : null;

        if (wallpaper != null)
        {
            Assert.True(File.Exists(wallpaper.Path), wallpaper.Path);
        }
    }
}

public class FeatureReasonTests
{
    private static readonly PlatformInfo Hyprland = new PlatformInfo(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Hyprland, "Hyprland", false);

    [Fact]
    public void WindowsOnlyCaptureOptionsExplainWhy()
    {
        LinuxScreenCaptureService capture = new LinuxScreenCaptureService(Hyprland, new RecordingRunner("grim", "slurp"));

        Assert.True(capture.Support.IsSupported);
        Assert.Contains("only", capture.GetFeatureSupport(ScreenCaptureFeatures.TransparentWindow).Reason);
        Assert.Contains("HDR", capture.GetFeatureSupport(ScreenCaptureFeatures.HdrToneMapping).Reason);
        Assert.Contains("single window", capture.GetFeatureSupport(ScreenCaptureFeatures.Window).Reason);
    }

    [Fact]
    public void HyprlandWindowOperationsExplainWhatWaylandAllows()
    {
        LinuxWindowManagementService management = new LinuxWindowManagementService(new LinuxWindowService(Hyprland, new RecordingRunner("hyprctl")), new RecordingRunner("hyprctl"));

        Assert.True(management.GetSupport(WindowManagementFeature.Inspect).IsSupported);
        Assert.True(management.GetSupport(WindowManagementFeature.TopMost).IsSupported);
        Assert.Contains("opacity", management.GetSupport(WindowManagementFeature.Opacity).Reason);
        Assert.Contains("controls", management.GetSupport(WindowManagementFeature.ChildControls).Reason);
    }
}

public class HyprlandShortcutKeyBinderTests
{
    [Fact]
    public void HotkeysMapToHyprlandModifiersAndKeys()
    {
        Assert.True(ShareX.Platform.Linux.Desktop.HyprlandShortcutKeyBinder.TryGetKey(new PlatformHotkey(0x2C, HotkeyModifiers.Control | HotkeyModifiers.Shift), out int mask, out string key, out string combination));
        Assert.Equal(5, mask);
        Assert.Equal("Print", key);
        Assert.Equal("CTRL + SHIFT + Print", combination);
        Assert.Equal("CTRL SHIFT", ShareX.Platform.Linux.Desktop.HyprlandShortcutKeyBinder.ClassicModifiers(mask));
    }

    [Fact]
    public void ParsesMainSubmapKeyBinds()
    {
        string json = "[{\"modmask\":0,\"key\":\"PRINT\",\"submap\":\"\",\"mouse\":false},{\"modmask\":64,\"key\":\"mouse:272\",\"submap\":\"\",\"mouse\":true},{\"modmask\":4,\"key\":\"RETURN\",\"submap\":\"capture\",\"mouse\":false}]";

        Assert.Equal([new ShareX.Platform.Linux.Desktop.HyprlandShortcutKeyBinder.HyprlandBind(0, "PRINT", false)],
            ShareX.Platform.Linux.Desktop.HyprlandShortcutKeyBinder.ParseBinds(json, "sharex"));
    }

    [Fact]
    public void RecognisesBindsShareXLeftBehind()
    {
        string json = "[{\"modmask\":4,\"key\":\"Print\",\"dispatcher\":\"__lua\",\"arg\":\"287\",\"description\":\"ShareX: Capture region\"}," +
            "{\"modmask\":0,\"key\":\"Print\",\"dispatcher\":\"exec\",\"arg\":\"omarchy-cmd-screenshot\",\"description\":\"Screenshot\"}," +
            "{\"modmask\":1,\"key\":\"Print\",\"dispatcher\":\"global\",\"arg\":\"sharex:sharex-4\",\"description\":\"\"}]";

        Assert.Equal([true, false, true], ShareX.Platform.Linux.Desktop.HyprlandShortcutKeyBinder.ParseBinds(json, "sharex").Select(b => b.IsShareX));
        Assert.Equal("CTRL + SHIFT + Print", ShareX.Platform.Linux.Desktop.HyprlandShortcutKeyBinder.CombinationFor(5, "Print"));
    }

    [Fact]
    public void KeysTheConfigurationUsesAreInUse()
    {
        BindsRunner runner = new BindsRunner("[{\"modmask\":0,\"key\":\"PRINT\",\"submap\":\"\"}]");
        using ShareX.Platform.Linux.Desktop.HyprlandShortcutKeyBinder binder = new ShareX.Platform.Linux.Desktop.HyprlandShortcutKeyBinder(runner, "sharex");

        Assert.True(binder.IsInUse(new PlatformHotkey(0x2C, HotkeyModifiers.None)));
        Assert.False(binder.IsInUse(new PlatformHotkey(0x2C, HotkeyModifiers.Control)));
    }

    [Fact]
    public void LuaStringsAreEscaped() =>
        Assert.Equal("\"ShareX: \\\"x\\\" \\\\ y\"", ShareX.Platform.Linux.Desktop.HyprlandShortcutKeyBinder.Lua("ShareX: \"x\" \\ y"));

    private sealed class BindsRunner(string binds) : Diagnostics.ICommandRunner
    {
        public bool Exists(string command) => true;

        public System.Threading.Tasks.Task<Diagnostics.CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult(new Diagnostics.CommandResult(0, System.Text.Encoding.UTF8.GetBytes(arguments.Count > 0 && arguments[0] == "binds" ? binds : "ok"), ""));

        public System.Threading.Tasks.Task<int> RunForkingAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}

public class SwayHotkeyTests
{
    [Fact]
    public void SwayReloadEventRebindsRegisteredHotkeys()
    {
        Assert.True(ShareX.Platform.Linux.Desktop.SwayHotkeyService.IsReloadEvent("{\"change\":\"reload\",\"current\":null,\"old\":null}"));
        Assert.False(ShareX.Platform.Linux.Desktop.SwayHotkeyService.IsReloadEvent("{\"change\":\"focus\",\"current\":{},\"old\":null}"));
        Assert.False(ShareX.Platform.Linux.Desktop.SwayHotkeyService.IsReloadEvent("{\"change\":\"run\",\"binding\":{\"command\":\"nop sharex-1\"}}"));

        SwayTestRunner runner = new();
        using ShareX.Platform.Linux.Desktop.SwayHotkeyService service = new(runner, "/tmp/sharex-test-sway.sock", () => null);

        Assert.Equal(HotkeyRegistrationStatus.Registered, service.Register(7, new PlatformHotkey(0x70, HotkeyModifiers.Control)));
        runner.Calls.Clear();

        service.HandleEventLine("{\"change\":\"reload\",\"current\":null,\"old\":null}");

        Assert.Equal(new[] { "swaymsg bindsym --no-repeat Ctrl+F1 nop sharex-7" }, runner.Calls);
    }

    private sealed class SwayTestRunner : Diagnostics.ICommandRunner
    {
        public List<string> Calls { get; } = new();

        public bool Exists(string command) => command == "swaymsg";

        public System.Threading.Tasks.Task<Diagnostics.CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default)
        {
            Calls.Add(command + " " + string.Join(" ", arguments));
            string output = arguments.Count >= 2 && arguments[1] == "get_config" ? "{\"config\":\"\"}" : "[{\"success\":true}]";
            return System.Threading.Tasks.Task.FromResult(new Diagnostics.CommandResult(0, System.Text.Encoding.UTF8.GetBytes(output), ""));
        }

        public System.Threading.Tasks.Task<int> RunForkingAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    [Fact]
    public void HotkeysBecomeSwayCombinations() =>
        Assert.Equal("Ctrl+Shift+Print", ShareX.Platform.Linux.Desktop.SwayHotkeyService.ToCombination(new PlatformHotkey(0x2C, HotkeyModifiers.Control | HotkeyModifiers.Shift)));

    [Fact]
    public void ConfiguredBindsResolveVariablesAndAliases()
    {
        string config = System.Text.Json.JsonSerializer.Serialize(new { config = "set $mod Mod4\nbindsym $mod+Return exec foot\nbindsym --release Print exec grim\nbindsym Control+Alt+Delete exit\n" });

        HashSet<string> combinations = ShareX.Platform.Linux.Desktop.SwayHotkeyService.GetConfiguredCombinations(config);

        Assert.Contains("mod4+return", combinations);
        Assert.Contains("print", combinations);
        Assert.Contains(ShareX.Platform.Linux.Desktop.SwayHotkeyService.Normalize("Ctrl+Mod1+Delete"), combinations);
        Assert.DoesNotContain(ShareX.Platform.Linux.Desktop.SwayHotkeyService.Normalize("Ctrl+Print"), combinations);
    }

    [Theory]
    [InlineData("{\"change\":\"run\",\"binding\":{\"command\":\"nop sharex-3\"}}", 3)]
    [InlineData("{\"change\":\"run\",\"binding\":{\"command\":\"exec foot\"}}", null)]
    [InlineData("not json", null)]
    public void BindingEventsNameTheHotkey(string line, int? id) =>
        Assert.Equal(id, ShareX.Platform.Linux.Desktop.SwayHotkeyService.ParseBindingEvent(line));

    [Theory]
    [InlineData("[{\"success\": true}]", true)]
    [InlineData("[{\"success\": false, \"error\": \"x\"}]", false)]
    [InlineData(null, false)]
    public void CommandResults(string? output, bool success) =>
        Assert.Equal(success, ShareX.Platform.Linux.Desktop.SwayHotkeyService.IsSuccess(output));
}

public class LinuxDesktopKindTests
{
    [Theory]
    [InlineData(DisplayServer.X11, DesktopEnvironment.Gnome, ShareX.Platform.Linux.Desktop.LinuxDesktopKind.X11)]
    [InlineData(DisplayServer.Wayland, DesktopEnvironment.Hyprland, ShareX.Platform.Linux.Desktop.LinuxDesktopKind.Hyprland)]
    [InlineData(DisplayServer.Wayland, DesktopEnvironment.Sway, ShareX.Platform.Linux.Desktop.LinuxDesktopKind.Sway)]
    [InlineData(DisplayServer.Wayland, DesktopEnvironment.Kde, ShareX.Platform.Linux.Desktop.LinuxDesktopKind.Kde)]
    [InlineData(DisplayServer.Wayland, DesktopEnvironment.Xfce, ShareX.Platform.Linux.Desktop.LinuxDesktopKind.OtherWayland)]
    public void DesktopKindFollowsSession(DisplayServer server, DesktopEnvironment desktop, ShareX.Platform.Linux.Desktop.LinuxDesktopKind kind) =>
        Assert.Equal(kind, ShareX.Platform.Linux.Desktop.LinuxDesktop.GetKind(new PlatformInfo(OperatingSystemKind.Linux, server, desktop, desktop.ToString(), false)));
}

public class PortalRecordingTests
{
    private static readonly ShareX.Platform.Linux.DBus.ScreenCastStream Monitor =
        new(57, new PlatformPoint(0, 0), new PlatformSize(3072, 1728));

    [Fact]
    public void FullScreenUsesTheWholeEvenFrame() =>
        Assert.Equal(new PlatformRectangle(0, 0, 3840, 2160),
            ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.GetCrop(new ScreenRecordingRequest(), Monitor, new PlatformSize(3840, 2161)));

    [Fact]
    public void NonOverlappingRegionIsRejectedInsteadOfRecordingFullMonitor()
    {
        // Request targets a second monitor starting at x=3072 while the portal restored the primary monitor at x=0..3072.
        ScreenRecordingRequest request = new ScreenRecordingRequest { Region = new PlatformRectangle(3200, 100, 800, 600) };

        Assert.False(ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.TryGetCrop(request, Monitor, new PlatformSize(3840, 2160), out PlatformRectangle crop));
        Assert.Equal(PlatformRectangle.Empty, crop);
        Assert.Throws<InvalidOperationException>(() =>
            ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.GetCrop(request, Monitor, new PlatformSize(3840, 2160)));
    }

    [Fact]
    public void RegionIsScaledToStreamPixels()
    {
        // 125%: a 960x560 region at (320, 320) in compositor coordinates is 1200x700 stream pixels at (400, 400).
        ScreenRecordingRequest request = new ScreenRecordingRequest { Region = new PlatformRectangle(320, 320, 960, 560) };

        Assert.Equal(new PlatformRectangle(400, 400, 1200, 700),
            ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.GetCrop(request, Monitor, new PlatformSize(3840, 2160)));
    }

    [Fact]
    public void CropsAllThreePlanes()
    {
        // 4x4 I420: Y values 0..15, U 100..103, V 200..203.
        byte[] input = new byte[24];
        for (int i = 0; i < 16; i++) input[i] = (byte)i;
        for (int i = 0; i < 4; i++) { input[16 + i] = (byte)(100 + i); input[20 + i] = (byte)(200 + i); }
        byte[] output = new byte[6];

        ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.CropI420(input, new PlatformSize(4, 4), new PlatformRectangle(2, 2, 2, 2), output);

        Assert.Equal(new byte[] { 10, 11, 14, 15, 103, 203 }, output);
    }

    [Fact]
    public void ReadsNegotiatedFrameSize() =>
        Assert.Equal(new PlatformSize(3840, 2160), ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.ParseFrameSize(
            "/GstPipeline:pipeline0/GstPipeWireSrc:pipewiresrc0.GstPad:src: caps = video/x-raw, format=(string)BGRx, width=(int)3840, height=(int)2160, framerate=(fraction)0/1"));

    [Fact]
    public void PipelineWritesRawFramesAtTheFrameRate()
    {
        IReadOnlyList<string> arguments = ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.CreatePipelineArguments(57, new PlatformSize(1920, 1080), 30);

        Assert.Contains("path=57", arguments);
        Assert.Contains("video/x-raw,format=I420,width=1920,height=1080,framerate=30/1", arguments);
        Assert.Equal("fd=1", arguments[^1]);
    }

    [Fact]
    public void GStreamerI420LayoutMatchesRowStridePadding()
    {
        // 652x700: Y stride 652, UV width 326 aligned to 328 => 652*700 + 2*328*350 = 686,000 bytes (not 684,600 packed).
        var layout = ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.I420Layout.ForGStreamer(new PlatformSize(652, 700));

        Assert.Equal(652, layout.YStride);
        Assert.Equal(328, layout.UVStride);
        Assert.Equal(686000, layout.FrameSize);

        // Strip 2-byte UV padding on every row without shifting subsequent rows.
        byte[] padded = new byte[layout.FrameSize];
        for (int y = 0; y < 700; y++) padded[y * layout.YStride] = (byte)(y & 0xFF);
        for (int y = 0; y < 350; y++)
        {
            padded[layout.UOffset + y * layout.UVStride] = (byte)((y + 10) & 0xFF);
            padded[layout.UOffset + y * layout.UVStride + 326] = 0xEE; // padding sentinel
            padded[layout.VOffset + y * layout.UVStride] = (byte)((y + 20) & 0xFF);
            padded[layout.VOffset + y * layout.UVStride + 326] = 0xDD; // padding sentinel
        }

        byte[] packed = new byte[652 * 700 * 3 / 2];
        ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.CropI420(padded, new PlatformSize(652, 700), new PlatformRectangle(0, 0, 652, 700), packed);

        Assert.Equal((byte)(349 & 0xFF), packed[349 * 652]);
        Assert.Equal((byte)((349 + 10) & 0xFF), packed[652 * 700 + 349 * 326]);
        Assert.Equal((byte)((349 + 20) & 0xFF), packed[652 * 700 + 326 * 350 + 349 * 326]);
    }

    [Fact]
    public void PhysicalPixelRegionFromXWaylandIsNotScaledTwice()
    {
        // KDE 2560x1600 at 125%: portal stream reports logical 2048x1280 while XWayland Screen and Region are already 2560x1600.
        ShareX.Platform.Linux.DBus.ScreenCastStream kdeMonitor = new(57, new PlatformPoint(0, 0), new PlatformSize(2048, 1280));
        ScreenInfo xwaylandScreen = new("eDP-1", "Panel", new PlatformRectangle(0, 0, 2560, 1600), new PlatformRectangle(0, 0, 2560, 1600), true, 1.25);
        ScreenRecordingRequest request = new()
        {
            Region = new PlatformRectangle(1018, 478, 420, 508),
            Screen = xwaylandScreen
        };

        PlatformRectangle crop = ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.GetCrop(request, kdeMonitor, new PlatformSize(2560, 1600));

        Assert.Equal(new PlatformRectangle(1018, 478, 420, 508), crop);
    }

    [Fact]
    public void LogicalRegionFromNativeWaylandIsScaledOnce()
    {
        ShareX.Platform.Linux.DBus.ScreenCastStream kdeMonitor = new(57, new PlatformPoint(0, 0), new PlatformSize(2048, 1280));
        ScreenInfo waylandScreen = new("eDP-1", "Panel", new PlatformRectangle(0, 0, 2048, 1280), new PlatformRectangle(0, 0, 2048, 1280), true, 1.25);
        ScreenRecordingRequest request = new()
        {
            Region = new PlatformRectangle(800, 384, 336, 408),
            Screen = waylandScreen
        };

        PlatformRectangle crop = ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.GetCrop(request, kdeMonitor, new PlatformSize(2560, 1600));

        Assert.Equal(new PlatformRectangle(1000, 480, 420, 510), crop);
    }

    [Fact]
    public void OddCropOriginIsPreservedAndBgrxCropPreventsBorderChromaBleed()
    {
        ShareX.Platform.Linux.DBus.ScreenCastStream kdeMonitor = new(57, new PlatformPoint(0, 0), new PlatformSize(2048, 1280));
        ScreenInfo xwaylandScreen = new("eDP-1", "Panel", new PlatformRectangle(0, 0, 2560, 1600), new PlatformRectangle(0, 0, 2560, 1600), true, 1.25);
        ScreenRecordingRequest request = new()
        {
            Region = new PlatformRectangle(1175, 533, 200, 200),
            Screen = xwaylandScreen
        };

        Assert.Equal(new PlatformRectangle(1175, 533, 200, 200),
            ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.GetCrop(request, kdeMonitor, new PlatformSize(2560, 1600)));

        // 4x4 BGRx frame: outer 1px border is pure red (B=0,G=0,R=255), inner 2x2 at odd origin (1,1) is pure white (255,255,255).
        byte[] bgrx = new byte[4 * 4 * 4];
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                int i = (y * 4 + x) * 4;
                bool inside = x is 1 or 2 && y is 1 or 2;
                bgrx[i] = inside ? (byte)255 : (byte)0;     // B
                bgrx[i + 1] = inside ? (byte)255 : (byte)0; // G
                bgrx[i + 2] = 255;                          // R
                bgrx[i + 3] = 255;
            }
        }

        byte[] i420 = new byte[2 * 2 * 3 / 2];
        ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.CropBgrxToI420(bgrx, new PlatformSize(4, 4), new PlatformRectangle(1, 1, 2, 2), i420);

        // White interior must have Y=255 and neutral chroma U=128, V=128 with zero red border contamination.
        Assert.Equal(new byte[] { 255, 255, 255, 255, 128, 128 }, i420);
    }

    [Fact]
    public void SubRegionPipelineUsesVideoCropInBgrxOrFallsBackToBgrx()
    {
        IReadOnlyList<string> withCrop = ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.CreatePipelineArguments(
            57, new PlatformSize(2560, 1600), new PlatformRectangle(1175, 533, 200, 200), 60, useVideoCrop: true);
        Assert.Contains("videocrop", withCrop);
        Assert.Contains("left=1175", withCrop);
        Assert.Contains("right=1185", withCrop);
        Assert.Contains("top=533", withCrop);
        Assert.Contains("bottom=867", withCrop);
        Assert.Contains("video/x-raw,format=I420,width=200,height=200,framerate=60/1", withCrop);

        IReadOnlyList<string> withoutCrop = ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.CreatePipelineArguments(
            57, new PlatformSize(2560, 1600), new PlatformRectangle(1175, 533, 200, 200), 60, useVideoCrop: false);
        Assert.DoesNotContain("videocrop", withoutCrop);
        Assert.Contains("video/x-raw,format=BGRx,width=2560,height=1600,framerate=60/1", withoutCrop);
    }

    [Fact]
    public void Y4mCopyFlushesHeaderAndEveryCompleteFrameImmediately()
    {
        var layout = ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.I420Layout.ForGStreamer(new PlatformSize(4, 4));
        byte[] twoFrames = new byte[layout.FrameSize * 2];
        using MemoryStream input = new(twoFrames);
        using FlushCountingStream output = new();

        int framesWritten = 0;
        Assert.Throws<EndOfStreamException>(() =>
            ShareX.Platform.Linux.Desktop.PipeWireRecordingSource.CopyI420Frames(
                input, output, new PlatformSize(4, 4), new PlatformRectangle(0, 0, 4, 4), 30, () => framesWritten > 2));

        // 1 flush for YUV4MPEG2 header + 1 flush per frame = 3 flushes.
        Assert.Equal(3, output.FlushCount);
        Assert.StartsWith("YUV4MPEG2 W4 H4 F30:1", System.Text.Encoding.ASCII.GetString(output.ToArray()));
    }

    [Fact]
    public void PortalBackendUsesLiveWallclockTimestamps()
    {
        var backend = new ShareX.Platform.Linux.Desktop.PortalRecordingBackend(new RecordingRunner("gst-launch-1.0"), LinuxDistribution.Unknown);
        FFmpegVideoInput input = backend.CreateVideoInput(new ScreenRecordingRequest { FrameRate = 60 });
        try
        {
            Assert.True(input.UsesWallclockTimestamps);
            Assert.Contains("-use_wallclock_as_timestamps 1", input.InputArguments);
            Assert.Contains("-probesize 32", input.InputArguments);
            Assert.Contains("-analyzeduration 0", input.InputArguments);
            Assert.Contains("-f yuv4mpegpipe -i", input.InputArguments);
        }
        finally
        {
            input.Source?.Dispose();
        }
    }

    [Fact]
    public void LinuxRecordingServiceParsesPulseSourcesAndBuildsSyncedAudioArgs()
    {
        string pactlOutput =
            "58\talsa_output.pci.monitor\tPipeWire\tfloat32le 2ch 48000Hz\tSUSPENDED\n" +
            "62\talsa_input.pci.mic\tPipeWire\ts24-32le 2ch 48000Hz\tSUSPENDED\n" +
            "58\talsa_output.pci.monitor\tPipeWire\tfloat32le 2ch 48000Hz\tSUSPENDED\n";
        IReadOnlyList<FFmpegAudioSource> parsed = LinuxScreenRecordingService.ParsePulseAudioSources(pactlOutput);
        Assert.Equal(2, parsed.Count);
        Assert.Equal("alsa_output.pci.monitor", parsed[0].Value);
        Assert.Equal("pulse (alsa_output.pci.monitor)", parsed[0].Title);
        Assert.Equal("alsa_input.pci.mic", parsed[1].Value);

        PlatformInfo kde = new(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Kde, "KDE", false);
        ProbeRunner modernFfmpeg = new("ffmpeg", "-isync <sync ref>   Indicate the input index for sync reference\n");
        LinuxScreenRecordingService service = new(kde, modernFfmpeg, () => []);

        FFmpegAudioInput? synced = service.CreateAudioInput("@DEFAULT_MONITOR@", syncToWallclockVideo: true);
        Assert.NotNull(synced);
        Assert.Equal("-f pulse -isync 0 -i \"@DEFAULT_MONITOR@\"", synced!.InputArguments);
        Assert.Equal(["aresample=async=1:first_pts=0"], synced.AudioFilters);

        // Second call reuses the cached probe result.
        _ = service.CreateAudioInput("@DEFAULT_MONITOR@", syncToWallclockVideo: true);
        Assert.Equal(1, modernFfmpeg.CallCount);

        ProbeRunner olderFfmpeg = new("ffmpeg", "-accurate_seek   enable/disable accurate seeking\n");
        LinuxScreenRecordingService olderService = new(kde, olderFfmpeg, () => []);

        FFmpegAudioInput? olderSynced = olderService.CreateAudioInput("@DEFAULT_MONITOR@", syncToWallclockVideo: true);
        Assert.NotNull(olderSynced);
        Assert.Equal("-f pulse -i \"@DEFAULT_MONITOR@\"", olderSynced!.InputArguments);
        Assert.Equal(["aresample=async=1:first_pts=0"], olderSynced.AudioFilters);

        FFmpegAudioInput? unsynced = service.CreateAudioInput("@DEFAULT_SOURCE@", syncToWallclockVideo: false);
        Assert.NotNull(unsynced);
        Assert.Equal("-f pulse -i \"@DEFAULT_SOURCE@\"", unsynced!.InputArguments);
        Assert.Empty(unsynced.AudioFilters);
    }

    private sealed class ProbeRunner(string commandName, string output) : Diagnostics.ICommandRunner
    {
        public int CallCount { get; private set; }

        public bool Exists(string command) => command == commandName;

        public System.Threading.Tasks.Task<Diagnostics.CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default)
        {
            CallCount++;
            return System.Threading.Tasks.Task.FromResult(new Diagnostics.CommandResult(0, System.Text.Encoding.UTF8.GetBytes(output), ""));
        }

        public System.Threading.Tasks.Task<int> RunForkingAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FlushCountingStream : MemoryStream
    {
        public int FlushCount { get; private set; }

        public override void Flush()
        {
            FlushCount++;
            base.Flush();
        }
    }
}

public class PortalCaptureCropTests
{
    [Theory]
    // 125%: a 3840x2160 screenshot of a 3072x1728 layout.
    [InlineData(0, 0, 3072, 1728, 100, 200, 400, 300, 3840, 2160, 125, 250, 500, 375)]
    // Unscaled two-monitor layout starting left of zero.
    [InlineData(-1920, 0, 3840, 1080, -1920, 0, 1920, 1080, 3840, 1080, 0, 0, 1920, 1080)]
    // Partly outside the image is clipped.
    [InlineData(0, 0, 1000, 1000, 900, 900, 200, 200, 2000, 2000, 1800, 1800, 200, 200)]
    public void MapToPixels_ScalesFromLayoutToScreenshot(int lx, int ly, int lw, int lh, int ax, int ay, int aw, int ah, int pw, int ph,
        int ex, int ey, int ew, int eh)
    {
        PlatformRectangle mapped = ShareX.Platform.Linux.Desktop.PortalCaptureBackend.MapToPixels(new PlatformRectangle(ax, ay, aw, ah),
            new PlatformRectangle(lx, ly, lw, lh), new PlatformSize(pw, ph));

        Assert.Equal(new PlatformRectangle(ex, ey, ew, eh), mapped);
    }
}

public class RecordingDeviceActionTests
{
    [Theory]
    [InlineData(RecordingDeviceAction.ListDirectShowDevices)]
    [InlineData(RecordingDeviceAction.InstallRecorderDevices)]
    public void Linux_ReportsDirectShowActionsUnsupportedEvenWhenRecordingWorks(RecordingDeviceAction action)
    {
        PlatformInfo x11 = new PlatformInfo(OperatingSystemKind.Linux, DisplayServer.X11, DesktopEnvironment.Xfce, "XFCE", false);
        LinuxScreenRecordingService service = new LinuxScreenRecordingService(x11, new RecordingRunner("ffmpeg"), () => []);

        Assert.True(service.Support.IsSupported);
        FeatureSupport support = service.GetDeviceActionSupport(action);
        Assert.False(support.IsSupported);
        Assert.False(string.IsNullOrWhiteSpace(support.Reason));
    }
}

public class X11MouseHookTests
{
    [Fact]
    public void GetButtonChanges_ReportsPressesAndReleasesPerButton()
    {
        const uint left = 1 << 8, middle = 1 << 9, right = 1 << 10;
        PlatformPoint at = new PlatformPoint(5, 6);

        GlobalMouseButtonEvent[] pressed = X11MouseHook.GetButtonChanges(0, left | right, at, 42).ToArray();
        GlobalMouseButtonEvent[] released = X11MouseHook.GetButtonChanges(left | right, right | middle, at, 43).ToArray();

        Assert.Equal([new GlobalMouseButtonEvent(GlobalMouseButton.Primary, true, at, 42), new GlobalMouseButtonEvent(GlobalMouseButton.Secondary, true, at, 42)], pressed);
        Assert.Equal([new GlobalMouseButtonEvent(GlobalMouseButton.Primary, false, at, 43), new GlobalMouseButtonEvent(GlobalMouseButton.Middle, true, at, 43)], released);
        Assert.Empty(X11MouseHook.GetButtonChanges(right, right | (1 << 0), at, 44));
    }

    [Fact]
    public void Wayland_ReportsHookAndOverlayUnsupported()
    {
        PlatformInfo hyprland = new PlatformInfo(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Hyprland, "Hyprland", false);

        Assert.False(new LinuxInputService(hyprland, new RecordingRunner()).MouseHookSupport.IsSupported);
        Assert.False(new LinuxWindowService(hyprland, new RecordingRunner()).OverlaySupport.IsSupported);
    }
}

public class LinuxDesktopIconsTests
{
    [Fact]
    public void DesktopIcons_AreReportedUnsupportedAndNeverChanged()
    {
        RecordingRunner runner = new RecordingRunner();
        LinuxShellService shell = new LinuxShellService(runner);

        Assert.False(shell.DesktopIconsSupport.IsSupported);
        Assert.False(string.IsNullOrWhiteSpace(shell.DesktopIconsSupport.Reason));
        Assert.Null(shell.AreDesktopIconsVisible());
        Assert.False(shell.SetDesktopIconsVisible(false));
    }
}

public class FileMediaSupportTests
{
    private static readonly PlatformInfo Gnome = new PlatformInfo(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Gnome, "GNOME", false);

    [Fact]
    public void VideoTools_FollowFFmpegNotRecordingSupport()
    {
        string chosen = Path.Combine(Path.GetTempPath(), "sharex-ffmpeg-" + Guid.NewGuid().ToString("N"));

        Assert.True(new LinuxScreenRecordingService(Gnome, new RecordingRunner("ffmpeg"), () => []).GetFileMediaSupport("").IsSupported);
        FeatureSupport missing = new LinuxScreenRecordingService(Gnome, new RecordingRunner(), () => []).GetFileMediaSupport(chosen);
        Assert.False(missing.IsSupported);
        Assert.Contains("ffmpeg", missing.Reason, StringComparison.OrdinalIgnoreCase);

        File.WriteAllText(chosen, "");
        try
        {
            Assert.True(new LinuxScreenRecordingService(Gnome, new RecordingRunner(), () => []).GetFileMediaSupport(chosen).IsSupported);
        }
        finally
        {
            File.Delete(chosen);
        }
    }
}

public class TrayIconAreaTests
{
    [Fact]
    public void IconArea_FollowsTheTrayHostAfterTheRecheckInterval()
    {
        long now = 0;
        bool hostRunning = true;
        int checks = 0;
        UnsupportedTrayService tray = new UnsupportedTrayService(() =>
        {
            checks++;
            return hostRunning ? FeatureSupport.Supported : FeatureSupport.NotSupported("No tray area.");
        }, () => now);

        Assert.True(tray.IconAreaSupport.IsSupported);
        hostRunning = false;
        now += 1000;
        Assert.True(tray.IconAreaSupport.IsSupported);
        Assert.Equal(1, checks);

        now += (long)UnsupportedTrayService.IconAreaRecheck.TotalMilliseconds;
        Assert.False(tray.IconAreaSupport.IsSupported);
        hostRunning = true;
        now += (long)UnsupportedTrayService.IconAreaRecheck.TotalMilliseconds;
        Assert.True(tray.IconAreaSupport.IsSupported);
        Assert.Equal(3, checks);
        Assert.True(new UnsupportedTrayService().IconAreaSupport.IsSupported);
    }
}

public class KWinWindowPlacementTests
{
    [Fact]
    public void BuildScript_EmbedsWindowAndCoordinates()
    {
        string script = ShareX.Platform.Linux.Desktop.KWinWindowPlacement.BuildScript(1234, "Region \"capture\"",
            new PlatformRectangle(0, 0, 3840, 1080), new PlatformRectangle(-10, 0, 3850, 1080));

        Assert.Contains("const pid=1234;", script);
        Assert.Contains("const caption=\"Region \\u0022capture\\u0022\";", script);
        Assert.Contains("const target={x:0,y:0,w:3840,h:1080};", script);
        Assert.Contains("const desktop={x:-10,y:0,w:3850,h:1080};", script);
        Assert.Contains("workspace.windowAdded.connect(place);", script);
    }

    [Fact]
    public void BuildScript_WithoutCaptionMatchesByProcess()
    {
        string script = ShareX.Platform.Linux.Desktop.KWinWindowPlacement.BuildScript(1, null,
            new PlatformRectangle(0, 0, 1, 1), new PlatformRectangle(0, 0, 1, 1));

        Assert.Contains("const caption=null;", script);
    }

    [LinuxPortalFact]
    public async Task RunScript_RunsItsOwnScriptWhenKWinReusesAScriptId()
    {
        ProcessStartInfo start = new ProcessStartInfo("/usr/bin/dbus-daemon")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add("--session");
        start.ArgumentList.Add("--nofork");
        start.ArgumentList.Add("--print-address=1");
        using Process daemon = Process.Start(start)!;

        try
        {
            string address = (await daemon.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)))!;
            using DBusConnection server = new DBusConnection(address);
            await server.ConnectAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            FakeKWinScripting kwin = new FakeKWinScripting();
            server.AddMethodHandler(kwin);
            await server.RequestNameAsync("org.kde.KWin").WaitAsync(TimeSpan.FromSeconds(5));
            using DBusConnection client = new DBusConnection(address);
            await client.ConnectAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

            // Two other scripts are loaded and the first is unloaded, so the next ID is the one the second still holds.
            kwin.Load("first");
            kwin.Load("second");
            kwin.Start();
            kwin.Unload("first");

            await ShareX.Platform.Linux.Desktop.KWinWindowPlacement.RunScriptAsync(client, "", TimeSpan.Zero)
                .WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Contains(kwin.Ran, name => name.StartsWith("sharex-place-", StringComparison.Ordinal));
            Assert.Equal(["second"], kwin.Loaded);
        }
        finally
        {
            if (!daemon.HasExited)
            {
                daemon.Kill();
            }

            await daemon.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    /// <summary>
    /// KWin's script bookkeeping (scripting.cpp): a new script takes the list size as its ID, the object path stays with whoever
    /// registered it first, and start runs every loaded script that is not running yet.
    /// </summary>
    private sealed class FakeKWinScripting : IPathMethodHandler
    {
        private readonly List<string> loaded = new();
        private readonly Dictionary<string, string> paths = new();

        public string Path => "/Scripting";
        public bool HandlesChildPaths => true;
        public List<string> Ran { get; } = new();
        public IReadOnlyList<string> Loaded => loaded;

        public int Load(string name)
        {
            int id = loaded.Count;
            paths.TryAdd("/Scripting/Script" + id, name);
            loaded.Add(name);
            return id;
        }

        public void Start()
        {
            foreach (string name in loaded)
            {
                Run(name);
            }
        }

        public void Unload(string name)
        {
            loaded.Remove(name);

            foreach (string path in paths.Where(x => x.Value == name).Select(x => x.Key).ToList())
            {
                paths.Remove(path);
            }
        }

        private void Run(string name)
        {
            if (!Ran.Contains(name))
            {
                Ran.Add(name);
            }
        }

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            Message request = context.Request;

            switch (request.MemberAsString)
            {
                case "loadScript":
                    Reader reader = request.GetBodyReader();
                    reader.ReadString();
                    int id = Load(reader.ReadString());
                    using (MessageWriter reply = context.CreateReplyWriter("i"))
                    {
                        reply.WriteInt32(id);
                        context.Reply(reply.CreateMessage());
                    }
                    return ValueTask.CompletedTask;
                case "unloadScript":
                    Unload(request.GetBodyReader().ReadString());
                    break;
                case "start":
                    Start();
                    break;
                case "run" when paths.TryGetValue(request.PathAsString!, out string? name):
                    Run(name);
                    break;
                default:
                    context.ReplyUnknownMethodError();
                    return ValueTask.CompletedTask;
            }

            using (MessageWriter reply = context.CreateReplyWriter(null))
            {
                context.Reply(reply.CreateMessage());
            }

            return ValueTask.CompletedTask;
        }
    }
}

public class HyprlandWindowPlacementTests
{
    [Fact]
    public void MoveWindow_UsesAbsoluteLuaDispatcherAndClassicMoveWindowPixel()
    {
        ScriptedRunner luaRunner = new ScriptedRunner();
        luaRunner.Respond("hyprctl eval return true", "ok\n");
        luaRunner.Respond("hyprctl dispatch hl.dsp.window.move({ window = \"address:0x55a4\", x = 0, y = 0, relative = false })", "ok\n");
        ShareX.Platform.Linux.Desktop.HyprlandDispatcher luaDispatcher = new(new ShareX.Platform.Linux.Desktop.CompositorCommands(luaRunner));

        Assert.True(luaDispatcher.MoveWindow(0x55a4, new PlatformPoint(0, 0)));

        ScriptedRunner classicRunner = new ScriptedRunner();
        classicRunner.Respond("hyprctl eval return true", "invalid dispatcher\n");
        classicRunner.Respond("hyprctl dispatch movewindowpixel exact -1920 0,address:0x55a4", "ok\n");
        ShareX.Platform.Linux.Desktop.HyprlandDispatcher classicDispatcher = new(new ShareX.Platform.Linux.Desktop.CompositorCommands(classicRunner));

        Assert.True(classicDispatcher.MoveWindow(0x55a4, new PlatformPoint(-1920, 0)));
    }

    [Fact]
    public void SendShortcut_UsesLuaDispatcherAndClassicSendShortcut()
    {
        PlatformInfo hyprland = new(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Hyprland, "Hyprland", false);

        ScriptedRunner luaRunner = new ScriptedRunner();
        luaRunner.Respond("hyprctl eval return true", "ok\n");
        luaRunner.Respond("hyprctl dispatch hl.dsp.send_shortcut({ mods = \"\", key = \"Page_Down\", window = \"activewindow\" })", "ok\n");
        LinuxInputService luaInput = new(hyprland, luaRunner);

        Assert.True(luaInput.SendKeyPress(0x22)); // VK_NEXT / Page_Down

        ScriptedRunner classicRunner = new ScriptedRunner();
        classicRunner.Respond("hyprctl eval return true", "invalid dispatcher\n");
        classicRunner.Respond("hyprctl dispatch sendshortcut , Page_Down, activewindow", "ok\n");
        LinuxInputService classicInput = new(hyprland, classicRunner);

        Assert.True(classicInput.SendKeyPress(0x22));
    }

    [Fact]
    public void TryParseOpenWindowAddress_ParsesHexAddressFromSocketEvent()
    {
        Assert.True(ShareX.Platform.Linux.Desktop.HyprlandWindowPlacement.TryParseOpenWindowAddress(
            "openwindow>>55a494bb3c90,1,ShareX,Region capture", out long address));
        Assert.Equal(0x55a494bb3c90, address);
        Assert.False(ShareX.Platform.Linux.Desktop.HyprlandWindowPlacement.TryParseOpenWindowAddress("closewindow>>55a494bb3c90", out _));
        Assert.False(ShareX.Platform.Linux.Desktop.HyprlandWindowPlacement.TryParseOpenWindowAddress("openwindow>>,1,ShareX,Region capture", out _));
    }

    [Fact]
    public void TryPlaceExisting_MovesOnlyClampedRegionOverlayToVirtualDesktopTopLeft()
    {
        const string clientsJson = """
            [
              { "address": "0x1111", "mapped": true, "pid": 4242, "xwayland": true, "floating": false, "title": "ShareX", "at": [100, 100], "size": [900, 720] },
              { "address": "0x2222", "mapped": true, "pid": 4242, "xwayland": true, "floating": true, "title": "Region capture", "at": [-1920, -56], "size": [3200, 1080] }
            ]
            """;

        ScriptedRunner runner = new ScriptedRunner();
        runner.Respond("hyprctl clients -j", clientsJson);
        runner.Respond("hyprctl eval return true", "ok\n");
        runner.Respond("hyprctl dispatch hl.dsp.window.move({ window = \"address:0x2222\", x = 0, y = 0, relative = false })", "ok\n");

        ShareX.Platform.Linux.Desktop.CompositorCommands commands = new(runner);
        ShareX.Platform.Linux.Desktop.HyprlandDispatcher dispatcher = new(commands);

        Assert.True(ShareX.Platform.Linux.Desktop.HyprlandWindowPlacement.TryPlaceExisting(
            commands, dispatcher, 4242, "Region capture", new PlatformPoint(0, 0)));
        Assert.Contains("hyprctl dispatch hl.dsp.window.move({ window = \"address:0x2222\", x = 0, y = 0, relative = false })", runner.Calls);
        Assert.DoesNotContain(runner.Calls, c => c.Contains("0x1111", StringComparison.Ordinal));
    }

    [Fact]
    public void TryPlaceExisting_SkipsMoveWhenAlreadyAtTarget()
    {
        const string clientsJson = """
            [
              { "address": "0x2222", "mapped": true, "pid": 4242, "xwayland": true, "floating": true, "title": "Region capture", "at": [0, 0], "size": [3200, 1080] }
            ]
            """;

        ScriptedRunner runner = new ScriptedRunner();
        runner.Respond("hyprctl clients -j", clientsJson);

        ShareX.Platform.Linux.Desktop.CompositorCommands commands = new(runner);
        ShareX.Platform.Linux.Desktop.HyprlandDispatcher dispatcher = new(commands);

        Assert.True(ShareX.Platform.Linux.Desktop.HyprlandWindowPlacement.TryPlaceExisting(
            commands, dispatcher, 4242, "Region capture", new PlatformPoint(0, 0)));
        Assert.DoesNotContain(runner.Calls, c => c.StartsWith("hyprctl dispatch", StringComparison.Ordinal));
    }

    private sealed class ScriptedRunner : Diagnostics.ICommandRunner
    {
        private readonly Dictionary<string, string> responses = new(StringComparer.Ordinal);

        public List<string> Calls { get; } = new();

        public void Respond(string commandLine, string stdout) => responses[commandLine] = stdout;

        public bool Exists(string command) => command == "hyprctl";

        public System.Threading.Tasks.Task<Diagnostics.CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default)
        {
            string line = command + " " + string.Join(" ", arguments);
            Calls.Add(line);
            return responses.TryGetValue(line, out string? stdout)
                ? System.Threading.Tasks.Task.FromResult(new Diagnostics.CommandResult(0, System.Text.Encoding.UTF8.GetBytes(stdout), ""))
                : System.Threading.Tasks.Task.FromResult(new Diagnostics.CommandResult(1, [], "unexpected: " + line));
        }

        public System.Threading.Tasks.Task<int> RunForkingAsync(string command, IReadOnlyList<string> arguments, byte[]? standardInput = null,
            TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}

public class TrayHostMonitorLockTests
{
    [Fact]
    public void TrayHostMonitor_StartsGracePeriodAfterUnlockEvenAfterLongGap()
    {
        bool host = true, locked = false;
        DateTime time = new DateTime(2026, 11, 17, 22, 0, 0, DateTimeKind.Utc);
        Linux.Desktop.TrayHostMonitor monitor = new Linux.Desktop.TrayHostMonitor(() => host, () => locked, () => time, TimeSpan.FromSeconds(20));
        Assert.True(monitor.IsHostAvailable());

        // Lock screen appears and GNOME disables the AppIndicator extension.
        host = false;
        locked = true;
        Assert.True(monitor.IsHostAvailable());

        // Laptop suspends for two hours, then wakes and the user authenticates before the extension re-enables.
        time = time.AddHours(2);
        locked = false;
        Assert.True(monitor.IsHostAvailable());

        // Grace window starts at unlock, not before suspend.
        time = time.AddSeconds(10);
        Assert.True(monitor.IsHostAvailable());

        host = true;
        Assert.True(monitor.IsHostAvailable());
    }

    [LinuxFact]
    public void DBusSession_LogindLockCheckRunsCleanly()
    {
        // Verifies the system bus query for org.freedesktop.login1 LockedHint runs without throwing.
        _ = ShareX.Platform.Linux.DBus.DBusSession.IsLogindSessionLocked();
    }
}

public class X11WaylandSafetyTests
{
    [Theory]
    [InlineData(0UL, true)]
    [InlineData(1UL, true)]
    [InlineData(0x200001UL, false)]
    public void IsInvalidWindowHandle_UnsignedRejectsZeroAndPointerRoot(ulong handle, bool expectedInvalid)
    {
        Assert.Equal(expectedInvalid, ShareX.Platform.Linux.Native.X11.IsInvalidWindowHandle((nuint)handle));
    }

    [Theory]
    [InlineData(-1L, true)]
    [InlineData(0L, true)]
    [InlineData(1L, true)]
    [InlineData(0x200001L, false)]
    public void IsInvalidWindowHandle_SignedRejectsNonPositiveAndPointerRoot(long handle, bool expectedInvalid)
    {
        Assert.Equal(expectedInvalid, ShareX.Platform.Linux.Native.X11.IsInvalidWindowHandle(handle));
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(0L)]
    [InlineData(1L)]
    public void WindowServices_RejectInvalidHandlesWithoutTouchingX11(long handle)
    {
        Linux.Desktop.X11WindowBackend backend = new();
        LinuxWindowService service = new(backend);

        Assert.False(service.RequestAttention(handle, 1));
        Assert.False(service.SetOverlayStyle(handle, clickThrough: true));
        Assert.False(service.SetWindowShape(handle, Array.Empty<PlatformRectangle>()));
        Assert.False(backend.ActivateWindow(handle));
        Assert.Null(backend.GetWindowBounds(handle));
        Assert.Null(backend.GetClientBounds(handle));
    }

    [Fact]
    public void WindowShape_SkipsX11CallsOnDefaultWaylandSessions()
    {
        PlatformInfo wayland = new(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Hyprland, "Hyprland", false);
        PlatformInfo x11 = new(OperatingSystemKind.Linux, DisplayServer.X11, DesktopEnvironment.Xfce, "XFCE", false);

        Assert.True(LinuxWindowService.ShouldSkipX11WindowShape(wayland, null));
        Assert.True(LinuxWindowService.ShouldSkipX11WindowShape(wayland, "0"));
        Assert.False(LinuxWindowService.ShouldSkipX11WindowShape(wayland, "1"));
        Assert.False(LinuxWindowService.ShouldSkipX11WindowShape(wayland, "true"));
        Assert.False(LinuxWindowService.ShouldSkipX11WindowShape(x11, null));
        Assert.False(LinuxWindowService.ShouldSkipX11WindowShape(null, null));

        string? previous = Environment.GetEnvironmentVariable("SHAREX_DISABLE_WAYLAND");
        try
        {
            Environment.SetEnvironmentVariable("SHAREX_DISABLE_WAYLAND", null);
            LinuxWindowService service = new(wayland, new RecordingRunner());
            Assert.False(service.SetOverlayStyle(0x12345, clickThrough: true));
            Assert.False(service.SetWindowShape(0x12345, [new PlatformRectangle(0, 0, 10, 10)]));
        }
        finally
        {
            Environment.SetEnvironmentVariable("SHAREX_DISABLE_WAYLAND", previous);
        }
    }

    [LinuxFact]
    public void X11Display_HandlesInvalidAndBogusWindowHandlesWithoutCrashing()
    {
        using ShareX.Platform.Linux.Native.X11Display? display = ShareX.Platform.Linux.Native.X11Display.TryOpen();
        if (display == null)
        {
            return;
        }

        nuint[] guardedHandles = [0, ShareX.Platform.Linux.Native.X11.PointerRoot];
        foreach (nuint handle in guardedHandles)
        {
            Assert.Null(display.GetWindowBounds(handle, includeFrame: true));
            Assert.Null(display.GetStringProperty(handle, "WM_NAME"));
            Assert.Empty(display.GetLongProperty(handle, "_NET_WM_PID", 1));
            Assert.False(display.SetInputShape(handle, Array.Empty<PlatformRectangle>()));
            Assert.False(display.ChangeWmState(handle, 1, "_NET_WM_STATE_DEMANDS_ATTENTION"));
            Assert.False(display.RequestActivation(handle));
        }

        const nuint bogusWindow = 0x7FFFFFFFu;
        Assert.Null(display.GetWindowBounds(bogusWindow, includeFrame: true));
        Assert.Null(display.GetStringProperty(bogusWindow, "WM_NAME"));
        Assert.Empty(display.GetLongProperty(bogusWindow, "_NET_WM_PID", 1));
        Assert.False(display.SetInputShape(bogusWindow, Array.Empty<PlatformRectangle>()));
    }
}
