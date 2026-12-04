using System;
using System.Collections.Generic;

namespace Norcom.Launcher.Core.Services;

public sealed class HomeStatus
{
	public bool ShowOnline { get; init; }

	public string Headline { get; init; } = "Unknown";

	public string PlayersText { get; init; } = "—";

	public string Detail { get; init; } = "";

	public string Source { get; init; } = "";

	/// <summary>Who is on the Minecraft server right now, cleaned by <see cref="PlayerNames.Clean"/>.</summary>
	public IReadOnlyList<string> Names { get; init; } = Array.Empty<string>();
}
