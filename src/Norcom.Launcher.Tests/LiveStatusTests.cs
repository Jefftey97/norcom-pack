using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Norcom.Launcher.Core.Models;
using Norcom.Launcher.Core.Services;
using Xunit;

namespace Norcom.Launcher.Tests;

/// <summary>Launcher 3.0.22: who's online, "server's up" alerts and the alert setting.</summary>
public class LiveStatusTests
{
	[Fact]
	public void NamesAreCleanedDedupedAndPlaceholdersDropped()
	{
		var names = PlayerNames.Clean(new[] { "Alex", "  ", "§aSam§r", "alex", "Anonymous Player", "Kim\u0007", null! });
		Assert.Equal(new[] { "Alex", "Sam", "Kim" }, names);
	}

	[Fact]
	public void LongNamesAndHugeListsAreCapped()
	{
		var names = PlayerNames.Clean(Enumerable.Range(0, 100).Select(i => "Player" + i + new string('x', 50)));
		Assert.Equal(PlayerNames.MaxNames, names.Count);
		Assert.All(names, n => Assert.True(n.Length <= PlayerNames.MaxNameLength));
	}

	[Theory]
	[InlineData(new string[0], 0, "")]
	[InlineData(new[] { "Alex" }, 1, "Alex")]
	[InlineData(new[] { "Alex", "Sam" }, 2, "Alex and Sam")]
	[InlineData(new[] { "Alex", "Sam", "Kim" }, 3, "Alex, Sam and Kim")]
	[InlineData(new[] { "Alex", "Sam", "Kim", "Jo", "Lee" }, 5, "Alex, Sam, Kim, Jo and 1 more")]
	[InlineData(new[] { "Alex", "Sam" }, 6, "Alex, Sam and 4 more")]
	public void NamesFormatForTheCard(string[] names, int count, string expected)
	{
		Assert.Equal(expected, PlayerNames.Format(names, count));
	}

	[Fact]
	public void MinecraftPingCarriesCleanNamesButDetailStaysPrivate()
	{
		var status = HomeStatusClient.FromPing(new ServerStatus(true, 2, 20, "motd", 10, new[] { "Alex", "Anonymous Player", "Sam" }, ""));
		Assert.Equal(new[] { "Alex", "Sam" }, status.Names);
		Assert.DoesNotContain("Alex", status.Detail);
	}

	[Fact]
	public void UnreachableMinecraftHasNoNames()
	{
		var status = HomeStatusClient.FromPing(new ServerStatus(false, 0, 0, "", -1, new[] { "Alex" }, "Timed out."));
		Assert.Empty(status.Names);
	}

	[Fact]
	public void ZomboidPlayerReplyParses()
	{
		var reply = new List<byte> { 0xFF, 0xFF, 0xFF, 0xFF, 0x44, 2 };
		foreach (var name in new[] { "Alex", "Sam" })
		{
			reply.Add(0);
			reply.AddRange(Encoding.UTF8.GetBytes(name));
			reply.Add(0);
			reply.AddRange(new byte[8]);
		}
		Assert.Equal(new[] { "Alex", "Sam" }, ZomboidStatusClient.ParsePlayers(reply.ToArray()));
	}

	[Fact]
	public void ZomboidPlayerReplyRejectsOtherPacketsAndSurvivesTruncation()
	{
		Assert.Null(ZomboidStatusClient.ParsePlayers(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x49, 0 }));
		Assert.Null(ZomboidStatusClient.ParsePlayers(new byte[] { 1, 2, 3 }));
		var truncated = new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x44, 5, 0, (byte)'A', (byte)'l' };
		Assert.Empty(ZomboidStatusClient.ParsePlayers(truncated)!);
	}

	[Fact]
	public void OpeningTheLauncherWhileTheServerIsUpNeverAlerts()
	{
		var watch = new ServerUpWatch();
		Assert.False(watch.Observe(true));
		Assert.False(watch.Observe(true));
	}

	[Fact]
	public void ServerComingUpAlertsOnce()
	{
		var watch = new ServerUpWatch();
		Assert.False(watch.Observe(false));
		Assert.False(watch.Observe(false));
		Assert.True(watch.Observe(true));
		Assert.False(watch.Observe(true));
	}

	[Fact]
	public void OneDroppedCheckDoesNotAlert()
	{
		var watch = new ServerUpWatch();
		Assert.False(watch.Observe(true));
		Assert.False(watch.Observe(false));
		Assert.False(watch.Observe(true));
	}

	[Fact]
	public void ServerRestartAlertsAgain()
	{
		var watch = new ServerUpWatch();
		watch.Observe(false); watch.Observe(false);
		Assert.True(watch.Observe(true));
		watch.Observe(false); watch.Observe(false);
		Assert.True(watch.Observe(true));
	}

	[Fact]
	public void AlertSettingDefaultsOnAndRoundTrips()
	{
		string path = Path.Combine(Path.GetTempPath(), "norcom-alerts-" + Guid.NewGuid().ToString("n") + ".json");
		try
		{
			Assert.True(LauncherSettings.Load(path).ServerUpAlerts);
			File.WriteAllText(path, "{\"LauncherSounds\":true,\"SomethingNew\":1}");
			Assert.True(LauncherSettings.Load(path).ServerUpAlerts);
			var settings = LauncherSettings.Load(path);
			settings.ServerUpAlerts = false;
			settings.Save(path);
			var again = LauncherSettings.Load(path);
			Assert.False(again.ServerUpAlerts);
			Assert.True(again.LauncherSounds);
			Assert.False(again.Extra.ContainsKey("ServerUpAlerts"));
			Assert.True(again.Extra.ContainsKey("SomethingNew"));
		}
		finally
		{
			File.Delete(path);
		}
	}
}
