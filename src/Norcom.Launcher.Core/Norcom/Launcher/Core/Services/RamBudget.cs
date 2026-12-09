using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Norcom.Launcher.Core.Text;

namespace Norcom.Launcher.Core.Services;

public sealed class RamBudget
{
	public const int StepMb = 512;

	public const int PreferredFloorMb = 2048;

	public const int ReserveFloorMb = 4096;

	public bool Known { get; init; }

	public int TotalMb { get; init; }

	public int AvailableMb { get; init; }

	public int ReserveMb { get; init; }

	public int SafeMaxMb { get; init; }

	public int FloorMb { get; init; }

	public int RecommendedMb { get; init; }

	public int ChosenMb { get; init; }

	public string Warning { get; init; } = "";

	public string Caption { get; init; } = "";

	/// <summary>One plain line for the card: the most this PC can give the game.</summary>
	public string Headroom => !Known ? "You can give this game up to " + FormatMb(SafeMaxMb) + "." : SafeMaxMb <= 0 ? "This PC does not have memory to spare for this game." : "You can give this game up to " + FormatMb(SafeMaxMb) + " of your " + FormatMb(TotalMb) + ".";

	/// <summary>What the game's own settings file says right now (Project Zomboid). Empty for games that have none.</summary>
	public string FileNote { get; init; } = "";

	public RamBudget WithFileNote(string note)
	{
		return new RamBudget
		{
			Known = Known,
			TotalMb = TotalMb,
			AvailableMb = AvailableMb,
			ReserveMb = ReserveMb,
			SafeMaxMb = SafeMaxMb,
			FloorMb = FloorMb,
			RecommendedMb = RecommendedMb,
			ChosenMb = ChosenMb,
			Warning = Warning,
			Caption = Caption,
			FileNote = note ?? ""
		};
	}

	public static RamBudget Create(long totalBytes, long availableBytes, int requestedMb)
	{
		if (totalBytes <= 0)
		{
			int fallback = requestedMb <= 0 ? 4096 : Math.Clamp(requestedMb, PreferredFloorMb, 16384);
			return new RamBudget
			{
				Known = false,
				SafeMaxMb = 16384,
				FloorMb = PreferredFloorMb,
				RecommendedMb = 4096,
				ChosenMb = fallback,
				Caption = "Installed memory was not detected, so this slider stays within 2 GB and 16 GB."
			};
		}
		int totalMb = (int)Math.Min(int.MaxValue, totalBytes / (1024L * 1024L));
		int reserve = Math.Max(totalMb / 4, ReserveFloorMb);
		int safe = Math.Max(0, totalMb - reserve) / StepMb * StepMb;
		int floor = safe >= PreferredFloorMb ? PreferredFloorMb : safe;
		int recommend = safe == 0 ? 0 : Math.Min(safe, Math.Max(6144, totalMb / 4));
		recommend = recommend / StepMb * StepMb;
		if (recommend < floor)
		{
			recommend = floor;
		}
		int chosen = requestedMb <= 0 ? recommend : Math.Clamp(requestedMb, floor, Math.Max(floor, safe));
		int availableMb = availableBytes <= 0 ? 0 : (int)Math.Min(int.MaxValue, availableBytes / (1024L * 1024L));
		string warning = WarningFor(chosen, availableMb, availableBytes, safe);
		string caption = CaptionFor(totalMb, safe, reserve);
		return new RamBudget
		{
			Known = true,
			TotalMb = totalMb,
			AvailableMb = availableMb,
			ReserveMb = reserve,
			SafeMaxMb = safe,
			FloorMb = floor,
			RecommendedMb = recommend,
			ChosenMb = chosen,
			Warning = warning,
			Caption = caption
		};
	}

	public static RamBudget ForUnchangedSlider(long totalBytes, long availableBytes, int actualMb)
	{
		int snapped = Snap(actualMb);
		RamBudget shape = Create(totalBytes, availableBytes, snapped <= 0 ? 1 : snapped);
		int floor = shape.FloorMb;
		if (snapped > 0 && snapped < floor)
		{
			floor = snapped;
		}
		int cap = Math.Max(floor, shape.SafeMaxMb);
		int chosen = snapped <= 0 ? floor : Math.Clamp(snapped, floor, cap);
		return new RamBudget
		{
			Known = shape.Known,
			TotalMb = shape.TotalMb,
			AvailableMb = shape.AvailableMb,
			ReserveMb = shape.ReserveMb,
			SafeMaxMb = shape.SafeMaxMb,
			FloorMb = floor,
			RecommendedMb = shape.RecommendedMb,
			ChosenMb = chosen,
			Warning = WarningFor(chosen, shape.AvailableMb, availableBytes, shape.SafeMaxMb),
			Caption = shape.Caption
		};
	}

	private static int Snap(int mb)
	{
		if (mb <= 0)
		{
			return 0;
		}
		int snapped = (int)(Math.Round(mb / (double)StepMb, MidpointRounding.AwayFromZero) * StepMb);
		return Math.Max(StepMb, snapped);
	}

	private static string CaptionFor(int totalMb, int safe, int reserve)
	{
		if (safe == 0)
		{
			return "Installed memory does not leave a safe amount to dedicate. " + FormatMb(reserve) + " stays reserved for the operating system. Memory other programs are using right now does not change this.";
		}
		return "Installed memory is " + FormatMb(totalMb) + ". The slider can use up to " + FormatMb(safe) + ". " + FormatMb(reserve) + " stays reserved for the operating system. Memory other programs are using right now does not lower this cap.";
	}

	private static string WarningFor(int chosenMb, int availableMb, long availableBytes, int safeMb)
	{
		if (availableMb <= 0 || chosenMb <= availableMb)
		{
			return "";
		}
		return "Only " + FormatBytes(availableBytes) + " is free right now because other programs are using memory. That is not a permanent limit. The slider still goes up to " + FormatMb(safeMb) + " of the installed memory.";
	}

	public static string FormatMb(int mb)
	{
		return FormatBytes(mb * 1024L * 1024L);
	}

	public static string FormatBytes(long bytes)
	{
		double gb = bytes / (1024d * 1024d * 1024d);
		string text = gb >= 10d ? Math.Round(gb).ToString("0", CultureInfo.InvariantCulture) : gb.ToString("0.#", CultureInfo.InvariantCulture);
		return text + " GB";
	}
}

public static class HostMemory
{
	public static Func<(long Total, long Available)>? Override { get; set; }

	public static (long Total, long Available) Read()
	{
		if (Override != null)
		{
			try
			{
				return Override();
			}
			catch (Exception ex)
			{
				LauncherLog.Write("memory probe " + ex.GetType().Name);
				return (0L, 0L);
			}
		}
		if (OperatingSystem.IsWindows())
		{
			return ReadWindows();
		}
		try
		{
			return ParseMeminfo(File.ReadAllText("/proc/meminfo"));
		}
		catch (Exception ex)
		{
			LauncherLog.Write("memory probe " + ex.GetType().Name);
			return (0L, 0L);
		}
	}

	public static (long Total, long Available) ParseMeminfo(string text)
	{
		long total = 0L;
		long available = 0L;
		string[] lines = (text ?? "").Split('\n');
		for (int i = 0; i < lines.Length; i++)
		{
			string line = lines[i].Trim();
			if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
			{
				total = Kib(line) * 1024L;
			}
			else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
			{
				available = Kib(line) * 1024L;
			}
		}
		return (total, available);
	}

	private static long Kib(string line)
	{
		string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		return parts.Length > 1 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : 0L;
	}

	private static (long Total, long Available) ReadWindows()
	{
		try
		{
			MemoryStatusEx status = new MemoryStatusEx
			{
				dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>()
			};
			if (!GlobalMemoryStatusEx(ref status) || status.ullTotalPhys == 0)
			{
				return (0L, 0L);
			}
			return ((long)status.ullTotalPhys, (long)status.ullAvailPhys);
		}
		catch (Exception ex)
		{
			LauncherLog.Write("memory probe " + ex.GetType().Name);
			return (0L, 0L);
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
	private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
	private struct MemoryStatusEx
	{
		public uint dwLength;

		public uint dwMemoryLoad;

		public ulong ullTotalPhys;

		public ulong ullAvailPhys;

		public ulong ullTotalPageFile;

		public ulong ullAvailPageFile;

		public ulong ullTotalVirtual;

		public ulong ullAvailVirtual;

		public ulong ullAvailExtendedVirtual;
	}
}

public readonly record struct CpuInfo(string Name, int Cores, int Threads, int Mhz);

public static class HostCpu
{
	public static Func<CpuInfo>? Override { get; set; }

	public static CpuInfo Read()
	{
		if (Override != null)
		{
			try
			{
				return Override();
			}
			catch (Exception ex)
			{
				LauncherLog.Write("cpu probe " + ex.GetType().Name);
				return new CpuInfo("", 0, Environment.ProcessorCount, 0);
			}
		}
		if (OperatingSystem.IsWindows())
		{
			return ReadWindows();
		}
		try
		{
			return ParseCpuinfo(File.Exists("/proc/cpuinfo") ? File.ReadAllText("/proc/cpuinfo") : "");
		}
		catch (Exception ex)
		{
			LauncherLog.Write("cpu probe " + ex.GetType().Name);
			return new CpuInfo("", 0, Environment.ProcessorCount, 0);
		}
	}

	public static CpuInfo ParseCpuinfo(string text)
	{
		string name = "";
		int mhz = 0;
		int cores = 0;
		int threads = 0;
		string[] lines = (text ?? "").Split('\n');
		for (int i = 0; i < lines.Length; i++)
		{
			string line = lines[i];
			int split = line.IndexOf(':');
			if (split <= 0)
			{
				continue;
			}
			string key = line.Substring(0, split).Trim();
			string value = line.Substring(split + 1).Trim();
			if (name.Length == 0 && key.Equals("model name", StringComparison.Ordinal))
			{
				name = value;
			}
			else if (mhz == 0 && key.Equals("cpu MHz", StringComparison.Ordinal) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double clock))
			{
				mhz = (int)Math.Round(clock);
			}
			else if (key.Equals("cpu cores", StringComparison.Ordinal) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int reported) && reported > cores)
			{
				cores = reported;
			}
			else if (key.Equals("processor", StringComparison.Ordinal))
			{
				threads++;
			}
		}
		if (threads <= 0)
		{
			threads = Environment.ProcessorCount;
		}
		if (cores <= 0)
		{
			cores = threads;
		}
		return new CpuInfo(name, cores, threads, mhz);
	}

	private static CpuInfo ReadWindows()
	{
		try
		{
			var rows = WmiQuery.Rows("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor", "Name", "NumberOfCores", "NumberOfLogicalProcessors", "MaxClockSpeed");
			if (rows == null || rows.Count == 0)
			{
				return new CpuInfo("", 0, Environment.ProcessorCount, 0);
			}
			string name = "";
			int cores = 0;
			int threads = 0;
			int mhz = 0;
			for (int i = 0; i < rows.Count; i++)
			{
				if (name.Length == 0)
				{
					name = WmiQuery.Text(rows[i], "Name");
				}
				cores += (int)WmiQuery.Number(rows[i], "NumberOfCores");
				threads += (int)WmiQuery.Number(rows[i], "NumberOfLogicalProcessors");
				int clock = (int)WmiQuery.Number(rows[i], "MaxClockSpeed");
				if (clock > mhz)
				{
					mhz = clock;
				}
			}
			if (threads <= 0)
			{
				threads = Environment.ProcessorCount;
			}
			if (cores <= 0)
			{
				cores = threads;
			}
			return new CpuInfo(name, cores, threads, mhz);
		}
		catch (Exception ex)
		{
			LauncherLog.Write("cpu probe " + ex.GetType().Name);
			return new CpuInfo("", 0, Environment.ProcessorCount, 0);
		}
	}
}
