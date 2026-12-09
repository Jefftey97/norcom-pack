using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Norcom.Launcher.Core.Text;

namespace Norcom.Launcher.Core.Services;

public enum ZomboidMemoryStatus
{
	Skipped,
	Written,
	AlreadySet,
	NoGameFolder,
	AccessDenied,
	Failed
}

public sealed class ZomboidMemoryResult
{
	public ZomboidMemoryStatus Status { get; init; }

	public string Path { get; init; } = "";

	public int Mb { get; init; }

	public string Message { get; init; } = "";

	/// <summary>True when the game's own settings file now holds the requested -Xmx (checked by reading it back).</summary>
	public bool Verified => Status == ZomboidMemoryStatus.Written || Status == ZomboidMemoryStatus.AlreadySet;
}

/// <summary>
/// Project Zomboid reads its Java memory (-Xmx) only from ProjectZomboid64.json next to ProjectZomboid64.exe
/// in the Steam game folder. A copy in %USERPROFILE%\Zomboid is ignored by the game. Steam updates and
/// "Verify integrity of game files" put the stock file back, so the launcher re-applies the slider before every Play.
/// </summary>
public static class ZomboidMemory
{
	public const string FileName = "ProjectZomboid64.json";

	public const string BackupName = "ProjectZomboid64.json.norcom-backup";

	public const int GameDefaultMb = 3072;

	/// <summary>
	/// Called once when Windows refuses the write (for example a Steam library under Program Files with locked-down
	/// permissions). Default: ask Windows (UAC prompt) to let the current user modify this single file. Returns true when granted.
	/// Tests replace it.
	/// </summary>
	public static Func<string, bool>? GrantWriteAccess { get; set; } = DefaultGrantWriteAccess;

	private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
	{
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	public static string GameFile(string installDir)
	{
		return string.IsNullOrWhiteSpace(installDir) ? "" : System.IO.Path.Combine(installDir, FileName);
	}

	/// <summary>
	/// Writes ramMb as -Xmx into the game's ProjectZomboid64.json, keeping every other JVM argument (for example
	/// NORCOM Optimization's -javaagent lines). Repairs common breakage on the way: read-only file, an -Xms larger
	/// than -Xmx (the JVM refuses to start), a damaged file (restored from the launcher's backup).
	/// </summary>
	public static ZomboidMemoryResult ApplyToGame(string installDir, int ramMb, string backupDir, bool allowElevation = false)
	{
		if (ramMb < 512)
		{
			return new ZomboidMemoryResult { Status = ZomboidMemoryStatus.Skipped };
		}
		string path = GameFile(installDir);
		if (path.Length == 0 || !Directory.Exists(installDir))
		{
			return new ZomboidMemoryResult
			{
				Status = ZomboidMemoryStatus.NoGameFolder,
				Mb = ramMb,
				Message = "Project Zomboid's game folder was not found, so its memory could not be set."
			};
		}
		try
		{
			return Write(path, ramMb, backupDir);
		}
		catch (UnauthorizedAccessException)
		{
			if (allowElevation && GrantWriteAccess != null)
			{
				bool granted;
				try
				{
					granted = GrantWriteAccess(path);
				}
				catch (Exception ex)
				{
					LauncherLog.Write("zomboid memory grant " + ex.GetType().Name);
					granted = false;
				}
				if (granted)
				{
					try
					{
						return Write(path, ramMb, backupDir);
					}
					catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
					{
						LauncherLog.Write("zomboid memory retry " + ex.GetType().Name);
					}
				}
			}
			return new ZomboidMemoryResult
			{
				Status = ZomboidMemoryStatus.AccessDenied,
				Path = path,
				Mb = ramMb,
				Message = "Windows blocked NORCOM from changing Project Zomboid's memory file (" + path + "). Press Play again and choose Yes when Windows asks, so the memory you picked is used."
			};
		}
		catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
		{
			LauncherLog.Write("zomboid memory " + ex.GetType().Name);
			return new ZomboidMemoryResult
			{
				Status = ZomboidMemoryStatus.Failed,
				Path = path,
				Mb = ramMb,
				Message = "Project Zomboid's memory file could not be updated (" + ex.GetType().Name + "). In Steam, right-click Project Zomboid > Properties > Installed Files > Verify integrity, then press Play again."
			};
		}
	}

	private static ZomboidMemoryResult Write(string path, int ramMb, string backupDir)
	{
		string backup = string.IsNullOrWhiteSpace(backupDir) ? "" : System.IO.Path.Combine(backupDir, BackupName);
		string original = File.Exists(path) ? File.ReadAllText(path) : "";
		JsonObject? root = original.Length == 0 ? null : Parse(original);
		if (root == null)
		{
			// Missing or damaged: fall back to the copy saved before NORCOM first touched it.
			string saved = backup.Length > 0 && File.Exists(backup) ? File.ReadAllText(backup) : "";
			root = saved.Length == 0 ? null : Parse(saved);
			if (root == null)
			{
				throw new InvalidDataException(original.Length == 0 ? "missing" : "damaged");
			}
			LauncherLog.Write("zomboid memory restored the game file from the launcher backup");
		}
		else if (backup.Length > 0 && !File.Exists(backup))
		{
			Directory.CreateDirectory(backupDir);
			File.WriteAllText(backup, original);
		}
		bool changed = SetHeap(root, ramMb);
		changed |= RemoveStrayWindowsArgs(root);
		if (!changed && original.Length > 0 && ReadXmx(Parse(original)) == ramMb)
		{
			return new ZomboidMemoryResult
			{
				Status = ZomboidMemoryStatus.AlreadySet,
				Path = path,
				Mb = ramMb,
				Message = "Project Zomboid will use " + RamBudget.FormatMb(ramMb) + " of memory."
			};
		}
		FileInfo info = new FileInfo(path);
		if (info.Exists && info.IsReadOnly)
		{
			info.IsReadOnly = false;
		}
		string temp = path + ".norcom-tmp";
		File.WriteAllText(temp, root.ToJsonString(WriteOptions));
		File.Move(temp, path, overwrite: true);
		int check = ReadXmx(Parse(File.ReadAllText(path)));
		if (check != ramMb)
		{
			throw new InvalidDataException("verify");
		}
		LauncherLog.Write("zomboid memory set to " + ramMb.ToString(CultureInfo.InvariantCulture) + " MB in the game folder");
		return new ZomboidMemoryResult
		{
			Status = ZomboidMemoryStatus.Written,
			Path = path,
			Mb = ramMb,
			Message = "Project Zomboid will use " + RamBudget.FormatMb(ramMb) + " of memory (saved in the game's settings file)."
		};
	}

	/// <summary>The -Xmx the game will really start with, or 0 when the file is missing or has none.</summary>
	public static int ReadGameMb(string installDir)
	{
		string path = GameFile(installDir);
		if (path.Length == 0)
		{
			return 0;
		}
		try
		{
			return File.Exists(path) ? ReadXmx(Parse(File.ReadAllText(path))) : 0;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return 0;
		}
	}

	public static int ReadCurrentMb(string jsonPath)
	{
		if (string.IsNullOrWhiteSpace(jsonPath) || !File.Exists(jsonPath))
		{
			return GameDefaultMb;
		}
		try
		{
			int mb = ReadXmx(Parse(File.ReadAllText(jsonPath)));
			return mb > 0 ? mb : GameDefaultMb;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return GameDefaultMb;
		}
	}

	public static int ReadXmx(JsonObject? obj)
	{
		if (obj?["vmArgs"] is not JsonArray array)
		{
			return 0;
		}
		int found = 0;
		for (int i = 0; i < array.Count; i++)
		{
			if (TryText(array[i], out string text) && text.StartsWith("-Xmx", StringComparison.OrdinalIgnoreCase))
			{
				int mb = ParseSize(text.Substring(4));
				if (mb > 0)
				{
					found = mb; // The JVM uses the last -Xmx it sees.
				}
			}
		}
		return found;
	}

	/// <summary>Parses JVM sizes such as 8g, 8192m, 8388608k or 8589934592 into megabytes.</summary>
	public static int ParseSize(string value)
	{
		string text = (value ?? "").Trim();
		if (text.Length == 0)
		{
			return 0;
		}
		char unit = char.ToLowerInvariant(text[text.Length - 1]);
		string digits = char.IsDigit(unit) ? text : text.Substring(0, text.Length - 1);
		if (!long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out long number) || number <= 0)
		{
			return 0;
		}
		long mb = unit switch
		{
			'g' => number * 1024L,
			'm' => number,
			'k' => number / 1024L,
			_ when char.IsDigit(unit) => number / (1024L * 1024L),
			_ => 0L
		};
		return mb > int.MaxValue ? 0 : (int)mb;
	}

	public static string WithHeap(string url, int ramMb)
	{
		if (ramMb < 512 || string.IsNullOrEmpty(url))
		{
			return url ?? "";
		}
		string arg = "-Xmx" + ramMb.ToString(CultureInfo.InvariantCulture) + "m";
		return url.Contains("//", StringComparison.Ordinal) ? url + "%20" + arg : url + "//" + arg;
	}

	/// <summary>Sets every -Xmx in the top-level vmArgs (adds one if missing). An -Xms above the new -Xmx is lowered to match. Returns true when anything changed.</summary>
	private static bool SetHeap(JsonObject obj, int ramMb)
	{
		JsonArray array = obj["vmArgs"] as JsonArray ?? new JsonArray();
		string xmx = "-Xmx" + ramMb.ToString(CultureInfo.InvariantCulture) + "m";
		string xms = "-Xms" + ramMb.ToString(CultureInfo.InvariantCulture) + "m";
		bool changed = obj["vmArgs"] is not JsonArray;
		bool sawMx = false;
		for (int i = 0; i < array.Count; i++)
		{
			if (!TryText(array[i], out string text))
			{
				continue;
			}
			if (text.StartsWith("-Xmx", StringComparison.OrdinalIgnoreCase))
			{
				if (!string.Equals(text, xmx, StringComparison.Ordinal))
				{
					array[i] = xmx;
					changed = true;
				}
				sawMx = true;
			}
			else if (text.StartsWith("-Xms", StringComparison.OrdinalIgnoreCase) && ParseSize(text.Substring(4)) > ramMb)
			{
				array[i] = xms;
				changed = true;
			}
		}
		if (!sawMx)
		{
			array.Add(xmx);
			changed = true;
		}
		obj["vmArgs"] = array;
		return changed;
	}

	/// <summary>Launchers up to 3.0.22 wrote a "vmArgs" array straight under "windows", which is meant to hold only Windows version keys.</summary>
	private static bool RemoveStrayWindowsArgs(JsonObject root)
	{
		if (root["windows"] is JsonObject windows && windows["vmArgs"] is JsonArray)
		{
			windows.Remove("vmArgs");
			return true;
		}
		return false;
	}

	private static bool TryText(JsonNode? node, out string text)
	{
		text = "";
		if (node is JsonValue value && value.TryGetValue<string>(out string? s) && s != null)
		{
			text = s;
			return true;
		}
		return false;
	}

	private static JsonObject? Parse(string text)
	{
		try
		{
			return JsonNode.Parse(text) as JsonObject;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static bool DefaultGrantWriteAccess(string path)
	{
		if (!OperatingSystem.IsWindows())
		{
			return false;
		}
		try
		{
			// *S-1-5-32-545 is the built-in Users group; the grant covers this one file only.
			ProcessStartInfo info = new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "icacls.exe"))
			{
				UseShellExecute = true,
				Verb = "runas",
				WindowStyle = ProcessWindowStyle.Hidden,
				Arguments = "\"" + path + "\" /grant *S-1-5-32-545:M"
			};
			using Process? process = Process.Start(info);
			if (process == null)
			{
				return false;
			}
			process.WaitForExit(30000);
			return process.HasExited && process.ExitCode == 0;
		}
		catch (Win32Exception ex)
		{
			LauncherLog.Write("zomboid memory grant declined " + ex.NativeErrorCode.ToString(CultureInfo.InvariantCulture));
			return false;
		}
	}
}
