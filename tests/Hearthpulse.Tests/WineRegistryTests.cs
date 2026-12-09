using Hearthpulse.Core.Hearthstone;

namespace Hearthpulse.Tests;

/// <summary>
/// On Linux a Hearthstone installed into a custom folder of a Wine prefix is found through the prefix's registry, the way
/// Windows finds it: the uninstall key's InstallLocation in system.reg (HKLM) or user.reg (HKCU).
/// </summary>
public sealed class WineRegistryTests : IDisposable
{
    // The shape Wine's server writes: escaped backslashes and quotes, \x escapes, a stamp after the key, other types.
    private const string SystemReg = """
        WINE REGISTRY Version 2
        ;; All keys relative to \\Machine

        #arch=win64

        [Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Battle.net] 1700000000
        #time=1da1b2c3d4e5f60
        "InstallLocation"="C:\\Program Files (x86)\\Battle.net"

        [Software\\Wow6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Hearthstone] 1700000001
        #time=1da1b2c3d4e5f61
        "DisplayIcon"="\"C:\\Games\\Hearth Stone\\Hearthstone.exe\""
        "DisplayName"="Hearthstone"
        "EstimatedSize"=dword:00a00000
        "Icon"=hex:01,02,03,\
          04,05
        "installlocation"="C:\\Games\\Hearth Stone"

        [Software\\Wow6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Hearthstone\\Sub] 1700000002
        "InstallLocation"="C:\\Wrong"
        """;

    private readonly string _prefix = Directory.CreateTempSubdirectory("hl-wine-").FullName;

    public void Dispose() => Directory.Delete(_prefix, recursive: true);

    private static readonly string[] Keys = [@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Hearthstone"];

    [Fact]
    public void The_install_location_of_the_hearthstone_key_is_read_and_nothing_else()
    {
        var file = Path.Combine(_prefix, "system.reg");
        File.WriteAllText(file, SystemReg);

        Assert.Equal(new[] { @"C:\Games\Hearth Stone" }, WineRegistry.ReadStrings(file, Keys, "InstallLocation"));
    }

    [Theory]
    [InlineData("\"InstallLocation\"=\"C:\\\\Hearth\\\"stone\"", "C:\\Hearth\"stone")]
    [InlineData("\"InstallLocation\"=\"C:\\\\Jeux\\\\H\\x00e9ros\"", @"C:\Jeux\Héros")]
    [InlineData("\"InstallLocation\"=str(2):\"%ProgramFiles%\\\\Hearthstone\"", null)]
    [InlineData("\"InstallLocation\"=hex(2):43,00,3a,00", null)]
    [InlineData("\"InstallLocation\"=\"C:\\\\unterminated", null)]
    [InlineData("\"Other\"=\"C:\\\\Hearthstone\"", null)]
    public void Values_are_unescaped_and_other_types_skipped(string line, string? expected) =>
        Assert.Equal(expected, WineRegistry.Value(line, "InstallLocation"));

    [Fact]
    public void A_line_too_long_to_hold_is_skipped_and_reading_goes_on()
    {
        var file = Path.Combine(_prefix, "user.reg");
        File.WriteAllText(file,
            "[Software\\\\Wow6432Node\\\\Microsoft\\\\Windows\\\\CurrentVersion\\\\Uninstall\\\\Hearthstone] 1\n"
            + "\"Blob\"=\"" + new string('a', 200_000) + "\"\n"
            + "\"InstallLocation\"=\"C:\\\\HS\"\n");

        Assert.Equal(new[] { @"C:\HS" }, WineRegistry.ReadStrings(file, Keys, "InstallLocation"));
    }

    [Fact]
    public void A_missing_file_gives_nothing() =>
        Assert.Empty(WineRegistry.ReadStrings(Path.Combine(_prefix, "system.reg"), Keys, "InstallLocation"));

    [Fact]
    public void A_custom_install_folder_in_a_prefix_is_found_through_its_registry()
    {
        File.WriteAllText(Path.Combine(_prefix, "system.reg"), SystemReg);
        File.WriteAllText(Path.Combine(_prefix, "user.reg"), """
            WINE REGISTRY Version 2
            [Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Hearthstone] 1700000003
            "InstallLocation"="D:\\Blizzard\\Hearthstone"
            """);
        var install = Path.Combine(_prefix, "drive_c", "Games", "Hearth Stone");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "Hearthstone.exe"), string.Empty);

        var found = HearthstoneInstall.RegisteredInstalls(_prefix).ToList();

        Assert.Equal(2, found.Count);
        Assert.Equal(Path.GetFullPath(install), Path.GetFullPath(found[0]));
        Assert.True(HearthstoneInstall.IsInstall(found[0]));
        // HKCU's key of user.reg, on another Windows drive of the prefix.
        Assert.Equal(_prefix.TrimEnd('/') + "/dosdevices/d:/Blizzard/Hearthstone", found[1]);
    }
}
