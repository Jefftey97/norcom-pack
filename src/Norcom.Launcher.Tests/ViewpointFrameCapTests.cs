using System;
using System.IO;
using Norcom.Launcher.Core.Services;
using Xunit;

namespace Norcom.Launcher.Tests;

public class ViewpointFrameCapTests
{
	private static (string Zomboid, string Home) NewDirs()
	{
		string root = Path.Combine(Path.GetTempPath(), "norcom-framecap-" + Guid.NewGuid().ToString("n"));
		string zomboid = Path.Combine(root, "Zomboid");
		string home = Path.Combine(root, "home");
		Directory.CreateDirectory(zomboid);
		Directory.CreateDirectory(home);
		return (zomboid, home);
	}

	private static string Caps(string zomboid) => Path.Combine(zomboid, ViewpointFrameCap.FileName);

	[Fact]
	public void UncappedBecomesNinetyAndKeepsOtherLines()
	{
		var (zomboid, home) = NewDirs();
		File.WriteAllText(Caps(zomboid), "#comment\r\ngame=uncapped\r\nmenu=60\r\nversion=2\r\n");
		string note = ViewpointFrameCap.ApplyOnce(zomboid, home);
		Assert.Equal("#comment\r\ngame=90\r\nmenu=60\r\nversion=2\r\n", File.ReadAllText(Caps(zomboid)));
		Assert.Contains("90 FPS", note);
		Assert.True(File.Exists(Path.Combine(home, ViewpointFrameCap.MarkerName)));
	}

	[Fact]
	public void PlayersOwnNumberIsKept()
	{
		var (zomboid, home) = NewDirs();
		File.WriteAllText(Caps(zomboid), "game=144\nmenu=60\nversion=2\n");
		Assert.Equal("", ViewpointFrameCap.ApplyOnce(zomboid, home));
		Assert.Equal("game=144\nmenu=60\nversion=2\n", File.ReadAllText(Caps(zomboid)));
		Assert.True(File.Exists(Path.Combine(home, ViewpointFrameCap.MarkerName)));
	}

	[Fact]
	public void MissingGameLineIsAdded()
	{
		var (zomboid, home) = NewDirs();
		File.WriteAllText(Caps(zomboid), "menu=60\nversion=2");
		ViewpointFrameCap.ApplyOnce(zomboid, home);
		Assert.Equal("menu=60\nversion=2\ngame=90\n", File.ReadAllText(Caps(zomboid)));
	}

	[Fact]
	public void MissingFileIsLeftForALaterPlay()
	{
		var (zomboid, home) = NewDirs();
		Assert.Equal("", ViewpointFrameCap.ApplyOnce(zomboid, home));
		Assert.False(File.Exists(Caps(zomboid)));
		Assert.False(File.Exists(Path.Combine(home, ViewpointFrameCap.MarkerName)));
	}

	[Fact]
	public void OnlyOncePerPcSoALaterChoiceSticks()
	{
		var (zomboid, home) = NewDirs();
		File.WriteAllText(Caps(zomboid), "game=uncapped\n");
		ViewpointFrameCap.ApplyOnce(zomboid, home);
		File.WriteAllText(Caps(zomboid), "game=uncapped\n");
		Assert.Equal("", ViewpointFrameCap.ApplyOnce(zomboid, home));
		Assert.Equal("game=uncapped\n", File.ReadAllText(Caps(zomboid)));
	}
}
