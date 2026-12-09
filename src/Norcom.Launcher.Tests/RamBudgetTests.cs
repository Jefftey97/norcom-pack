using Norcom.Launcher.Core.Games.Minecraft;
using Norcom.Launcher.Core.Services;
using Xunit;

namespace Norcom.Launcher.Tests;

public class RamBudgetTests
{
	private const long Gib = 1024L * 1024L * 1024L;

	[Fact]
	public void SafeMaxKeepsTheLargerOfAQuarterOrFourGigabytes()
	{
		RamBudget sixteen = RamBudget.Create(16L * Gib, 10L * Gib, 0);
		Assert.Equal(16384, sixteen.TotalMb);
		Assert.Equal(4096, sixteen.ReserveMb);
		Assert.Equal(12288, sixteen.SafeMaxMb);
		Assert.Equal(6144, sixteen.RecommendedMb);
		Assert.Equal(6144, sixteen.ChosenMb);
		RamBudget eight = RamBudget.Create(8L * Gib, 6L * Gib, 5632);
		Assert.Equal(4096, eight.SafeMaxMb);
		Assert.Equal(4096, eight.ChosenMb);
		RamBudget thirtyTwo = RamBudget.Create(32L * Gib, 20L * Gib, 12288);
		Assert.Equal(8192, thirtyTwo.ReserveMb);
		Assert.Equal(24576, thirtyTwo.SafeMaxMb);
		Assert.Equal(12288, thirtyTwo.ChosenMb);
	}

	[Fact]
	public void UnmovedSliderShowsTheGameHeapAndKeepsTheInstalledCap()
	{
		long total = 32L * Gib;
		long free = (long)(3.1d * Gib);
		string cfg = Path.Combine(Path.GetTempPath(), "norcom-ram-show-" + Guid.NewGuid().ToString("n") + ".cfg");
		File.WriteAllText(cfg, "[General]\nMaxMemAlloc=4096\nMinMemAlloc=512\n");
		byte[] before = File.ReadAllBytes(cfg);
		RamBudget shown = RamBudget.ForUnchangedSlider(total, free, MinecraftRam.ReadMaxMb(cfg));
		Assert.Equal(before, File.ReadAllBytes(cfg));
		Assert.Equal(4096, shown.ChosenMb);
		Assert.Equal(24576, shown.SafeMaxMb);
		Assert.True(shown.SafeMaxMb > shown.AvailableMb);
		Assert.Contains("Installed memory", shown.Caption, StringComparison.Ordinal);
		Assert.Contains("does not lower this cap", shown.Caption, StringComparison.Ordinal);
		Assert.Contains("free right now", shown.Warning, StringComparison.Ordinal);
		Assert.Contains("not a permanent limit", shown.Warning, StringComparison.Ordinal);
		Assert.Contains(RamBudget.FormatMb(shown.SafeMaxMb), shown.Warning, StringComparison.Ordinal);
		RamBudget missing = RamBudget.ForUnchangedSlider(total, free, MinecraftRam.ReadMaxMb(cfg + ".missing"));
		Assert.Equal(MinecraftRam.PrismDefaultMb, missing.ChosenMb);
		Assert.Equal(shown.SafeMaxMb, missing.SafeMaxMb);
		string json = Path.Combine(Path.GetTempPath(), "norcom-zomboid-show-" + Guid.NewGuid().ToString("n") + ".json");
		File.WriteAllText(json, "{\"vmArgs\":[\"-Xmx3072m\"],\"windows\":{\"vmArgs\":[\"-Xmx3072m\"]}}");
		RamBudget zomboid = RamBudget.ForUnchangedSlider(total, free, ZomboidMemory.ReadCurrentMb(json));
		Assert.Equal(3072, zomboid.ChosenMb);
		Assert.Equal(shown.SafeMaxMb, zomboid.SafeMaxMb);
		Assert.Equal(ZomboidMemory.GameDefaultMb, ZomboidMemory.ReadCurrentMb(json + ".missing"));
		RamBudget chosen = RamBudget.Create(total, free, 12288);
		Assert.Equal(12288, chosen.ChosenMb);
		Assert.Equal(24576, chosen.SafeMaxMb);
	}

	[Fact]
	public void ChoiceAboveFreeMemoryIsWarnedAndNotRaisedPastTheSafeMax()
	{
		RamBudget budget = RamBudget.Create(16L * Gib, 2L * Gib, 20000);
		Assert.Equal(12288, budget.ChosenMb);
		Assert.Contains("free", budget.Warning, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(12288, MemoryPlan.ForPlay(20000, 16L * Gib, "NVIDIA GeForce RTX 3070"));
	}

	[Fact]
	public void MeminfoAndCpuinfoParseLocally()
	{
		(long total, long available) = HostMemory.ParseMeminfo("MemTotal:       16384000 kB\nMemFree: 100 kB\nMemAvailable:   8192000 kB\n");
		Assert.Equal(16384000L * 1024L, total);
		Assert.Equal(8192000L * 1024L, available);
		CpuInfo cpu = HostCpu.ParseCpuinfo("processor\t: 0\nmodel name\t: Test CPU\ncpu MHz\t\t: 2400.5\ncpu cores\t: 4\nprocessor\t: 1\n");
		Assert.Equal("Test CPU", cpu.Name);
		Assert.Equal(4, cpu.Cores);
		Assert.Equal(2, cpu.Threads);
		Assert.Equal(2400, cpu.Mhz);
	}

	[Fact]
	public void ZomboidHeapIsWrittenToTheGameFolderFileTheGameReads()
	{
		string home = Path.Combine(Path.GetTempPath(), "norcom-ram-home-" + Guid.NewGuid().ToString("n"));
		string install = Path.Combine(Path.GetTempPath(), "norcom-ram-install-" + Guid.NewGuid().ToString("n"));
		Directory.CreateDirectory(install);
		string original = "{\"mainClass\":\"zombie/gameStates/MainScreenState\",\"vmArgs\":[\"-Djava.awt.headless=true\",\"-Xmx3072m\",\"-javaagent:C:/Tools/agent.jar\"],\"windows\":{\"6.1\":{\"vmArgs\":[\"-XX:+UseG1GC\"]}}}";
		string installFile = Path.Combine(install, ZomboidMemory.FileName);
		File.WriteAllText(installFile, original);
		ZomboidMemoryResult first = ZomboidMemory.ApplyToGame(install, 8192, home);
		Assert.Equal(ZomboidMemoryStatus.Written, first.Status);
		Assert.True(first.Verified);
		Assert.Equal(original, File.ReadAllText(Path.Combine(home, ZomboidMemory.BackupName)));
		string json = File.ReadAllText(installFile);
		Assert.Contains("\"-Xmx8192m\"", json, StringComparison.Ordinal);
		Assert.DoesNotContain("-Xms", json, StringComparison.Ordinal);
		Assert.Contains("-Djava.awt.headless=true", json, StringComparison.Ordinal);
		Assert.Contains("-javaagent:C:/Tools/agent.jar", json, StringComparison.Ordinal);
		Assert.Contains("\"-XX:+UseG1GC\"", json, StringComparison.Ordinal);
		Assert.Equal(8192, ZomboidMemory.ReadGameMb(install));
		Assert.Equal(ZomboidMemoryStatus.AlreadySet, ZomboidMemory.ApplyToGame(install, 8192, home).Status);
		Assert.Equal(ZomboidMemoryStatus.Written, ZomboidMemory.ApplyToGame(install, 4096, home).Status);
		Assert.Equal(original, File.ReadAllText(Path.Combine(home, ZomboidMemory.BackupName)));
		string updated = File.ReadAllText(installFile);
		Assert.Contains("\"-Xmx4096m\"", updated, StringComparison.Ordinal);
		Assert.DoesNotContain("8192", updated, StringComparison.Ordinal);
		Assert.Contains("-Xmx4096m", ZomboidMemory.WithHeap("steam://rungameid/108600//+connect%20play.example.com:16261", 4096), StringComparison.Ordinal);
	}
}
