using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Core.Updates;

/// <summary>How a downloaded update reaches a macOS or Linux copy.</summary>
internal enum UnixInstall
{
    /// <summary>Nothing is installed (Windows, a portable copy, an AppImage in a folder the player cannot write).</summary>
    None,

    /// <summary>The new AppImage replaces the file this copy runs from (a rename in its own folder).</summary>
    AppImage,

    /// <summary>A tar.gz install the player can write: the new app folder takes the old one's place at exit.</summary>
    Folder,

    /// <summary>A .deb or .rpm: the package goes to the system's software installer, which asks for the password.</summary>
    LinuxInstaller,

    /// <summary>The macOS .pkg: Installer.app installs it into /Applications with the password.</summary>
    MacInstaller,

    /// <summary>A tar.gz install in a folder only root can write (sudo ./install.sh): the archive is opened for a manual install.</summary>
    ArchiveByHand,
}

/// <summary>What happens to a downloaded update on this copy.</summary>
public enum UpdateDelivery
{
    /// <summary>It installs by itself when the app closes (Windows, a writable AppImage or tar.gz install).</summary>
    AtExit,

    /// <summary>"Update ready" opens it in the system installer or for a manual install (.pkg, .deb, .rpm, a root-owned tar.gz).</summary>
    SystemInstaller,

    /// <summary>Nothing is downloaded: the copy only tells that a new version is out (portable, read-only AppImage, a moved copy).</summary>
    NotifyOnly,
}

public static partial class UpdateService
{
    /// <summary>The longest the Linux helper waits for the app to close before it swaps the folder anyway.</summary>
    private const int UnixWaitSeconds = 120;

    /// <summary>
    /// What the player reads when an update is downloaded: "installs when you close Hearthpulse" where it does, and what
    /// to do where a system installer or a manual step has to take it.
    /// </summary>
    public static string ReadyText(UpdateInfo info) => ReadyText(info, RunningRoute.Value, AppContext.BaseDirectory);

    /// <summary>How a downloaded update reaches this copy, read once: text built on every read must not probe folders each time.</summary>
    private static readonly Lazy<UnixInstall> RunningRoute = new(() => OperatingSystem.IsWindows() ? UnixInstall.None : CurrentUnixRoute());

    private static readonly Lazy<UpdateDelivery> RunningDelivery = new(() => DeliveryFor(
        DetectTarget(), RunningRoute.Value, AppPaths.IsPortable || NotifyOnly, InstallsItself(DetectTarget(), AppContext.BaseDirectory, File.Exists)));

    /// <summary>What this copy does with a newer version when automatic updates are on (read once per run).</summary>
    public static UpdateDelivery Delivery => RunningDelivery.Value;

    internal static UpdateDelivery DeliveryFor(UpdateTarget target, UnixInstall route, bool notifyOnly, bool installsItself)
    {
        if (notifyOnly || !installsItself)
        {
            return UpdateDelivery.NotifyOnly;
        }

        return target switch
        {
            UpdateTarget.WindowsInstalled or UpdateTarget.WindowsPortable => UpdateDelivery.AtExit,
            _ => route switch
            {
                UnixInstall.AppImage or UnixInstall.Folder => UpdateDelivery.AtExit,
                UnixInstall.LinuxInstaller or UnixInstall.MacInstaller or UnixInstall.ArchiveByHand => UpdateDelivery.SystemInstaller,
                _ => UpdateDelivery.NotifyOnly,
            },
        };
    }

    internal static string ReadyText(UpdateInfo info, UnixInstall route, string appDirectory) => route switch
    {
        UnixInstall.LinuxInstaller => Loc.F("Core.Update.ReadyLinuxPackage", info.Version),
        UnixInstall.MacInstaller => Loc.F("Core.Update.ReadyMacPackage", info.Version),
        UnixInstall.ArchiveByHand => Loc.F("Core.Update.ReadyArchive", info.Version, TrimSeparators(appDirectory)),
        _ => Loc.F("Core.Update.ReadyAtExit", info.Version),
    };

    /// <summary>How this copy takes an update (<see cref="UnixRoute"/> for the running copy).</summary>
    internal static UnixInstall CurrentUnixRoute(string? appDirectory = null) =>
        UnixRoute(DetectTarget(), LinuxFlavor(), appDirectory ?? AppContext.BaseDirectory, AppImagePath(), AppPaths.IsPortable, CanWrite);

    /// <summary>
    /// How a macOS or Linux copy takes a downloaded update. An AppImage or a tar.gz install replaces itself only where
    /// the player can write: the image's folder; the app folder and the folder holding it. A tar.gz folder is swapped
    /// only when it is the "app" folder the tar.gz and install.sh make (it holds no data), never a portable copy.
    /// </summary>
    internal static UnixInstall UnixRoute(UpdateTarget target, string linuxFlavor, string appDirectory, string? appImage, bool portable,
        Func<string, bool> canWrite)
    {
        if (portable)
        {
            return UnixInstall.None;
        }

        var app = TrimSeparators(appDirectory);
        return target switch
        {
            UpdateTarget.MacPackage => UnixInstall.MacInstaller,
            UpdateTarget.LinuxAppImage => appImage is { Length: > 0 } && Path.GetDirectoryName(appImage) is { Length: > 0 } folder && canWrite(folder)
                ? UnixInstall.AppImage
                : UnixInstall.None,
            UpdateTarget.LinuxPackage when linuxFlavor is "deb" or "rpm" => UnixInstall.LinuxInstaller,
            UpdateTarget.LinuxPackage => Path.GetFileName(app) == "app" && Path.GetDirectoryName(app) is { Length: > 0 } parent
                                         && canWrite(parent) && canWrite(app)
                ? UnixInstall.Folder
                : UnixInstall.ArchiveByHand,
            _ => UnixInstall.None,
        };
    }

    /// <summary>True when a file can be created in <paramref name="directory"/> (it is removed again at once).</summary>
    internal static bool CanWrite(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, $".hearthpulse-write-{Guid.NewGuid():N}");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// The Linux install of a staged update. AppImage: the verified image replaces the running one now (a rename; the
    /// running copy keeps its mounted image) and, with <paramref name="relaunch"/>, a helper starts it once this process
    /// has exited. Folder: the tar.gz is checked and unpacked next to the app folder, and a helper swaps the folders
    /// after this process has exited, keeping the old one until the new one is in place. Anything else: false.
    /// </summary>
    /// <param name="waitSeconds">How long the helper waits for this process to exit (tests: 0).</param>
    internal static bool ApplyStagedOnLinux(UpdateInfo info, bool relaunch, string appDirectory, string state, UnixInstall route, string? appImage,
        int waitSeconds = UnixWaitSeconds)
    {
        var app = TrimSeparators(appDirectory);
        var fits = route switch
        {
            UnixInstall.AppImage => appImage is not null && info.AssetName.EndsWith(".AppImage", StringComparison.Ordinal),
            // The data folder must not be inside the folder that is moved away.
            UnixInstall.Folder => info.AssetName.EndsWith(".tar.gz", StringComparison.Ordinal) && !IsInside(AppPaths.Root, app),
            _ => false,
        };
        if (!fits || info.Sha256 is not { } sha256)
        {
            return false;
        }

        var staged = StagedPath(info);
        if (!File.Exists(staged) || !StagedFileMatches(info) || !MarkPending(state, info, helper: null))
        {
            return false;
        }

        if (route == UnixInstall.AppImage)
        {
            if (!ReplaceAppImage(staged, sha256, appImage!))
            {
                InstallState.ClearPending(state);
                return false;
            }

            WriteResult(state, "0");
            Diag.Info($"Update {info.Version}: {Path.GetFileName(appImage)} replaced; the new version runs from the next start.");
            if (relaunch)
            {
                StartUnixHelper(state, BuildUnixHelper(Environment.ProcessId, app, newDirectory: null, appImage, resultFile: null, waitSeconds));
            }

            return true;
        }

        var ready = PrepareFolder(staged, sha256, app);
        if (ready is null)
        {
            InstallState.ClearPending(state);
            return false;
        }

        var script = BuildUnixHelper(Environment.ProcessId, app, ready, relaunch ? Path.Combine(app, "Hearthpulse") : null,
            Path.Combine(state, InstallState.ResultFile), waitSeconds);
        if (StartUnixHelper(state, script) is not { } helper)
        {
            InstallState.ClearPending(state);
            TryDeleteDirectory(ready);
            return false;
        }

        MarkPending(state, info, helper);
        Diag.Info($"Update {info.Version} will replace {app} when Hearthpulse closes.");
        return true;
    }

    /// <summary>
    /// Puts the staged AppImage in place of <paramref name="image"/>: copied next to it while its SHA-256 is computed,
    /// made executable, renamed over the old file (atomic on one file system). A copy that is not the published file is
    /// deleted and the old image stays.
    /// </summary>
    internal static bool ReplaceAppImage(string staged, string sha256, string image)
    {
        var next = Path.Combine(Path.GetDirectoryName(image) ?? ".", "." + Path.GetFileName(image) + ".update-new");
        try
        {
            using (var source = new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var target = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[1 << 16];
                int read;
                while ((read = source.Read(buffer)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    target.Write(buffer, 0, read);
                }

                target.Flush(flushToDisk: true);
                if (Convert.ToHexStringLower(hash.GetHashAndReset()) != sha256)
                {
                    Diag.Info("Update: the AppImage copy does not match its checksum; the old image stays.");
                    target.Dispose();
                    TryDelete(next);
                    return false;
                }
            }

            if (!OperatingSystem.IsWindows())
            {
                var mode = File.Exists(image) ? File.GetUnixFileMode(image) : UnixFileMode.GroupRead | UnixFileMode.OtherRead;
                File.SetUnixFileMode(next, mode | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            File.Move(next, image, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("Update: the AppImage could not be replaced", ex);
            TryDelete(next);
            return false;
        }
    }

    /// <summary>
    /// Checks the staged tar.gz against <paramref name="sha256"/> and unpacks its app folder (the archive's one top
    /// folder holds "app" with the Hearthpulse executable) to &lt;app&gt;.update-new beside <paramref name="appDirectory"/>;
    /// the path, or null when the file does not match, is not such an archive or cannot be unpacked (nothing is left).
    /// </summary>
    internal static string? PrepareFolder(string archive, string sha256, string appDirectory)
    {
        var app = TrimSeparators(appDirectory);
        var unpack = app + ".update-unpack";
        var ready = app + ".update-new";
        try
        {
            TryDeleteDirectory(unpack);
            TryDeleteDirectory(ready);
            using (var file = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                // Checked and unpacked through one handle: what is unpacked is what was checked.
                if (Convert.ToHexStringLower(SHA256.HashData(file)) != sha256)
                {
                    Diag.Info("Update: the tar.gz does not match its checksum and was not unpacked.");
                    return null;
                }

                file.Position = 0;
                using var gzip = new GZipStream(file, CompressionMode.Decompress);
                Directory.CreateDirectory(unpack);
                TarFile.ExtractToDirectory(gzip, unpack, overwriteFiles: false);
            }

            var roots = Directory.GetDirectories(unpack);
            var payload = roots.Length == 1 && Directory.GetFiles(unpack).Length == 0 ? Path.Combine(roots[0], "app") : null;
            if (payload is null || !File.Exists(Path.Combine(payload, "Hearthpulse")))
            {
                Diag.Info("Update: the tar.gz holds no app folder with Hearthpulse; nothing was installed.");
                TryDeleteDirectory(unpack);
                return null;
            }

            if (!OperatingSystem.IsWindows())
            {
                var exe = Path.Combine(payload, "Hearthpulse");
                File.SetUnixFileMode(exe, File.GetUnixFileMode(exe) | UnixFileMode.UserRead | UnixFileMode.UserExecute);
            }

            Directory.Move(payload, ready);
            TryDeleteDirectory(unpack);
            return ready;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException)
        {
            Diag.Error("Update: the tar.gz could not be unpacked", ex);
            TryDeleteDirectory(unpack);
            TryDeleteDirectory(ready);
            return null;
        }
    }

    /// <summary>
    /// The Linux update helper, a POSIX sh script: waits for process <paramref name="pid"/> to exit (at most
    /// <paramref name="waitSeconds"/>), then, with <paramref name="newDirectory"/>, moves the app folder to
    /// &lt;app&gt;.setup-backup, the new folder into its place, and moves the old one back when that fails (exit=
    /// move_failed / swap_failed, restored=); writes <paramref name="resultFile"/> (exit=, attempts=, backup=, restored=),
    /// optionally starts <paramref name="relaunchExe"/> and deletes itself. Every path is single-quoted.
    /// </summary>
    internal static string BuildUnixHelper(int pid, string appDirectory, string? newDirectory, string? relaunchExe, string? resultFile, int waitSeconds)
    {
        static string Q(string text) => "'" + text.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
        var app = TrimSeparators(appDirectory);
        var lines = new List<string>
        {
            "#!/bin/sh",
            "# Hearthpulse update helper: waits for the app to close, then puts the new version in place.",
            // The app may have been started from a terminal: closing it or Ctrl+C must not stop the swap halfway.
            "trap '' HUP INT",
            "exec >/dev/null 2>&1",
            $"pid={pid}",
            "waited=0",
            $"while kill -0 \"$pid\" 2>/dev/null && [ \"$waited\" -lt {waitSeconds} ]; do",
            "  sleep 1",
            "  waited=$((waited + 1))",
            "done",
        };

        if (newDirectory is not null)
        {
            lines.AddRange(
            [
                $"app={Q(app)}",
                $"new={Q(TrimSeparators(newDirectory))}",
                $"old={Q(InstallState.BackupDirectory(app))}",
                "code=0",
                "backup=0",
                "restored=0",
                // mv onto an existing folder would move into it: the old backup goes first.
                "rm -rf \"$old\"",
                "if [ -e \"$old\" ] || [ ! -d \"$new\" ]; then",
                "  code=not_ready",
                "elif mv \"$app\" \"$old\"; then",
                "  backup=1",
                "  if mv \"$new\" \"$app\"; then",
                "    rm -rf \"$old\"",
                "  else",
                "    code=swap_failed",
                "    for try in 1 2 3 4 5; do",
                "      if mv \"$old\" \"$app\"; then restored=1; break; fi",
                "      sleep 1",
                "    done",
                "  fi",
                "else",
                "  code=move_failed",
                "fi",
                "rm -rf \"$new\"",
            ]);
            if (resultFile is not null)
            {
                lines.Add($"mkdir -p {Q(Path.GetDirectoryName(resultFile) ?? ".")}");
                lines.Add($"printf 'exit=%s\\nattempts=1\\nbackup=%s\\nrestored=%s\\n' \"$code\" \"$backup\" \"$restored\" > {Q(resultFile)}");
            }
        }

        if (relaunchExe is not null)
        {
            lines.Add("trap - HUP INT");
            lines.Add($"{Q(relaunchExe)} &");
        }

        lines.Add("rm -f \"$0\"");
        return string.Join('\n', lines) + "\n";
    }

    /// <summary>Writes the helper into the state folder (the player's own data, not a shared /tmp) and starts it with /bin/sh.</summary>
    private static (int Pid, DateTimeOffset Started)? StartUnixHelper(string state, string script)
    {
        try
        {
            Directory.CreateDirectory(state);
            var path = Path.Combine(state, $"update-helper-{Environment.ProcessId}.sh");
            File.WriteAllText(path, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var start = new ProcessStartInfo("/bin/sh") { UseShellExecute = false, WorkingDirectory = state };
            start.ArgumentList.Add(path);
            using var helper = Process.Start(start);
            return helper is null ? null : (helper.Id, new DateTimeOffset(helper.StartTime.ToUniversalTime(), TimeSpan.Zero));
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException or InvalidOperationException)
        {
            Diag.Error("Update helper could not start", ex);
            return null;
        }
    }

    /// <summary>The result file a helper would write, for an install done in this process (the AppImage).</summary>
    private static void WriteResult(string state, string exit)
    {
        try
        {
            File.WriteAllText(Path.Combine(state, InstallState.ResultFile), $"exit={exit}\nattempts=1\nbackup=0\nrestored=0\n");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next start still judges by the version it runs.
            Diag.Info($"Update install result could not be written ({ex.Message}).");
        }
    }

    private static bool IsInside(string path, string folder)
    {
        var full = TrimSeparators(Path.GetFullPath(path)) + Path.DirectorySeparatorChar;
        return full.StartsWith(TrimSeparators(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static string TrimSeparators(string path) => path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Info($"Update: {Path.GetFileName(path)} could not be deleted ({ex.Message}).");
        }
    }
}
