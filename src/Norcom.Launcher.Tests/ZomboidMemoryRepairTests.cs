using Norcom.Launcher.Core.Games.Zomboid;
using Norcom.Launcher.Core.Services;
using Xunit;

namespace Norcom.Launcher.Tests;

public class ZomboidMemoryRepairTests
{
	private const long Gib = 1024L * 1024L * 1024L;

	[Theory]
	[InlineData("8g", 8192)]
	[InlineData("8G", 8192)]
	[InlineData("10240m", 10240)]
	[InlineData("8388608k", 8192)]
	[InlineData("8589934592", 8192)]
	[InlineData("", 0)]
	[InlineData("lots", 0)]
	public void JvmSizesAreReadInEveryUnit(string value, int mb)
	{
		Assert.Equal(mb, ZomboidMemory.ParseSize(value));
	}

	[Fact]
	public void StockFileWithGigabyteXmxIsReadAndReplaced()
	{
		(string install, string home) = Dirs();
		File.WriteAllText(Path.Combine(install, ZomboidMemory.FileName), "{\"vmArgs\":[\"-Xmx8g\",\"-Dzomboid.steam=1\"]}");
		Assert.Equal(8192, ZomboidMemory.ReadGameMb(install));
		Assert.True(ZomboidMemory.ApplyToGame(install, 12288, home).Verified);
		Assert.Equal(12288, ZomboidMemory.ReadGameMb(install));
	}

	[Fact]
	public void XmsAboveTheNewMaxIsLoweredSoJavaCanStart()
	{
		(string install, string home) = Dirs();
		File.WriteAllText(Path.Combine(install, ZomboidMemory.FileName), "{\"vmArgs\":[\"-Xms10240m\",\"-Xmx10240m\"]}");
		Assert.True(ZomboidMemory.ApplyToGame(install, 6144, home).Verified);
		string json = File.ReadAllText(Path.Combine(install, ZomboidMemory.FileName));
		Assert.Contains("\"-Xms6144m\"", json, StringComparison.Ordinal);
		Assert.Contains("\"-Xmx6144m\"", json, StringComparison.Ordinal);
	}

	[Fact]
	public void StrayWindowsVmArgsFromOlderLaunchersAreRemoved()
	{
		(string install, string home) = Dirs();
		File.WriteAllText(Path.Combine(install, ZomboidMemory.FileName), "{\"vmArgs\":[\"-Xmx4096m\"],\"windows\":{\"6.1\":{\"vmArgs\":[\"-XX:+UseG1GC\"]},\"vmArgs\":[\"-Xmx4096m\"]}}");
		Assert.Equal(ZomboidMemoryStatus.Written, ZomboidMemory.ApplyToGame(install, 4096, home).Status);
		string json = File.ReadAllText(Path.Combine(install, ZomboidMemory.FileName));
		Assert.Contains("\"6.1\"", json, StringComparison.Ordinal);
		System.Text.Json.Nodes.JsonObject windows = System.Text.Json.Nodes.JsonNode.Parse(json)!["windows"]!.AsObject();
		Assert.False(windows.ContainsKey("vmArgs"));
		Assert.Equal(1, Count(json, "\"-Xmx4096m\""));
	}

	[Fact]
	public void DamagedGameFileIsRebuiltFromTheLauncherBackup()
	{
		(string install, string home) = Dirs();
		string file = Path.Combine(install, ZomboidMemory.FileName);
		File.WriteAllText(file, "{\"vmArgs\":[\"-Xmx3072m\",\"-Dzomboid.steam=1\"]}");
		Assert.True(ZomboidMemory.ApplyToGame(install, 8192, home).Verified);
		File.WriteAllText(file, "{ not json");
		ZomboidMemoryResult repaired = ZomboidMemory.ApplyToGame(install, 8192, home);
		Assert.True(repaired.Verified);
		Assert.Contains("-Dzomboid.steam=1", File.ReadAllText(file), StringComparison.Ordinal);
		Assert.Equal(8192, ZomboidMemory.ReadGameMb(install));
	}

	[Fact]
	public void DamagedFileWithNoBackupSaysHowToFixIt()
	{
		(string install, string home) = Dirs();
		File.WriteAllText(Path.Combine(install, ZomboidMemory.FileName), "{ not json");
		ZomboidMemoryResult result = ZomboidMemory.ApplyToGame(install, 8192, home);
		Assert.Equal(ZomboidMemoryStatus.Failed, result.Status);
		Assert.Contains("Verify integrity", result.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ReadOnlyGameFileIsStillUpdated()
	{
		(string install, string home) = Dirs();
		string file = Path.Combine(install, ZomboidMemory.FileName);
		File.WriteAllText(file, "{\"vmArgs\":[\"-Xmx3072m\"]}");
		new FileInfo(file).IsReadOnly = true;
		Assert.True(ZomboidMemory.ApplyToGame(install, 8192, home).Verified);
		Assert.Equal(8192, ZomboidMemory.ReadGameMb(install));
	}

	[Fact]
	public void MissingGameFolderIsReportedNotThrown()
	{
		ZomboidMemoryResult result = ZomboidMemory.ApplyToGame(Path.Combine(Path.GetTempPath(), "norcom-missing-" + Guid.NewGuid().ToString("n")), 8192, "");
		Assert.Equal(ZomboidMemoryStatus.NoGameFolder, result.Status);
		Assert.False(result.Verified);
	}

	[Fact]
	public void UntouchedSliderKeepsAHigherValueThePlayerSetByHand()
	{
		ZomboidState untouched = new ZomboidState();
		Assert.Equal(10240, ZomboidRam.HeapForPlay(untouched, 32L * Gib, 20L * Gib, 10240));
		Assert.Equal(8192, ZomboidRam.HeapForPlay(untouched, 32L * Gib, 20L * Gib, 3072));
		ZomboidState moved = new ZomboidState { RamMb = 6144, RamSpecified = true };
		Assert.Equal(6144, ZomboidRam.HeapForPlay(moved, 32L * Gib, 20L * Gib, 10240));
		Assert.Equal(24576, ZomboidRam.HeapForPlay(untouched, 32L * Gib, 20L * Gib, 60000));
	}

	[Fact]
	public void CardShowsTheMostThisPcCanGiveAndWhatTheGameFileSays()
	{
		RamBudget budget = RamBudget.Create(32L * Gib, 20L * Gib, 8192);
		Assert.Equal("You can give this game up to 24 GB of your 32 GB.", budget.Headroom);
		Assert.StartsWith("\u2713", ZomboidGame.FileNote("C:/Games/ProjectZomboid", 8192, 8192), StringComparison.Ordinal);
		Assert.Contains("Play sets it to 8 GB", ZomboidGame.FileNote("C:/Games/ProjectZomboid", 3072, 8192), StringComparison.Ordinal);
		Assert.Equal("8 GB", RamBudget.FormatMb(budget.WithFileNote("x").ChosenMb));
	}

	private static int Count(string text, string part)
	{
		int count = 0;
		for (int i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
		{
			count++;
		}
		return count;
	}

	private static (string Install, string Home) Dirs()
	{
		string root = Path.Combine(Path.GetTempPath(), "norcom-zmem-" + Guid.NewGuid().ToString("n"));
		string install = Path.Combine(root, "ProjectZomboid");
		Directory.CreateDirectory(install);
		return (install, Path.Combine(root, "home"));
	}
}
