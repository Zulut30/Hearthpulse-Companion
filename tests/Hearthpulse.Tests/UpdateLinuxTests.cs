using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Updates;

namespace Hearthpulse.Tests;

/// <summary>
/// How a macOS or Linux copy takes an update: an AppImage and a tar.gz install the player can write replace themselves
/// (checked against the published SHA-256, fail closed); a .deb/.rpm, the macOS .pkg and a root-owned tar.gz go to the
/// system installer or a manual step, and the player is told which. The sh helper runs for real only on Unix.
/// </summary>
[Collection(nameof(UpdateStagingCollection))]
public sealed class UpdateLinuxTests : IDisposable
{
    private readonly string _root = TestDataFolder.Scratch("hp-linux-update");
    private readonly List<string> _staged = [];

    public UpdateLinuxTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        foreach (var file in _staged)
        {
            File.Delete(file);
        }

        TestDataFolder.TryDelete(_root);
    }

    private string App => Path.Combine(_root, "hearthpulse", "app");

    [Theory]
    [InlineData(UpdateTarget.MacPackage, "", "app", true, false, nameof(UnixInstall.MacInstaller))]
    [InlineData(UpdateTarget.LinuxPackage, "deb", "app", true, false, nameof(UnixInstall.LinuxInstaller))]
    [InlineData(UpdateTarget.LinuxPackage, "rpm", "app", true, false, nameof(UnixInstall.LinuxInstaller))]
    [InlineData(UpdateTarget.LinuxPackage, "", "app", true, false, nameof(UnixInstall.Folder))]
    [InlineData(UpdateTarget.LinuxPackage, "", "app", false, false, nameof(UnixInstall.ArchiveByHand))]
    [InlineData(UpdateTarget.LinuxPackage, "", "Hearthpulse-0.15.0-linux-x64", true, false, nameof(UnixInstall.ArchiveByHand))]
    [InlineData(UpdateTarget.LinuxPackage, "", "app", true, true, nameof(UnixInstall.None))]
    [InlineData(UpdateTarget.WindowsInstalled, "", "app", true, false, nameof(UnixInstall.None))]
    public void Only_a_writable_tar_gz_app_folder_replaces_itself(UpdateTarget target, string flavor, string folderName, bool writable, bool portable,
        string expected)
    {
        var app = Path.Combine(_root, "hearthpulse", folderName);
        Assert.Equal(Enum.Parse<UnixInstall>(expected), UpdateService.UnixRoute(target, flavor, app + Path.DirectorySeparatorChar, appImage: null, portable, _ => writable));
    }

    [Theory]
    [InlineData(true, nameof(UnixInstall.AppImage))]
    [InlineData(false, nameof(UnixInstall.None))]
    public void An_appimage_replaces_itself_only_where_its_folder_is_writable(bool writable, string expected)
    {
        var image = Path.Combine(_root, "Apps", "Hearthpulse.AppImage");
        var asked = new List<string>();
        var route = UpdateService.UnixRoute(UpdateTarget.LinuxAppImage, string.Empty, "/tmp/.mount_x/usr/lib", image, portable: false, dir =>
        {
            asked.Add(dir);
            return writable;
        });

        Assert.Equal(Enum.Parse<UnixInstall>(expected), route);
        Assert.Equal(new[] { Path.Combine(_root, "Apps") }, asked);
        Assert.Equal(UnixInstall.None, UpdateService.UnixRoute(UpdateTarget.LinuxAppImage, string.Empty, "/x", appImage: null, portable: false, _ => true));
    }

    [Fact]
    public void Can_write_tells_a_writable_folder_from_a_missing_one()
    {
        Assert.True(UpdateService.CanWrite(_root));
        Assert.False(UpdateService.CanWrite(Path.Combine(_root, "missing")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Theory]
    [InlineData(nameof(UnixInstall.None), "Core.Update.ReadyAtExit")]
    [InlineData(nameof(UnixInstall.AppImage), "Core.Update.ReadyAtExit")]
    [InlineData(nameof(UnixInstall.Folder), "Core.Update.ReadyAtExit")]
    [InlineData(nameof(UnixInstall.LinuxInstaller), "Core.Update.ReadyLinuxPackage")]
    [InlineData(nameof(UnixInstall.MacInstaller), "Core.Update.ReadyMacPackage")]
    [InlineData(nameof(UnixInstall.ArchiveByHand), "Core.Update.ReadyArchive")]
    public void The_player_is_told_how_the_downloaded_update_installs(string route, string key)
    {
        var info = new UpdateInfo("99.0.0", "asset", "https://example.invalid/a", new string('0', 64));
        var text = UpdateService.ReadyText(info, Enum.Parse<UnixInstall>(route), "/opt/hearthpulse/app/");

        Assert.Equal(Loc.F(key, "99.0.0", "/opt/hearthpulse/app"), text);
        Assert.Contains("99.0.0", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(UpdateTarget.WindowsInstalled, nameof(UnixInstall.None), false, true, UpdateDelivery.AtExit)]
    [InlineData(UpdateTarget.WindowsPortable, nameof(UnixInstall.None), false, true, UpdateDelivery.AtExit)]
    [InlineData(UpdateTarget.WindowsPortable, nameof(UnixInstall.None), false, false, UpdateDelivery.NotifyOnly)]
    [InlineData(UpdateTarget.WindowsInstalled, nameof(UnixInstall.None), true, true, UpdateDelivery.NotifyOnly)]
    [InlineData(UpdateTarget.MacPackage, nameof(UnixInstall.MacInstaller), false, true, UpdateDelivery.SystemInstaller)]
    [InlineData(UpdateTarget.LinuxPackage, nameof(UnixInstall.LinuxInstaller), false, true, UpdateDelivery.SystemInstaller)]
    [InlineData(UpdateTarget.LinuxPackage, nameof(UnixInstall.ArchiveByHand), false, true, UpdateDelivery.SystemInstaller)]
    [InlineData(UpdateTarget.LinuxPackage, nameof(UnixInstall.Folder), false, true, UpdateDelivery.AtExit)]
    [InlineData(UpdateTarget.LinuxAppImage, nameof(UnixInstall.AppImage), false, true, UpdateDelivery.AtExit)]
    [InlineData(UpdateTarget.LinuxAppImage, nameof(UnixInstall.None), false, true, UpdateDelivery.NotifyOnly)]
    public void Each_copy_knows_whether_an_update_installs_at_exit_through_the_system_or_not_at_all(UpdateTarget target, string route, bool notifyOnly,
        bool installsItself, UpdateDelivery expected) =>
        Assert.Equal(expected, UpdateService.DeliveryFor(target, Enum.Parse<UnixInstall>(route), notifyOnly, installsItself));

    [Fact]
    public void The_appimage_is_replaced_only_by_the_published_file()
    {
        var image = Path.Combine(_root, "Hearthpulse.AppImage");
        File.WriteAllText(image, "old image");
        var staged = Path.Combine(_root, "staged.AppImage");
        File.WriteAllText(staged, "new image");

        Assert.False(UpdateService.ReplaceAppImage(staged, Sha256("something else"), image));
        Assert.Equal("old image", File.ReadAllText(image));

        Assert.True(UpdateService.ReplaceAppImage(staged, Sha256("new image"), image));
        Assert.Equal("new image", File.ReadAllText(image));
        Assert.Equal(new[] { "Hearthpulse.AppImage", "staged.AppImage" }, Directory.GetFiles(_root).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal));
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public void The_new_appimage_is_executable()
    {
        var image = Path.Combine(_root, "Hearthpulse.AppImage");
        File.WriteAllText(image, "old image");
        File.SetUnixFileMode(image, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        var staged = Path.Combine(_root, "staged");
        File.WriteAllText(staged, "new image");

        Assert.True(UpdateService.ReplaceAppImage(staged, Sha256("new image"), image));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.OtherRead,
            File.GetUnixFileMode(image));
    }

    [Fact]
    public void The_tar_gz_app_folder_is_unpacked_beside_the_installed_one()
    {
        Directory.CreateDirectory(App);
        File.WriteAllText(Path.Combine(App, "Hearthpulse"), "old");
        var archive = Path.Combine(_root, "update.tar.gz");
        var sha = TarGz(archive, PackageEntries("new"));

        var ready = UpdateService.PrepareFolder(archive, sha, App + Path.DirectorySeparatorChar);

        Assert.Equal(App + ".update-new", ready);
        Assert.Equal("new", File.ReadAllText(Path.Combine(ready!, "Hearthpulse")));
        Assert.True(File.Exists(Path.Combine(ready!, "lib", "Hearthpulse.Core.dll")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(App, "Hearthpulse")));
        Assert.False(Directory.Exists(App + ".update-unpack"));
    }

    [Fact]
    public void A_tar_gz_that_is_not_the_published_file_or_not_the_app_is_not_unpacked()
    {
        Directory.CreateDirectory(App);
        var archive = Path.Combine(_root, "update.tar.gz");
        TarGz(archive, PackageEntries("new"));
        Assert.Null(UpdateService.PrepareFolder(archive, Sha256("other"), App));

        var noApp = TarGz(archive, ("Hearthpulse-99.0.0-linux-x64/", null), ("Hearthpulse-99.0.0-linux-x64/README.txt", "hi"));
        Assert.Null(UpdateService.PrepareFolder(archive, noApp, App));

        var escape = TarGz(archive, [.. PackageEntries("new"), ("../escaped.txt", "x")]);
        Assert.Null(UpdateService.PrepareFolder(archive, escape, App));

        Assert.False(File.Exists(Path.Combine(_root, "hearthpulse", "escaped.txt")));
        Assert.False(File.Exists(Path.Combine(_root, "escaped.txt")));
        Assert.Equal(new[] { App }, Directory.GetDirectories(Path.Combine(_root, "hearthpulse")));
    }

    [Fact]
    public void The_helper_quotes_every_path_and_keeps_a_backup_until_the_new_folder_is_in_place()
    {
        var app = "/home/o'neil/My Apps/hearthpulse/app";
        var script = UpdateService.BuildUnixHelper(4242, app + "/", app + ".update-new", app + "/Hearthpulse", "/home/o'neil/.local/share/Hearthpulse/update-state/install-result.txt", 120);

        Assert.StartsWith("#!/bin/sh\n", script, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', script);
        Assert.Contains("pid=4242", script, StringComparison.Ordinal);
        Assert.Contains("app='/home/o'\\''neil/My Apps/hearthpulse/app'", script, StringComparison.Ordinal);
        Assert.Contains("old='/home/o'\\''neil/My Apps/hearthpulse/app.setup-backup'", script, StringComparison.Ordinal);
        Assert.Contains("'/home/o'\\''neil/My Apps/hearthpulse/app/Hearthpulse' &", script, StringComparison.Ordinal);
        Assert.True(script.IndexOf("mv \"$app\" \"$old\"", StringComparison.Ordinal) < script.IndexOf("mv \"$new\" \"$app\"", StringComparison.Ordinal));

        var relaunchOnly = UpdateService.BuildUnixHelper(4242, app, newDirectory: null, "/home/p/Hearthpulse.AppImage", resultFile: null, 120);
        Assert.DoesNotContain("mv ", relaunchOnly, StringComparison.Ordinal);
        Assert.Contains("'/home/p/Hearthpulse.AppImage' &", relaunchOnly, StringComparison.Ordinal);
    }

    [Fact]
    public void A_staged_appimage_is_put_in_place_and_the_next_start_counts_the_install()
    {
        var image = Path.Combine(_root, "Hearthpulse.AppImage");
        File.WriteAllText(image, "old image");
        var info = Staged("Hearthpulse-99.0.1-linux-x64.AppImage", "new image");
        var state = Path.Combine(_root, "state");

        Assert.True(UpdateService.ApplyStagedOnLinux(info, relaunch: false, "/tmp/.mount_hp/usr/lib", state, UnixInstall.AppImage, image));

        Assert.Equal("new image", File.ReadAllText(image));
        var report = InstallState.Take(state, "99.0.1", "/tmp/.mount_hp/usr/lib", DateTimeOffset.UtcNow, (_, _) => false);
        Assert.NotNull(report);
        Assert.True(report.Succeeded);
        Assert.Equal(0, report.ExitCode);
    }

    [Theory]
    [InlineData(nameof(UnixInstall.LinuxInstaller), "hearthpulse_99.0.1_amd64.deb")]
    [InlineData(nameof(UnixInstall.MacInstaller), "Hearthpulse-99.0.1-macOS-arm64.pkg")]
    [InlineData(nameof(UnixInstall.ArchiveByHand), "Hearthpulse-99.0.1-linux-x64.tar.gz")]
    [InlineData(nameof(UnixInstall.AppImage), "Hearthpulse-99.0.1-linux-x64.tar.gz")]
    [InlineData(nameof(UnixInstall.Folder), "Hearthpulse-99.0.1-linux-x64.AppImage")]
    public void A_package_for_the_system_installer_or_another_copy_is_not_applied(string route, string asset)
    {
        var image = Path.Combine(_root, "Hearthpulse.AppImage");
        File.WriteAllText(image, "old image");
        var info = Staged(asset, "new");
        var state = Path.Combine(_root, "state");

        Assert.False(UpdateService.ApplyStagedOnLinux(info, relaunch: false, App, state, Enum.Parse<UnixInstall>(route), image));

        Assert.Equal("old image", File.ReadAllText(image));
        Assert.False(File.Exists(Path.Combine(state, InstallState.PendingFile)));
    }

    [Fact]
    public void A_staged_file_that_changed_is_deleted_and_not_applied()
    {
        var image = Path.Combine(_root, "Hearthpulse.AppImage");
        File.WriteAllText(image, "old image");
        var info = Staged("Hearthpulse-99.0.1-linux-x64.AppImage", "new image") with { Sha256 = Sha256("what was published") };

        Assert.False(UpdateService.ApplyStagedOnLinux(info, relaunch: false, "/x", Path.Combine(_root, "state"), UnixInstall.AppImage, image));

        Assert.Equal("old image", File.ReadAllText(image));
        Assert.False(File.Exists(UpdateService.StagedPath(info)));
    }

    [UnixFact]
    public async Task The_helper_swaps_the_folders_once_the_app_has_exited()
    {
        var app = Path.Combine(_root, "it's here", "app");
        Directory.CreateDirectory(Path.Combine(app, "old-only"));
        File.WriteAllText(Path.Combine(app, "Hearthpulse"), "old");
        Directory.CreateDirectory(app + ".update-new");
        File.WriteAllText(Path.Combine(app + ".update-new", "Hearthpulse"), "new");
        Directory.CreateDirectory(app + ".setup-backup");
        var result = Path.Combine(_root, "state", "install-result.txt");

        await RunHelperAsync(UpdateService.BuildUnixHelper(await ExitedPidAsync(), app, app + ".update-new", relaunchExe: null, result, 5));

        Assert.Equal("new", File.ReadAllText(Path.Combine(app, "Hearthpulse")));
        Assert.False(Directory.Exists(Path.Combine(app, "old-only")));
        Assert.False(Directory.Exists(app + ".update-new"));
        Assert.False(Directory.Exists(app + ".setup-backup"));
        Assert.Equal("exit=0\nattempts=1\nbackup=1\nrestored=0\n", File.ReadAllText(result));
    }

    [UnixFact]
    public async Task Without_a_new_folder_the_helper_leaves_the_app_alone()
    {
        Directory.CreateDirectory(App);
        File.WriteAllText(Path.Combine(App, "Hearthpulse"), "old");
        var result = Path.Combine(_root, "state", "install-result.txt");

        await RunHelperAsync(UpdateService.BuildUnixHelper(await ExitedPidAsync(), App, App + ".update-new", relaunchExe: null, result, 5));

        Assert.Equal("old", File.ReadAllText(Path.Combine(App, "Hearthpulse")));
        Assert.Equal("exit=not_ready\nattempts=1\nbackup=0\nrestored=0\n", File.ReadAllText(result));
    }

    [UnixFact]
    public async Task A_staged_tar_gz_replaces_the_app_folder_after_exit_and_the_next_start_counts_it()
    {
        Directory.CreateDirectory(App);
        File.WriteAllText(Path.Combine(App, "Hearthpulse"), "old");
        var archive = Path.Combine(_root, "build.tar.gz");
        TarGz(archive, PackageEntries("new"));
        var info = Staged("Hearthpulse-99.0.1-linux-x64.tar.gz", File.ReadAllBytes(archive));
        var state = Path.Combine(_root, "state");

        Assert.True(UpdateService.ApplyStagedOnLinux(info, relaunch: false, App, state, UnixInstall.Folder, appImage: null, waitSeconds: 0));

        var pending = File.ReadAllText(Path.Combine(state, InstallState.PendingFile));
        var pid = System.Text.Json.JsonDocument.Parse(pending).RootElement.GetProperty("helperPid").GetInt32();
        await WaitForExitAsync(pid);
        Assert.Equal("new", File.ReadAllText(Path.Combine(App, "Hearthpulse")));
        var report = InstallState.Take(state, "99.0.1", App, DateTimeOffset.UtcNow, (_, _) => false);
        Assert.True(report!.Succeeded);
        Assert.Equal(0, report.ExitCode);
        Assert.Empty(Directory.GetFiles(state, "update-helper-*.sh"));
    }

    private static (string Name, string? Content)[] PackageEntries(string exe) =>
    [
        ("Hearthpulse-99.0.0-linux-x64/", null),
        ("Hearthpulse-99.0.0-linux-x64/app/", null),
        ("Hearthpulse-99.0.0-linux-x64/app/Hearthpulse", exe),
        ("Hearthpulse-99.0.0-linux-x64/app/lib/", null),
        ("Hearthpulse-99.0.0-linux-x64/app/lib/Hearthpulse.Core.dll", "dll"),
        ("Hearthpulse-99.0.0-linux-x64/install.sh", "#!/bin/sh\n"),
    ];

    /// <summary>Writes a tar.gz like installer/linux/build.sh makes; returns its SHA-256.</summary>
    private static string TarGz(string path, params (string Name, string? Content)[] entries)
    {
        using (var file = File.Create(path))
        using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
        {
            foreach (var (name, content) in entries)
            {
                var entry = new PaxTarEntry(content is null ? TarEntryType.Directory : TarEntryType.RegularFile, name)
                {
                    Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.OtherRead,
                };
                if (content is not null)
                {
                    entry.DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content));
                }

                tar.WriteEntry(entry);
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    }

    private UpdateInfo Staged(string asset, string content) => Staged(asset, Encoding.UTF8.GetBytes(content));

    /// <summary>A verified download waiting in AppPaths' updates folder, as the update loop leaves it.</summary>
    private UpdateInfo Staged(string asset, byte[] content)
    {
        var info = new UpdateInfo("99.0.1", asset, "https://example.invalid/" + asset, Convert.ToHexStringLower(SHA256.HashData(content)));
        var path = UpdateService.StagedPath(info);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        _staged.Add(path);
        return info;
    }

    private static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>The id of a process that has ended: the helper does not wait for it.</summary>
    private static async Task<int> ExitedPidAsync()
    {
        using var process = Process.Start(new ProcessStartInfo("/bin/sh", ["-c", "true"]) { UseShellExecute = false })!;
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        return process.Id;
    }

    private async Task RunHelperAsync(string script)
    {
        var path = Path.Combine(_root, "helper.sh");
        File.WriteAllText(path, script);
        using var process = Process.Start(new ProcessStartInfo("/bin/sh", [path]) { UseShellExecute = false })!;
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(File.Exists(path));
    }

    private static async Task WaitForExitAsync(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
    }
}
