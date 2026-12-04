#nullable enable
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Resources;
using System.Windows.Threading;
using Norcom.Launcher.Core.Text;
using WpfApplication = System.Windows.Application;

namespace Norcom.Launcher.Services;

/// <summary>
/// Shows the "server's up" Windows notification and flashes the taskbar button. It only shows when the
/// launcher window isn't the one in front (minimized or behind other windows); when it is in front the
/// status cards already say so. Clicking the notification brings the launcher back. The notification icon
/// only exists while a notification is showing, so NORCOM never leaves an icon behind in the tray.
/// </summary>
public sealed class ServerAlertNotifier : IDisposable
{
	private readonly Window _window;

	private NotifyIcon? _icon;

	private DispatcherTimer? _hide;

	public ServerAlertNotifier(Window window)
	{
		_window = window;
	}

	public void Show(string game, string detail)
	{
		try
		{
			if (_window.IsActive && _window.WindowState != WindowState.Minimized)
			{
				return;
			}
			Flash();
			NotifyIcon icon = EnsureIcon();
			icon.Visible = true;
			icon.ShowBalloonTip(10000, game + " server is up!", detail, ToolTipIcon.Info);
			_hide ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
			_hide.Stop();
			_hide.Tick -= OnHide;
			_hide.Tick += OnHide;
			_hide.Start();
			LauncherLog.Write("server alert shown: " + game);
		}
		catch (Exception ex)
		{
			LauncherLog.Write("server alert " + ex.GetType().Name);
		}
	}

	private NotifyIcon EnsureIcon()
	{
		if (_icon != null)
		{
			return _icon;
		}
		NotifyIcon icon = new NotifyIcon { Text = "NORCOM Launcher", Visible = false };
		try
		{
			StreamResourceInfo? resource = WpfApplication.GetResourceStream(new Uri("pack://application:,,,/Assets/norcom.ico"));
			icon.Icon = resource != null ? new Icon(resource.Stream) : SystemIcons.Application;
		}
		catch
		{
			icon.Icon = SystemIcons.Application;
		}
		icon.BalloonTipClicked += (_, _) => _window.Dispatcher.Invoke(BringBack);
		icon.Click += (_, _) => _window.Dispatcher.Invoke(BringBack);
		_icon = icon;
		return icon;
	}

	private void BringBack()
	{
		_window.Show();
		if (_window.WindowState == WindowState.Minimized)
		{
			_window.WindowState = WindowState.Normal;
		}
		_window.Activate();
		HideIcon();
	}

	private void OnHide(object? sender, EventArgs e)
	{
		HideIcon();
	}

	private void HideIcon()
	{
		_hide?.Stop();
		if (_icon != null)
		{
			_icon.Visible = false;
		}
	}

	private void Flash()
	{
		IntPtr handle = new WindowInteropHelper(_window).Handle;
		if (handle == IntPtr.Zero)
		{
			return;
		}
		FLASHWINFO info = new FLASHWINFO
		{
			cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(),
			hwnd = handle,
			dwFlags = FLASHW_ALL | FLASHW_TIMERNOFG,
			uCount = 0,
			dwTimeout = 0
		};
		FlashWindowEx(ref info);
	}

	public void Dispose()
	{
		HideIcon();
		_icon?.Dispose();
		_icon = null;
	}

	private const uint FLASHW_ALL = 3;

	private const uint FLASHW_TIMERNOFG = 12;

	[StructLayout(LayoutKind.Sequential)]
	private struct FLASHWINFO
	{
		public uint cbSize;
		public IntPtr hwnd;
		public uint dwFlags;
		public uint uCount;
		public uint dwTimeout;
	}

	[DllImport("user32.dll")]
	private static extern bool FlashWindowEx(ref FLASHWINFO info);
}
