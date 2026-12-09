using Norcom.Launcher.Core.Services;
using Xunit;

namespace Norcom.Launcher.Tests;

public class ZomboidHealthTests
{
	private const string Workshop = "\"AppWorkshop\"\n{\n\t\"appid\"\t\t\"108600\"\n\t\"NeedsUpdate\"\t\t\"0\"\n\t\"NeedsDownload\"\t\t\"0\"\n\t\"WorkshopItemsInstalled\"\n\t{\n"
		+ "\t\t\"111\"\n\t\t{\n\t\t\t\"size\"\t\t\"10\"\n\t\t\t\"timeupdated\"\t\t\"100\"\n\t\t\t\"manifest\"\t\t\"A\"\n\t\t}\n"
		+ "\t\t\"222\"\n\t\t{\n\t\t\t\"size\"\t\t\"10\"\n\t\t\t\"timeupdated\"\t\t\"100\"\n\t\t\t\"manifest\"\t\t\"B\"\n\t\t}\n\t}\n"
		+ "\t\"WorkshopItemDetails\"\n\t{\n"
		+ "\t\t\"111\"\n\t\t{\n\t\t\t\"manifest\"\t\t\"A\"\n\t\t\t\"timeupdated\"\t\t\"100\"\n\t\t\t\"latest_timeupdated\"\t\t\"100\"\n\t\t\t\"latest_manifest\"\t\t\"A\"\n\t\t}\n"
		+ "\t\t\"222\"\n\t\t{\n\t\t\t\"manifest\"\t\t\"B\"\n\t\t\t\"timeupdated\"\t\t\"100\"\n\t\t\t\"latest_timeupdated\"\t\t\"200\"\n\t\t\t\"latest_manifest\"\t\t\"C\"\n\t\t}\n\t}\n}\n";

	private static readonly ZomboidWorkshopMod[] Mods =
	{
		new ZomboidWorkshopMod { WorkshopId = "111", ModId = "Fresh" },
		new ZomboidWorkshopMod { WorkshopId = "222", ModId = "Old" },
		new ZomboidWorkshopMod { WorkshopId = "222", ModId = "OldSecondModInSameItem" },
		new ZomboidWorkshopMod { WorkshopId = "333", ModId = "NotDownloaded" }
	};

	[Fact]
	public void AcfRoundTripsWithEscapedPaths()
	{
		string text = "\"AppState\"\n{\n\t\"appid\"\t\t\"108600\"\n\t\"LauncherPath\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\\\\steam.exe\"\n\t\"InstalledDepots\"\n\t{\n\t\t\"108604\"\n\t\t{\n\t\t\t\"manifest\"\t\t\"1\"\n\t\t}\n\t}\n}\n";
		AcfNode? root = SteamAcf.Parse(text, out string name);
		Assert.NotNull(root);
		Assert.Equal("AppState", name);
		Assert.Equal("C:\\Program Files (x86)\\Steam\\steam.exe", root!.Text("LauncherPath"));
		Assert.Equal("1", root["InstalledDepots"]!["108604"]!.Text("manifest"));
		Assert.Equal(text, SteamAcf.Write(name, root));
		Assert.Null(SteamAcf.Parse("{ broken", out _));
		Assert.Null(SteamAcf.Parse("", out _));
	}

	[Fact]
	public void StaleAndMissingWorkshopItemsAreFound()
	{
		string lib = "/lib";
		ZomboidHealthReport report = ZomboidHealth.Check(lib, Mods, Reader(lib, "\"AppState\"{\"StateFlags\" \"4\"}", Workshop), Folders(lib, "111", "222"));
		Assert.True(report.ManifestRead);
		Assert.False(report.UpdatePending);
		Assert.Equal(new[] { "222" }, report.StaleItems);
		Assert.Equal(new[] { "333" }, report.MissingItems);
		Assert.False(report.Healthy);
		Assert.Contains(report.Notes, n => n.Contains("1 server mod is out of date", StringComparison.Ordinal));
		Assert.Contains(report.Notes, n => n.Contains("not downloaded yet", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("4", false, false, false)]
	[InlineData("6", true, false, false)]
	[InlineData("1030", true, false, false)]
	[InlineData("36", false, true, false)]
	[InlineData("2", true, false, true)]
	public void SteamStateFlagsBecomePlainNotes(string flags, bool update, bool damaged, bool notInstalled)
	{
		string lib = "/lib";
		ZomboidHealthReport report = ZomboidHealth.Check(lib, Array.Empty<ZomboidWorkshopMod>(), Reader(lib, "\"AppState\"\n{\n\"StateFlags\" \"" + flags + "\"\n}", null), _ => true);
		Assert.Equal(update, report.UpdatePending);
		Assert.Equal(damaged, report.FilesDamaged);
		Assert.Equal(notInstalled, report.NotInstalled);
		Assert.Equal(!update && !damaged && !notInstalled, report.Healthy);
	}

	[Fact]
	public void UnreadableSteamFilesNeverBlockPlay()
	{
		ZomboidHealthReport report = ZomboidHealth.Check("/lib", Array.Empty<ZomboidWorkshopMod>(), _ => throw new IOException("locked"), _ => true);
		Assert.True(report.Healthy);
		Assert.Empty(report.Notes);
	}

	[Fact]
	public void RepairResetsOnlyStaleItemsAndKeepsABackup()
	{
		string root = Path.Combine(Path.GetTempPath(), "norcom-zhealth-" + Guid.NewGuid().ToString("n"));
		string lib = Path.Combine(root, "lib");
		string home = Path.Combine(root, "home");
		string acf = ZomboidHealth.WorkshopManifestPath(lib);
		Directory.CreateDirectory(Path.GetDirectoryName(acf)!);
		File.WriteAllText(acf, Workshop);
		Directory.CreateDirectory(ZomboidHealth.WorkshopItemFolder(lib, "111"));
		Directory.CreateDirectory(ZomboidHealth.WorkshopItemFolder(lib, "222"));
		int reset = ZomboidRepair.ResetWorkshopItems(lib, new[] { "222", "..\\evil" }, home);
		Assert.Equal(1, reset);
		Assert.True(Directory.Exists(ZomboidHealth.WorkshopItemFolder(lib, "111")));
		Assert.False(Directory.Exists(ZomboidHealth.WorkshopItemFolder(lib, "222")));
		AcfNode after = SteamAcf.Parse(File.ReadAllText(acf), out _)!;
		Assert.NotNull(after["WorkshopItemsInstalled"]!["111"]);
		Assert.Null(after["WorkshopItemsInstalled"]!["222"]);
		Assert.Null(after["WorkshopItemDetails"]!["222"]);
		Assert.Equal("1", after.Text("NeedsDownload"));
		Assert.Equal(Workshop, File.ReadAllText(Path.Combine(home, "appworkshop_108600.acf.norcom-backup")));
	}

	[Fact]
	public void RepairLeavesSteamFilesAloneWhileSteamIsRunning()
	{
		string root = Path.Combine(Path.GetTempPath(), "norcom-zrepair-" + Guid.NewGuid().ToString("n"));
		string lib = Path.Combine(root, "lib");
		string game = Path.Combine(lib, "steamapps", "common", "ProjectZomboid");
		Directory.CreateDirectory(game);
		File.WriteAllText(Path.Combine(game, ZomboidMemory.FileName), "{\"vmArgs\":[\"-Xmx3072m\"]}");
		string acf = ZomboidHealth.WorkshopManifestPath(lib);
		Directory.CreateDirectory(Path.GetDirectoryName(acf)!);
		File.WriteAllText(acf, Workshop);
		Directory.CreateDirectory(ZomboidHealth.WorkshopItemFolder(lib, "111"));
		Directory.CreateDirectory(ZomboidHealth.WorkshopItemFolder(lib, "222"));
		List<string> opened = new List<string>();
		Func<bool> previous = ZomboidRepair.SteamRunning;
		try
		{
			ZomboidRepair.SteamRunning = () => true;
			SteamGameLocation install = new SteamGameLocation { Found = true, LibraryPath = lib, GamePath = game };
			ZomboidRepairResult result = ZomboidRepair.Run(install, Mods, 8192, Path.Combine(root, "home"), opened.Add);
			Assert.Equal(Workshop, File.ReadAllText(acf));
			Assert.Equal(0, result.WorkshopItemsReset);
			Assert.Contains("Quit Steam", result.Message, StringComparison.Ordinal);
			Assert.Equal(new[] { "steam://validate/108600" }, opened);
			Assert.Equal(8192, ZomboidMemory.ReadGameMb(game));
			ZomboidRepair.SteamRunning = () => false;
			ZomboidRepairResult closed = ZomboidRepair.Run(install, Mods, 8192, Path.Combine(root, "home"), opened.Add);
			Assert.Equal(1, closed.WorkshopItemsReset);
		}
		finally
		{
			ZomboidRepair.SteamRunning = previous;
		}
	}

	[Theory]
	[InlineData("ERROR: Workshop item version is different than server's", "Repair")]
	[InlineData("Exception in thread \"main\" java.lang.OutOfMemoryError: Java heap space", "slider up")]
	[InlineData("Error occurred during initialization of VM\nInitial heap size set to a larger value than the maximum heap size", "Repair")]
	[InlineData("Could not reserve enough space for object heap", "slider down")]
	[InlineData("LOG : General all good", "")]
	public void KnownLogFailuresBecomeOneFix(string log, string expected)
	{
		string advice = ZomboidLogDoctor.Diagnose(log);
		if (expected.Length == 0)
		{
			Assert.Equal("", advice);
		}
		else
		{
			Assert.Contains(expected, advice, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void LogAdviceIsShownOncePerLog()
	{
		string root = Path.Combine(Path.GetTempPath(), "norcom-zlog-" + Guid.NewGuid().ToString("n"));
		string user = Path.Combine(root, "user");
		Directory.CreateDirectory(Path.Combine(user, "Zomboid"));
		File.WriteAllText(ZomboidLogDoctor.ConsolePath(user), "java.lang.OutOfMemoryError");
		string home = Path.Combine(root, "home");
		Assert.NotEqual("", ZomboidLogDoctor.AdviceOnce(user, home));
		Assert.Equal("", ZomboidLogDoctor.AdviceOnce(user, home));
	}

	private static Func<string, string?> Reader(string lib, string? app, string? workshop)
	{
		return path =>
		{
			if (path == ZomboidHealth.ManifestPath(lib))
			{
				return app;
			}
			if (path == ZomboidHealth.WorkshopManifestPath(lib))
			{
				return workshop;
			}
			return null;
		};
	}

	private static Func<string, bool> Folders(string lib, params string[] ids)
	{
		HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string id in ids)
		{
			set.Add(ZomboidHealth.WorkshopItemFolder(lib, id));
		}
		return set.Contains;
	}
}
