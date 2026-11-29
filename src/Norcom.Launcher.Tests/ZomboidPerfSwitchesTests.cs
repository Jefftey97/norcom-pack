using System;
using System.IO;
using Norcom.Launcher.Core.Services;
using Xunit;

namespace Norcom.Launcher.Tests;

public class ZomboidPerfSwitchesTests
{
	private static string NewDir()
	{
		string dir = Path.Combine(Path.GetTempPath(), "norcom-perfswitch-" + Guid.NewGuid().ToString("n"));
		Directory.CreateDirectory(dir);
		return dir;
	}

	[Fact]
	public void MissingSwitchesAreTurnedOn()
	{
		string dir = NewDir();
		string note = ZomboidPerfSwitches.Apply(dir);
		foreach (string name in ZomboidPerfSwitches.Names)
		{
			Assert.Equal("mode=on\r\n", File.ReadAllText(Path.Combine(dir, ZomboidPerfSwitches.FileFor(name))));
		}
		Assert.Contains("4", note);
	}

	[Fact]
	public void PlayersOwnChoiceIsKept()
	{
		string dir = NewDir();
		string off = Path.Combine(dir, ZomboidPerfSwitches.FileFor("vpasync"));
		File.WriteAllText(off, "mode=off\n");
		ZomboidPerfSwitches.Apply(dir);
		Assert.Equal("mode=off\n", File.ReadAllText(off));
	}

	[Fact]
	public void SecondPlayChangesNothing()
	{
		string dir = NewDir();
		ZomboidPerfSwitches.Apply(dir);
		Assert.Equal("", ZomboidPerfSwitches.Apply(dir));
	}

	[Fact]
	public void MissingZomboidFolderIsLeftAlone()
	{
		string dir = Path.Combine(Path.GetTempPath(), "norcom-perfswitch-missing-" + Guid.NewGuid().ToString("n"));
		Assert.Equal("", ZomboidPerfSwitches.Apply(dir));
		Assert.False(Directory.Exists(dir));
	}
}
