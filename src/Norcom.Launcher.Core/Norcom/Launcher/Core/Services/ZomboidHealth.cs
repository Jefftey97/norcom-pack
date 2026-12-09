using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Norcom.Launcher.Core.Text;

namespace Norcom.Launcher.Core.Services;

public sealed class ZomboidHealthReport
{
	public bool ManifestRead { get; init; }

	public bool UpdatePending { get; init; }

	public bool FilesDamaged { get; init; }

	public bool NotInstalled { get; init; }

	public bool WorkshopRead { get; init; }

	public IReadOnlyList<string> StaleItems { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> MissingItems { get; init; } = Array.Empty<string>();

	public bool Healthy => !UpdatePending && !FilesDamaged && !NotInstalled && StaleItems.Count == 0;

	/// <summary>Plain sentences for the status line, most important first. Empty when nothing needs attention.</summary>
	public IReadOnlyList<string> Notes
	{
		get
		{
			List<string> notes = new List<string>();
			if (NotInstalled)
			{
				notes.Add("Steam says Project Zomboid is not fully installed. Let Steam finish installing it, then press Play again.");
			}
			else if (FilesDamaged)
			{
				notes.Add("Steam reports missing or damaged Project Zomboid files. Press Repair on the Zomboid page to have Steam check and fix them.");
			}
			if (UpdatePending)
			{
				notes.Add("Project Zomboid has an update waiting in Steam. Steam installs it first; join once it finishes so your game matches the server.");
			}
			if (StaleItems.Count > 0)
			{
				notes.Add(StaleItems.Count.ToString(CultureInfo.InvariantCulture) + " server mod" + (StaleItems.Count == 1 ? " is" : "s are") + " out of date on this PC. If the server says a Workshop item is different, press Repair on the Zomboid page.");
			}
			if (MissingItems.Count > 0)
			{
				notes.Add(MissingItems.Count.ToString(CultureInfo.InvariantCulture) + " server mod" + (MissingItems.Count == 1 ? " is" : "s are") + " not downloaded yet. Project Zomboid downloads them when you join; the first join can take a while.");
			}
			return notes;
		}
	}
}

/// <summary>
/// Reads Steam's own records (appmanifest_108600.acf and appworkshop_108600.acf) before Play to spot the problems
/// that most often stop a friend from joining: a pending game update, damaged files, and Workshop mods that are
/// missing or older than the Workshop version.
/// </summary>
public static class ZomboidHealth
{
	// Steam EAppState bits.
	private const long FullyInstalled = 4;

	private const long UpdateRequired = 2;

	private const long FilesMissing = 32;

	private const long FilesCorrupt = 128;

	private const long UpdateBusy = 256 | 512 | 1024 | 1048576 | 2097152 | 4194304;

	public static string ManifestPath(string libraryPath)
	{
		return SteamLibrary.Join(libraryPath, "steamapps", "appmanifest_" + SteamLibrary.ZomboidAppId.ToString(CultureInfo.InvariantCulture) + ".acf");
	}

	public static string WorkshopManifestPath(string libraryPath)
	{
		return SteamLibrary.Join(libraryPath, "steamapps", "workshop", "appworkshop_" + SteamLibrary.ZomboidAppId.ToString(CultureInfo.InvariantCulture) + ".acf");
	}

	public static string WorkshopItemFolder(string libraryPath, string workshopId)
	{
		return SteamLibrary.Join(libraryPath, "steamapps", "workshop", "content", SteamLibrary.ZomboidAppId.ToString(CultureInfo.InvariantCulture), workshopId);
	}

	public static ZomboidHealthReport Check(string libraryPath, IReadOnlyList<ZomboidWorkshopMod> mods, Func<string, string?> readText, Func<string, bool> directoryExists)
	{
		if (string.IsNullOrWhiteSpace(libraryPath))
		{
			return new ZomboidHealthReport();
		}
		bool manifestRead = false;
		bool updatePending = false;
		bool damaged = false;
		bool notInstalled = false;
		AcfNode? app = SteamAcf.Parse(Safe(readText, ManifestPath(libraryPath)), out _);
		if (app != null && long.TryParse(app.Text("StateFlags"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long flags))
		{
			manifestRead = true;
			notInstalled = (flags & FullyInstalled) == 0;
			damaged = (flags & (FilesMissing | FilesCorrupt)) != 0;
			updatePending = (flags & (UpdateRequired | UpdateBusy)) != 0;
		}
		List<string> stale = new List<string>();
		List<string> missing = new List<string>();
		AcfNode? workshop = SteamAcf.Parse(Safe(readText, WorkshopManifestPath(libraryPath)), out _);
		AcfNode? installed = workshop?["WorkshopItemsInstalled"];
		AcfNode? details = workshop?["WorkshopItemDetails"];
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		for (int i = 0; mods != null && i < mods.Count; i++)
		{
			string id = mods[i].WorkshopId;
			if (string.IsNullOrEmpty(id) || !seen.Add(id))
			{
				continue;
			}
			bool folder = SafeDir(directoryExists, WorkshopItemFolder(libraryPath, id));
			if (!folder || (installed != null && installed[id] == null))
			{
				missing.Add(id);
				continue;
			}
			if (IsStale(details?[id], installed?[id]))
			{
				stale.Add(id);
			}
		}
		return new ZomboidHealthReport
		{
			ManifestRead = manifestRead,
			UpdatePending = updatePending,
			FilesDamaged = damaged,
			NotInstalled = manifestRead && notInstalled,
			WorkshopRead = workshop != null,
			StaleItems = stale,
			MissingItems = missing
		};
	}

	public static bool IsStale(AcfNode? detail, AcfNode? installed)
	{
		if (detail == null)
		{
			return false;
		}
		string have = installed?.Text("manifest") is { Length: > 0 } m ? m : detail.Text("manifest");
		string latest = detail.Text("latest_manifest");
		if (latest.Length > 0 && have.Length > 0 && latest != "0" && !string.Equals(latest, have, StringComparison.Ordinal))
		{
			return true;
		}
		long.TryParse(installed?.Text("timeupdated") is { Length: > 0 } t ? t : detail.Text("timeupdated"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long haveTime);
		long.TryParse(detail.Text("latest_timeupdated"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long latestTime);
		return haveTime > 0 && latestTime > haveTime;
	}

	private static string? Safe(Func<string, string?> readText, string path)
	{
		try
		{
			return readText(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	private static bool SafeDir(Func<string, bool> exists, string path)
	{
		try
		{
			return exists(path);
		}
		catch (Exception)
		{
			return false;
		}
	}
}

public sealed class ZomboidRepairResult
{
	public bool SteamWasRunning { get; init; }

	public int WorkshopItemsReset { get; init; }

	public bool VerifyStarted { get; init; }

	public ZomboidMemoryResult? Memory { get; init; }

	public string Message { get; init; } = "";
}

/// <summary>The Repair button on the Zomboid page: memory file, out-of-date Workshop mods, then a Steam file check.</summary>
public static class ZomboidRepair
{
	public static Func<bool> SteamRunning { get; set; } = DefaultSteamRunning;

	public static ZomboidRepairResult Run(SteamGameLocation install, IReadOnlyList<ZomboidWorkshopMod> mods, int ramMb, string launcherHome, Action<string> openUrl)
	{
		if (install == null || !install.Found)
		{
			return new ZomboidRepairResult { Message = SteamLibrary.NotFound + ". Install Project Zomboid in Steam first." };
		}
		List<string> done = new List<string>();
		ZomboidMemoryResult memory = ZomboidMemory.ApplyToGame(install.GamePath, ramMb, launcherHome, allowElevation: true);
		if (memory.Verified)
		{
			done.Add("Memory file checked (" + RamBudget.FormatMb(ramMb) + ").");
		}
		else if (memory.Message.Length > 0)
		{
			done.Add(memory.Message);
		}
		bool steamRunning = SafeSteamRunning();
		ZomboidHealthReport report = ZomboidHealth.Check(install.LibraryPath, mods, ReadIfExists, Directory.Exists);
		int reset = 0;
		if (report.StaleItems.Count > 0)
		{
			if (steamRunning)
			{
				done.Add(report.StaleItems.Count.ToString(CultureInfo.InvariantCulture) + " out-of-date mod(s) found. Quit Steam completely (Steam menu > Exit), then press Repair again so they download fresh.");
			}
			else
			{
				reset = ResetWorkshopItems(install.LibraryPath, report.StaleItems, launcherHome);
				done.Add(reset.ToString(CultureInfo.InvariantCulture) + " out-of-date mod(s) cleared. Steam downloads them fresh when it starts.");
			}
		}
		bool verify = false;
		try
		{
			openUrl("steam://validate/" + SteamLibrary.ZomboidAppId.ToString(CultureInfo.InvariantCulture));
			verify = true;
			done.Add("Steam is now checking the game files. Wait for it to finish before pressing Play.");
		}
		catch (Exception ex)
		{
			LauncherLog.Write("zomboid repair validate " + ex.GetType().Name);
			done.Add("Steam could not be asked to check the game files. In Steam: right-click Project Zomboid > Properties > Installed Files > Verify integrity.");
		}
		return new ZomboidRepairResult
		{
			SteamWasRunning = steamRunning,
			WorkshopItemsReset = reset,
			VerifyStarted = verify,
			Memory = memory,
			Message = string.Join(" ", done)
		};
	}

	/// <summary>
	/// Removes the given items from appworkshop_108600.acf and deletes their content folders, so Steam downloads
	/// them again on its next start. Only call while Steam is closed (Steam rewrites the file from memory otherwise).
	/// The original acf is copied to the launcher folder first. Returns how many items were reset.
	/// </summary>
	public static int ResetWorkshopItems(string libraryPath, IReadOnlyList<string> ids, string launcherHome)
	{
		string acfPath = ZomboidHealth.WorkshopManifestPath(libraryPath);
		if (ids == null || ids.Count == 0 || !File.Exists(acfPath))
		{
			return 0;
		}
		string text = File.ReadAllText(acfPath);
		AcfNode? root = SteamAcf.Parse(text, out string rootName);
		if (root == null)
		{
			return 0;
		}
		if (!string.IsNullOrWhiteSpace(launcherHome))
		{
			Directory.CreateDirectory(launcherHome);
			File.WriteAllText(Path.Combine(launcherHome, "appworkshop_108600.acf.norcom-backup"), text);
		}
		AcfNode? installed = root["WorkshopItemsInstalled"];
		AcfNode? details = root["WorkshopItemDetails"];
		int count = 0;
		for (int i = 0; i < ids.Count; i++)
		{
			string id = ids[i];
			if (!IsWorkshopId(id))
			{
				continue;
			}
			bool removed = (installed?.Remove(id) ?? false) | (details?.Remove(id) ?? false);
			string folder = ZomboidHealth.WorkshopItemFolder(libraryPath, id);
			try
			{
				if (Directory.Exists(folder))
				{
					Directory.Delete(folder, recursive: true);
					removed = true;
				}
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				LauncherLog.Write("zomboid repair folder " + ex.GetType().Name);
			}
			if (removed)
			{
				count++;
			}
		}
		if (count > 0)
		{
			root.Set("NeedsDownload", "1");
			string temp = acfPath + ".norcom-tmp";
			File.WriteAllText(temp, SteamAcf.Write(rootName, root));
			File.Move(temp, acfPath, overwrite: true);
		}
		return count;
	}

	private static bool IsWorkshopId(string id)
	{
		if (string.IsNullOrEmpty(id) || id.Length > 20)
		{
			return false;
		}
		for (int i = 0; i < id.Length; i++)
		{
			if (id[i] < '0' || id[i] > '9')
			{
				return false;
			}
		}
		return true;
	}

	private static bool SafeSteamRunning()
	{
		try
		{
			return SteamRunning();
		}
		catch (Exception)
		{
			return true; // When unsure, assume it is running and leave Steam's files alone.
		}
	}

	private static bool DefaultSteamRunning()
	{
		Process[] steam = Process.GetProcessesByName("steam");
		try
		{
			return steam.Length > 0;
		}
		finally
		{
			for (int i = 0; i < steam.Length; i++)
			{
				steam[i].Dispose();
			}
		}
	}

	private static string? ReadIfExists(string path)
	{
		return File.Exists(path) ? File.ReadAllText(path) : null;
	}
}

/// <summary>Turns the last Project Zomboid log (console.txt) into one plain fix when it shows a known failure.</summary>
public static class ZomboidLogDoctor
{
	private static readonly (string Needle, string Advice)[] Known = new[]
	{
		("Initial heap size set to a larger value than the maximum heap size", "Project Zomboid could not start because its memory settings disagreed. Press Repair on the Zomboid page."),
		("Could not reserve enough space for object heap", "Project Zomboid asked for more memory than Windows could give. Move the Memory slider down a little, or close other programs, and press Play again."),
		("java.lang.OutOfMemoryError", "Last time Project Zomboid ran out of memory. Move the Memory slider up (or close other programs) and press Play again."),
		("Workshop item version is different", "Last time the server said a Workshop mod on this PC is a different version. Press Repair on the Zomboid page so Steam downloads the current one."),
		("workshop item is different", "Last time the server said a Workshop mod on this PC is a different version. Press Repair on the Zomboid page so Steam downloads the current one."),
		("Steam is not running", "Last time Project Zomboid could not reach Steam. Open Steam, sign in, and press Play again.")
	};

	public static string ConsolePath(string userProfile)
	{
		return Path.Combine(userProfile, "Zomboid", "console.txt");
	}

	public static string Diagnose(string? consoleText)
	{
		if (string.IsNullOrEmpty(consoleText))
		{
			return "";
		}
		for (int i = 0; i < Known.Length; i++)
		{
			if (consoleText.Contains(Known[i].Needle, StringComparison.OrdinalIgnoreCase))
			{
				return Known[i].Advice;
			}
		}
		return "";
	}

	/// <summary>Advice for the newest console.txt, shown once per log (the launcher remembers which log it already explained).</summary>
	public static string AdviceOnce(string userProfile, string launcherHome)
	{
		try
		{
			string path = ConsolePath(userProfile);
			if (!File.Exists(path))
			{
				return "";
			}
			string stamp = File.GetLastWriteTimeUtc(path).Ticks.ToString(CultureInfo.InvariantCulture);
			string marker = Path.Combine(launcherHome, "zomboid-log-explained.txt");
			if (File.Exists(marker) && File.ReadAllText(marker).Trim() == stamp)
			{
				return "";
			}
			string text = ReadTail(path, 512 * 1024);
			string advice = Diagnose(text);
			if (advice.Length > 0)
			{
				Directory.CreateDirectory(launcherHome);
				File.WriteAllText(marker, stamp);
			}
			return advice;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return "";
		}
	}

	private static string ReadTail(string path, int maxBytes)
	{
		using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		long start = Math.Max(0L, stream.Length - maxBytes);
		stream.Seek(start, SeekOrigin.Begin);
		using StreamReader reader = new StreamReader(stream);
		return reader.ReadToEnd();
	}
}
