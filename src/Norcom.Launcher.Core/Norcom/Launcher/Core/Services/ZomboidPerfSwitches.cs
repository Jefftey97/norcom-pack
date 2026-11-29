using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Norcom.Launcher.Core.Services;

/// <summary>
/// PzPerformanceFixes ships some Viewpoint speed-ups switched off by default. Each one checks Viewpoint's class files
/// itself and does nothing (one log line) when they are not the version it was proven on. On Play the launcher turns
/// these on by creating Zomboid/alexclientfixes-NAME.properties with mode=on, but only when that file does not exist
/// yet: a player who already has the file (on, off or verify) keeps their choice. Approved by Jeffrey (Nov 28, 2026).
/// </summary>
public static class ZomboidPerfSwitches
{
	public static readonly string[] Names = { "vpshellfast", "vpasync", "packscratch", "lightscratch" };

	public static string FileFor(string name) => "alexclientfixes-" + name + ".properties";

	public static string Apply(string userZomboidDir)
	{
		if (string.IsNullOrWhiteSpace(userZomboidDir) || !Directory.Exists(userZomboidDir))
		{
			return "";
		}
		List<string> turnedOn = new List<string>();
		for (int i = 0; i < Names.Length; i++)
		{
			string path = Path.Combine(userZomboidDir, FileFor(Names[i]));
			if (File.Exists(path))
			{
				continue;
			}
			string temp = path + ".norcom-tmp";
			File.WriteAllText(temp, "mode=on\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			File.Move(temp, path, overwrite: false);
			turnedOn.Add(Names[i]);
		}
		return turnedOn.Count == 0 ? "" : "Turned on " + turnedOn.Count + " Project Zomboid speed-ups for smoother 3D play.";
	}
}
