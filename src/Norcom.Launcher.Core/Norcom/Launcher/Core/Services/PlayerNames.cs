using System;
using System.Collections.Generic;
using System.Text;

namespace Norcom.Launcher.Core.Services;

/// <summary>
/// Turns the player names a game server reports into a short "who's on" line for the status cards.
/// Names come from the network, so they are cleaned before they are shown: control characters and
/// Minecraft colour codes are removed, blanks and placeholders dropped, duplicates merged and length capped.
/// </summary>
public static class PlayerNames
{
	public const int MaxNames = 24;

	public const int MaxNameLength = 32;

	public const int ShownNames = 4;

	public static IReadOnlyList<string> Clean(IEnumerable<string>? names)
	{
		List<string> result = new List<string>();
		if (names == null)
		{
			return result;
		}
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string raw in names)
		{
			if (result.Count >= MaxNames)
			{
				break;
			}
			string name = Strip(raw);
			if (name.Length == 0 || IsPlaceholder(name) || !seen.Add(name))
			{
				continue;
			}
			result.Add(name);
		}
		return result;
	}

	/// <summary>"Alex", "Alex and Sam", "Alex, Sam and Kim", "Alex, Sam, Kim, Jo and 3 more". Empty when nobody is named.</summary>
	public static string Format(IReadOnlyList<string> names, int reportedCount = 0)
	{
		if (names == null || names.Count == 0)
		{
			return "";
		}
		int total = Math.Max(names.Count, reportedCount);
		int shown = Math.Min(names.Count, ShownNames);
		int more = total - shown;
		StringBuilder text = new StringBuilder();
		for (int i = 0; i < shown; i++)
		{
			if (i > 0)
			{
				text.Append(i == shown - 1 && more == 0 ? " and " : ", ");
			}
			text.Append(names[i]);
		}
		if (more > 0)
		{
			text.Append(" and ").Append(more).Append(" more");
		}
		return text.ToString();
	}

	private static bool IsPlaceholder(string name)
	{
		// Servers that hide their player list send "Anonymous Player" entries (Minecraft) or empty names (Steam).
		return name.Equals("Anonymous Player", StringComparison.OrdinalIgnoreCase);
	}

	private static string Strip(string? raw)
	{
		if (string.IsNullOrEmpty(raw))
		{
			return "";
		}
		StringBuilder text = new StringBuilder(raw.Length);
		for (int i = 0; i < raw.Length; i++)
		{
			char c = raw[i];
			if (c == '§')
			{
				i++; // Minecraft formatting code: the section sign and the character after it.
				continue;
			}
			if (char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format)
			{
				continue;
			}
			text.Append(c);
		}
		string name = text.ToString().Trim();
		return name.Length > MaxNameLength ? name.Substring(0, MaxNameLength).TrimEnd() : name;
	}
}
