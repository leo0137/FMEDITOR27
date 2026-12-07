using FmEditor.Core.Processes;

namespace FmEditor.Core.Tests.Processes;

public class GameStoreDetectorTests
{
    [Theory]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27\fm.exe", GameStore.Steam)]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Football Manager 27\fm.exe", GameStore.Steam)]
    [InlineData(@"C:\Program Files\Epic Games\FootballManager27\fm.exe", GameStore.Epic)]
    [InlineData(@"C:\XboxGames\Football Manager 27\Content\fm.exe", GameStore.GamePass)]
    [InlineData(@"C:\Program Files\WindowsApps\SportsInteractive.FootballManager27_1.0.0.0_x64__abc\fm.exe", GameStore.GamePass)]
    [InlineData(@"E:\Games\FM27\fm.exe", GameStore.Unknown)]
    [InlineData(null, GameStore.Unknown)]
    public void Detect_recognizes_store_from_install_path(string? path, GameStore expected)
    {
        Assert.Equal(expected, GameStoreDetector.Detect(path));
    }

    [Theory]
    [InlineData("fm", true)]
    [InlineData("FM", true)]
    [InlineData("fm.exe", true)]
    [InlineData("fm27", true)]
    [InlineData("fmrte", false)]
    [InlineData("firefox", false)]
    public void IsGameProcess_matches_configured_names_case_insensitively(string processName, bool expected)
    {
        Assert.Equal(expected, GameStoreDetector.IsGameProcess(processName, ["fm", "fm27"]));
    }
}
