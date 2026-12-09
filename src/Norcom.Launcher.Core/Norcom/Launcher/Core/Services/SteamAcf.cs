using System;
using System.Collections.Generic;
using System.Text;

namespace Norcom.Launcher.Core.Services;

/// <summary>
/// A node in Steam's text KeyValues format (.acf / .vdf). A node holds either a string value or child nodes.
/// Child order is kept so a file written back looks the way Steam wrote it.
/// </summary>
public sealed class AcfNode
{
	public string? Value { get; set; }

	public List<KeyValuePair<string, AcfNode>> Children { get; } = new List<KeyValuePair<string, AcfNode>>();

	public AcfNode? this[string key]
	{
		get
		{
			for (int i = 0; i < Children.Count; i++)
			{
				if (string.Equals(Children[i].Key, key, StringComparison.OrdinalIgnoreCase))
				{
					return Children[i].Value;
				}
			}
			return null;
		}
	}

	public string Text(string key)
	{
		return this[key]?.Value ?? "";
	}

	public bool Remove(string key)
	{
		for (int i = 0; i < Children.Count; i++)
		{
			if (string.Equals(Children[i].Key, key, StringComparison.OrdinalIgnoreCase))
			{
				Children.RemoveAt(i);
				return true;
			}
		}
		return false;
	}

	public void Set(string key, string value)
	{
		for (int i = 0; i < Children.Count; i++)
		{
			if (string.Equals(Children[i].Key, key, StringComparison.OrdinalIgnoreCase))
			{
				Children[i].Value.Value = value;
				return;
			}
		}
		Children.Add(new KeyValuePair<string, AcfNode>(key, new AcfNode { Value = value }));
	}
}

public static class SteamAcf
{
	/// <summary>Parses the text; returns the top object (for example "AppState" or "AppWorkshop"), or null when the text is not KeyValues.</summary>
	public static AcfNode? Parse(string? text, out string rootName)
	{
		rootName = "";
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		int pos = 0;
		AcfNode holder = new AcfNode();
		try
		{
			ReadChildren(text, ref pos, holder, topLevel: true);
		}
		catch (FormatException)
		{
			return null;
		}
		if (holder.Children.Count == 0 || holder.Children[0].Value.Value != null)
		{
			return null;
		}
		rootName = holder.Children[0].Key;
		return holder.Children[0].Value;
	}

	public static string Write(string rootName, AcfNode root)
	{
		StringBuilder sb = new StringBuilder();
		WriteNode(sb, rootName, root, 0);
		return sb.ToString();
	}

	private static void WriteNode(StringBuilder sb, string key, AcfNode node, int depth)
	{
		string indent = new string('\t', depth);
		if (node.Value != null)
		{
			sb.Append(indent).Append('"').Append(Escape(key)).Append("\"\t\t\"").Append(Escape(node.Value)).Append("\"\n");
			return;
		}
		sb.Append(indent).Append('"').Append(Escape(key)).Append("\"\n").Append(indent).Append("{\n");
		for (int i = 0; i < node.Children.Count; i++)
		{
			WriteNode(sb, node.Children[i].Key, node.Children[i].Value, depth + 1);
		}
		sb.Append(indent).Append("}\n");
	}

	private static string Escape(string text)
	{
		return text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
	}

	private static void ReadChildren(string text, ref int pos, AcfNode parent, bool topLevel)
	{
		while (true)
		{
			SkipSpace(text, ref pos);
			if (pos >= text.Length)
			{
				if (!topLevel)
				{
					throw new FormatException("unterminated");
				}
				return;
			}
			if (text[pos] == '}')
			{
				if (topLevel)
				{
					throw new FormatException("stray brace");
				}
				pos++;
				return;
			}
			string key = ReadToken(text, ref pos);
			SkipSpace(text, ref pos);
			if (pos >= text.Length)
			{
				throw new FormatException("missing value");
			}
			AcfNode child = new AcfNode();
			if (text[pos] == '{')
			{
				pos++;
				ReadChildren(text, ref pos, child, topLevel: false);
			}
			else
			{
				child.Value = ReadToken(text, ref pos);
			}
			parent.Children.Add(new KeyValuePair<string, AcfNode>(key, child));
		}
	}

	private static string ReadToken(string text, ref int pos)
	{
		if (text[pos] != '"')
		{
			int start = pos;
			while (pos < text.Length && !char.IsWhiteSpace(text[pos]) && text[pos] != '{' && text[pos] != '}')
			{
				pos++;
			}
			if (pos == start)
			{
				throw new FormatException("token");
			}
			return text.Substring(start, pos - start);
		}
		pos++;
		StringBuilder sb = new StringBuilder();
		while (pos < text.Length && text[pos] != '"')
		{
			if (text[pos] == '\\' && pos + 1 < text.Length)
			{
				pos++;
			}
			sb.Append(text[pos]);
			pos++;
		}
		if (pos >= text.Length)
		{
			throw new FormatException("unterminated string");
		}
		pos++;
		return sb.ToString();
	}

	private static void SkipSpace(string text, ref int pos)
	{
		while (pos < text.Length)
		{
			if (char.IsWhiteSpace(text[pos]))
			{
				pos++;
			}
			else if (text[pos] == '/' && pos + 1 < text.Length && text[pos + 1] == '/')
			{
				while (pos < text.Length && text[pos] != '\n')
				{
					pos++;
				}
			}
			else
			{
				return;
			}
		}
	}
}
