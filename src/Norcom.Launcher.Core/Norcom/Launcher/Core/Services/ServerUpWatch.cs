namespace Norcom.Launcher.Core.Services;

/// <summary>
/// Decides when to tell a friend "the server just came online". One watch per game, so Minecraft and
/// Zomboid never affect each other. It only fires on a change the launcher actually saw: the server missed
/// at least <see cref="DownChecksNeeded"/> checks in a row, then a later check found it online. Opening the
/// launcher while a server is already up never fires, one dropped check never fires, and a server that stays
/// up fires once, not on every check.
/// </summary>
public sealed class ServerUpWatch
{
	public const int DownChecksNeeded = 2;

	private int _downInARow;

	private bool _seenUp;

	/// <summary>Record the result of one status check. Returns true when the server just came online.</summary>
	public bool Observe(bool online)
	{
		if (!online)
		{
			_downInARow++;
			_seenUp = false;
			return false;
		}
		bool cameUp = !_seenUp && _downInARow >= DownChecksNeeded;
		_downInARow = 0;
		_seenUp = true;
		return cameUp;
	}
}
