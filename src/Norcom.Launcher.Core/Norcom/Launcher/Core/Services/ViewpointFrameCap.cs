using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Norcom.Launcher.Core.Services;

/// <summary>
/// Project Viewpoint replaces Zomboid's own FPS option (options.ini frameRate) with its own file,
/// Zomboid/viewpoint-frame-caps.properties. Its "game" line is the in-game cap: a number, "uncapped",
/// or no line at all. NORCOM sets a steady 90 FPS cap once per PC, before Play, and only when the
/// player has not picked a number of their own. A cap the player sets later is never touched again.
/// </summary>
public static class ViewpointFrameCap
{
	public const string FileName = "viewpoint-frame-caps.properties";

	public const string MarkerName = "zomboid-framecap-90.txt";

	public const int DefaultCap = 90;

	public static string ApplyOnce(string zomboidRoot, string launcherHome)
	{
		if (string.IsNullOrEmpty(zomboidRoot) || string.IsNullOrEmpty(launcherHome))
		{
			return "";
		}
		string marker = Path.Combine(launcherHome, MarkerName);
		if (File.Exists(marker))
		{
			return "";
		}
		string path = Path.Combine(zomboidRoot, FileName);
		if (!File.Exists(path))
		{
			// Viewpoint writes this file the first time it runs. Try again on a later Play.
			return "";
		}
		string text = File.ReadAllText(path);
		string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
		string[] lines = text.Split('\n');
		int gameLine = -1;
		for (int i = 0; i < lines.Length; i++)
		{
			string line = lines[i].TrimEnd('\r').Trim();
			if (line.StartsWith("game=", StringComparison.OrdinalIgnoreCase))
			{
				gameLine = i;
				string value = line.Substring(5).Trim();
				if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int own) && own > 0)
				{
					// The player already picked a number: keep it, and never come back.
					File.WriteAllText(marker, "kept " + own.ToString(CultureInfo.InvariantCulture));
					return "";
				}
			}
		}
		string cap = "game=" + DefaultCap.ToString(CultureInfo.InvariantCulture);
		StringBuilder output = new StringBuilder();
		if (gameLine >= 0)
		{
			for (int i = 0; i < lines.Length; i++)
			{
				string ending = lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "";
				output.Append(i == gameLine ? cap + ending : lines[i]);
				if (i < lines.Length - 1)
				{
					output.Append('\n');
				}
			}
		}
		else
		{
			output.Append(text);
			if (text.Length > 0 && !text.EndsWith("\n", StringComparison.Ordinal))
			{
				output.Append(newline);
			}
			output.Append(cap).Append(newline);
		}
		string temp = path + ".norcom-tmp";
		File.WriteAllText(temp, output.ToString());
		File.Move(temp, path, overwrite: true);
		File.WriteAllText(marker, "set " + DefaultCap.ToString(CultureInfo.InvariantCulture));
		return "Project Zomboid frame rate capped at " + DefaultCap.ToString(CultureInfo.InvariantCulture) + " FPS for smoother play (change it in the game's Display options).";
	}
}
