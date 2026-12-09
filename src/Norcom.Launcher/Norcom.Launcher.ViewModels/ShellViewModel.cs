using System;
using Norcom.Launcher.Core.Updates;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;
using CommunityToolkit.Mvvm.Input;
using Norcom.Launcher.Core;
using Norcom.Launcher.Core.Models;
using Norcom.Launcher.Core.Games;
using Norcom.Launcher.Core.Services;
using Norcom.Launcher.Core.Text;
using Norcom.Launcher.Services;

namespace Norcom.Launcher.ViewModels;

public class ShellViewModel : ObservableObject
{
	private readonly HttpClient _http = QaGates.OfflineCheckRequested() ? QaGates.OfflineClient() : new HttpClient
	{
		Timeout = TimeSpan.FromMinutes(30.0)
	};

	private readonly HttpClient _crashHttp = QaGates.OfflineCheckRequested() ? QaGates.OfflineClient() : new HttpClient(new HttpClientHandler
	{
		AllowAutoRedirect = false
	})
	{
		Timeout = TimeSpan.FromSeconds(12.0)
	};

	private readonly IGameProcessLookup _gameLookup;
    private readonly Func<HttpClient,string,TransferMeter,CancellationToken,Task> _ensureVisualAssets;
    private readonly HttpClient _metadataHttp = QaGates.OfflineCheckRequested()?QaGates.OfflineClient():new HttpClient{Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=262144};

	private readonly HttpClient _authHttp = QaGates.OfflineCheckRequested() ? QaGates.OfflineClient() : MinecraftServicesAuth.CreateHttp();

	private readonly GraphicsService _graphics = new GraphicsService();

	private readonly GraphicsChoiceGate _graphicsChoice = new GraphicsChoiceGate();

	private readonly LauncherSettings _settings;
    private bool _loadingSettings=true;
	private bool _syncingRam;
	private bool _ramFromSpecsPending;
	private MachineSpecs _specs = new MachineSpecs();

	private readonly NorcomSignIn _signIn;

	private CancellationTokenSource? _pump;

	private long _progressEpoch;

	private int? _launchedGamePid;

	private DateTime _gameWatchUntilUtc;

	private CancellationTokenSource? _authCts;

	private string? _packDiscordText;

	private readonly SemaphoreSlim _pinLock = new SemaphoreSlim(1, 1);

	private int _pinFixQueued;

	private string _pinStatus = "fetching";

	private string _pinDetail = "Checking the live server pin";

	[ObservableProperty]
	private LauncherPage page;

	[ObservableProperty]
	private string newsText = "";

	[ObservableProperty]
	private string statusLine = "";

	[ObservableProperty]
	private string progressLabel = "Ready";

	[ObservableProperty]
	private string progressDetail = "";

	[ObservableProperty]
	private double progressFraction;

	[ObservableProperty]
	private bool isBusy;

	[ObservableProperty]
	private bool gameRunning;

	[ObservableProperty]
	private bool isOnline;

	[ObservableProperty]
	private string serverHeadline = "Checking server";

	[ObservableProperty]
	private string playersText = "—";

	[ObservableProperty]
	private string motd = "";

	[ObservableProperty]
	private string latencyText = "";

	[ObservableProperty]
	private bool discordEnabled;

	[ObservableProperty]
	private string? discordUrl;

	[ObservableProperty]
	private string discordInvite = "";

	[ObservableProperty]
	private bool signedIn;

	[ObservableProperty]
	private string accountStatus = "Sign in with Microsoft in Settings. NORCOM does not read the official launcher account, and Play does not start without a verified Minecraft profile.";

	[ObservableProperty]
	private string deviceCodeText = "";

	[ObservableProperty]
	private string crashChannelStatus = "Crash channel is not configured.";

	[ObservableProperty]
	private GraphicsTier selectedTier = GraphicsTier.High;

	[ObservableProperty]
	private bool autoOn;

	[ObservableProperty]
	private double memoryMb = 6144.0;

	[ObservableProperty]
	private bool launcherSounds;

	[ObservableProperty]
	private bool closeToTray = true;

	[ObservableProperty]
	private bool reduceMotion;

	[ObservableProperty]
	private bool pauseWhilePlaying = true;

	[ObservableProperty]
	private double neonPhase;

	[ObservableProperty]
	private double glow = 0.8;

	[ObservableProperty]
	private bool animationsPaused;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private RelayCommand<LauncherPage>? selectPageCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? playCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand<GraphicsTier>? applyTierCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? applyAutoCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? fixVisualsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? repairCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? checkUpdatesCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? refreshServerCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private RelayCommand? openDiscordCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private RelayCommand? openGameFolderCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private RelayCommand? openScreenshotsFolderCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? sendDiagnosticCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private RelayCommand? openPrismDownloadCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand<string>? chooseTexturePackCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? signInBrowserCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? signInDeviceCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private RelayCommand? cancelSignInCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? signOutCommand;

	public string VersionText => "Launcher " + NorcomVersion.Current;

	public string Wordmark => "NORCOM";

	public bool IsHome => Page == LauncherPage.Home;

	public bool IsSettings => Page == LauncherPage.Settings;

	public bool IsGraphics => Page == LauncherPage.Graphics;
	public bool IsMinecraftPage => Page == LauncherPage.Minecraft;
	public bool IsZomboidPage => Page == LauncherPage.Zomboid;

	public bool CanPlay => Active.CanPlay(QaGates.OfflineCheckRequested(), IsBusy, GameRunning);

	public string PlayAccountText => AccountStatus;

	private IGame _active;
	private IGame Active => _active ?? GameHost.Minecraft;
	public IGame ActiveGame => Active;
	public string PlayLabel => Active.PlayLabel(GameRunning);
    public string PlayAvailability => Active.Availability(QaGates.OfflineCheckRequested(), IsBusy, GameRunning);
	public bool IsZomboid => Active.PasswordEnabled;
	public bool PasswordEnabled => Active.PasswordEnabled;
	public bool CanStopSelectedGame => Active.CanStop(NorcomPaths.GameLockPath);
	public string SessionNote => Active.SessionNote;
	public string PasswordPrompt => Active.PasswordPrompt;
	public string AccountTitle => Active.AccountTitle;
	public string AccountBody => Active.AccountBody;
	public string AccountFine => Active.AccountFine;
	public string AccountAction => Active.AccountAction;
	public string ClientPackDetail => Active.ClientPackDetail(PinDetail);
	public bool ChecksPackOnPlay => Active.ChecksPackOnPlay;
	public string PackCheckNote => Active.PackCheckNote;
	public string StopGameTitle => Active.Title;
	public string ActiveTexturePack => Active.TexturePackName();
	public string TextureChoiceLabel => Active.TextureLabel();
	public string TextureHint => Active.TextureHint();
	private string _pendingZomboidPassword = "";
	private bool _zomboidPasswordTouched;
	public void SetPendingZomboidPassword(string password)
	{
		Active.SetPassword(password);
	}
	public string GamePickerDetail => _gamePickerDetail;
	private string _selectedGameId;
	private bool _selectedGameLoaded;
	private string _gamePickerDetail = "Minecraft uses the NORCOM pack in Prism.";
	private RelayCommand<string> _selectGameCommand;
	public string SelectedGameId
	{
		get
		{
			if (!_selectedGameLoaded)
			{
				_selectedGameLoaded = true;
				_selectedGameId = ChosenGame.Load(NorcomPaths.NorcomHome);
				_active = GameHost.Require(_selectedGameId);
				RefreshGamePicker();
			}
			return _selectedGameId;
		}
	}
	public IRelayCommand<string> SelectGameCommand => _selectGameCommand ??= new RelayCommand<string>(SelectGame);
    public bool CanManageClient => !QaGates.OfflineCheckRequested() && !IsBusy && !GameRunning && !BridgeRuntime.HandoffScheduled;
    private int _statusRefreshing;
    public string ServerCheckedAt {get;private set;}="Not checked yet";
    // Project Zomboid server status (Steam server query). Kept apart from the Minecraft status above.
    private int _zomboidRefreshing;
    public bool ZomboidOnline {get;private set;}
    public string ZomboidHeadline {get;private set;}="Checking server";
    public string ZomboidPlayersText {get;private set;}="-";
    public string ZomboidDetail {get;private set;}="";
    public string ZomboidCheckedAt {get;private set;}="Not checked yet";

	public string PinStatus => _pinStatus;

	public string PinDetail => _pinDetail;

	public string MemoryLabel => $"{(int)MemoryMb} MB";
	private RamBudget ShownBudget() => Active.DisplayBudget(_specs.RamBytes, _specs.FreeRamBytes);
	public int RamFloorMb => ShownBudget().FloorMb;
	public int RamSafeMaxMb => ShownBudget().SafeMaxMb;
	public int RamTotalMb => ShownBudget().TotalMb;
	public string RamScaleCaption => ShownBudget().Caption;
	public string RamWarning => ShownBudget().Warning;
	public string RamHeadroom => ShownBudget().Headroom;
	public string RamFileNote => ShownBudget().FileNote;
	public string SpecGpu => string.IsNullOrWhiteSpace(_specs.GpuName) ? "GPU: not detected on this PC" : "GPU: " + _specs.GpuName.Trim();
	public string SpecVram => _specs.VramBytes > 0 ? "Video memory: " + RamBudget.FormatBytes(_specs.VramBytes) : "Video memory: not detected on this PC";
	public string SpecRam => _specs.RamBytes > 0 ? "Memory: " + RamBudget.FormatBytes(_specs.RamBytes) + (_specs.FreeRamBytes > 0 ? " (" + RamBudget.FormatBytes(_specs.FreeRamBytes) + " free)" : "") : "Memory: not detected on this PC";
	public string SpecCpu => string.IsNullOrWhiteSpace(_specs.CpuName) ? "CPU: not detected on this PC" : "CPU: " + _specs.CpuName.Trim();
	public string SpecCores
	{
		get
		{
			int threads = _specs.LogicalCores;
			int cores = _specs.PhysicalCores > 0 ? _specs.PhysicalCores : threads;
			return threads > 0 ? "Cores: " + cores.ToString(System.Globalization.CultureInfo.InvariantCulture) + " cores, " + threads.ToString(System.Globalization.CultureInfo.InvariantCulture) + " threads" : "Cores: not detected on this PC";
		}
	}

	public string TierSummary
	{
		get
		{
			if (!AutoOn)
			{
				return GraphicsPresets.TierLabel(SelectedTier) + " is saved. In-game changes stay until you pick a tier again or Fix Visuals.";
			}
			return "Auto is on. It last chose " + GraphicsPresets.TierLabel(SelectedTier) + ". Fix Visuals reads this PC again.";
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public LauncherPage Page
	{
		get
		{
			return page;
		}
		set
		{
			if (!EqualityComparer<LauncherPage>.Default.Equals(page, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Page);
				page = value;
				OnPageChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Page);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string NewsText
	{
		get
		{
			return newsText;
		}
		[MemberNotNull("newsText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(newsText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NewsText);
				newsText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NewsText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string StatusLine
	{
		get
		{
			return statusLine;
		}
		[MemberNotNull("statusLine")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(statusLine, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.StatusLine);
				statusLine = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StatusLine);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string ProgressLabel
	{
		get
		{
			return progressLabel;
		}
		[MemberNotNull("progressLabel")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(progressLabel, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ProgressLabel);
				progressLabel = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ProgressLabel);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string ProgressDetail
	{
		get
		{
			return progressDetail;
		}
		[MemberNotNull("progressDetail")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(progressDetail, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ProgressDetail);
				progressDetail = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ProgressDetail);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public double ProgressFraction
	{
		get
		{
			return progressFraction;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(progressFraction, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ProgressFraction);
				progressFraction = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ProgressFraction);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsBusy
	{
		get
		{
			return isBusy;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(isBusy, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsBusy);
				isBusy = value;
				OnIsBusyChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsBusy);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool GameRunning
	{
		get
		{
			return gameRunning;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(gameRunning, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.GameRunning);
				gameRunning = value;
				OnGameRunningChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.GameRunning);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsOnline
	{
		get
		{
			return isOnline;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(isOnline, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsOnline);
				isOnline = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsOnline);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string ServerHeadline
	{
		get
		{
			return serverHeadline;
		}
		[MemberNotNull("serverHeadline")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(serverHeadline, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ServerHeadline);
				serverHeadline = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ServerHeadline);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string PlayersText
	{
		get
		{
			return playersText;
		}
		[MemberNotNull("playersText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(playersText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.PlayersText);
				playersText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.PlayersText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string Motd
	{
		get
		{
			return motd;
		}
		[MemberNotNull("motd")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(motd, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Motd);
				motd = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Motd);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string LatencyText
	{
		get
		{
			return latencyText;
		}
		[MemberNotNull("latencyText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(latencyText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LatencyText);
				latencyText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LatencyText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool DiscordEnabled
	{
		get
		{
			return discordEnabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(discordEnabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DiscordEnabled);
				discordEnabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DiscordEnabled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string? DiscordUrl
	{
		get
		{
			return discordUrl;
		}
		set
		{
			if (!EqualityComparer<string>.Default.Equals(discordUrl, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DiscordUrl);
				discordUrl = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DiscordUrl);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string DiscordInvite
	{
		get
		{
			return discordInvite;
		}
		[MemberNotNull("discordInvite")]
		set
		{
			if (IsBusy || BridgeRuntime.HandoffScheduled) return;
			if (!EqualityComparer<string>.Default.Equals(discordInvite, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DiscordInvite);
				discordInvite = value;
				OnDiscordInviteChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DiscordInvite);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool SignedIn
	{
		get
		{
			return signedIn;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(signedIn, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SignedIn);
				signedIn = value;
				OnSignedInChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SignedIn);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string AccountStatus
	{
		get
		{
			return accountStatus;
		}
		[MemberNotNull("accountStatus")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(accountStatus, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AccountStatus);
				accountStatus = value;
				OnAccountStatusChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AccountStatus);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string DeviceCodeText
	{
		get
		{
			return deviceCodeText;
		}
		[MemberNotNull("deviceCodeText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(deviceCodeText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DeviceCodeText);
				deviceCodeText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DeviceCodeText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public string CrashChannelStatus
	{
		get
		{
			return crashChannelStatus;
		}
		[MemberNotNull("crashChannelStatus")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(crashChannelStatus, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CrashChannelStatus);
				crashChannelStatus = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CrashChannelStatus);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public GraphicsTier SelectedTier
	{
		get
		{
			return selectedTier;
		}
		set
		{
			if (!EqualityComparer<GraphicsTier>.Default.Equals(selectedTier, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedTier);
				selectedTier = value;
				OnSelectedTierChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedTier);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool AutoOn
	{
		get
		{
			return autoOn;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(autoOn, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AutoOn);
				autoOn = value;
				OnAutoOnChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AutoOn);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public double MemoryMb
	{
		get
		{
			return memoryMb;
		}
		set
		{
			if (IsBusy || BridgeRuntime.HandoffScheduled) return;
			if (!EqualityComparer<double>.Default.Equals(memoryMb, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MemoryMb);
				memoryMb = value;
				OnMemoryMbChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MemoryMb);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool LauncherSounds
	{
		get
		{
			return launcherSounds;
		}
		set
		{
			if (IsBusy || BridgeRuntime.HandoffScheduled) return;
			if (!EqualityComparer<bool>.Default.Equals(launcherSounds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LauncherSounds);
				launcherSounds = value;
				OnLauncherSoundsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LauncherSounds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool CloseToTray
	{
		get
		{
			return closeToTray;
		}
		set
		{
			if (IsBusy || BridgeRuntime.HandoffScheduled) return;
			if (!EqualityComparer<bool>.Default.Equals(closeToTray, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CloseToTray);
				closeToTray = value;
				OnCloseToTrayChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CloseToTray);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ReduceMotion
	{
		get
		{
			return reduceMotion;
		}
		set
		{
			if (IsBusy || BridgeRuntime.HandoffScheduled) return;
			if (!EqualityComparer<bool>.Default.Equals(reduceMotion, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ReduceMotion);
				reduceMotion = value;
				OnReduceMotionChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ReduceMotion);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool PauseWhilePlaying
	{
		get
		{
			return pauseWhilePlaying;
		}
		set
		{
			if (IsBusy || BridgeRuntime.HandoffScheduled) return;
			if (!EqualityComparer<bool>.Default.Equals(pauseWhilePlaying, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.PauseWhilePlaying);
				pauseWhilePlaying = value;
				OnPauseWhilePlayingChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.PauseWhilePlaying);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public double NeonPhase
	{
		get
		{
			return neonPhase;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(neonPhase, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NeonPhase);
				neonPhase = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NeonPhase);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public double Glow
	{
		get
		{
			return glow;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(glow, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Glow);
				glow = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Glow);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public bool AnimationsPaused
	{
		get
		{
			return animationsPaused;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(animationsPaused, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AnimationsPaused);
				animationsPaused = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AnimationsPaused);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<LauncherPage> SelectPageCommand => (IRelayCommand<LauncherPage>)(object)(selectPageCommand ?? (selectPageCommand = new RelayCommand<LauncherPage>((Action<LauncherPage>)SelectPage)));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand PlayCommand
	{
		get
		{
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Expected O, but got Unknown
			//IL_002f: Expected O, but got Unknown
			AsyncRelayCommand obj = playCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)PlayAsync, (Func<bool>)(() => CanPlay));
				AsyncRelayCommand val2 = val;
				playCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<GraphicsTier> ApplyTierCommand => applyTierCommand ?? (applyTierCommand = new AsyncRelayCommand<GraphicsTier>(ApplyTier));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> ChooseTexturePackCommand => chooseTexturePackCommand ?? (chooseTexturePackCommand = new AsyncRelayCommand<string>(ChooseTexturePack));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ApplyAutoCommand => applyAutoCommand ?? (applyAutoCommand = new AsyncRelayCommand(ApplyAuto));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand FixVisualsCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0023: Expected O, but got Unknown
			AsyncRelayCommand obj = fixVisualsCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)FixVisualsAsync);
				AsyncRelayCommand val2 = val;
				fixVisualsCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand RepairCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0023: Expected O, but got Unknown
			AsyncRelayCommand obj = repairCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)RepairAsync);
				AsyncRelayCommand val2 = val;
				repairCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand CheckUpdatesCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0023: Expected O, but got Unknown
			AsyncRelayCommand obj = checkUpdatesCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)CheckUpdatesAsync);
				AsyncRelayCommand val2 = val;
				checkUpdatesCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand RefreshServerCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0023: Expected O, but got Unknown
			AsyncRelayCommand obj = refreshServerCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)RefreshServer);
				AsyncRelayCommand val2 = val;
				refreshServerCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand OpenDiscordCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0023: Expected O, but got Unknown
			RelayCommand obj = openDiscordCommand;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand((Action)OpenDiscord);
				RelayCommand val2 = val;
				openDiscordCommand = val;
				obj = val2;
			}
			return (IRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand OpenGameFolderCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0023: Expected O, but got Unknown
			RelayCommand obj = openGameFolderCommand;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand((Action)OpenGameFolder);
				RelayCommand val2 = val;
				openGameFolderCommand = val;
				obj = val2;
			}
			return (IRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand OpenScreenshotsFolderCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0023: Expected O, but got Unknown
			RelayCommand obj = openScreenshotsFolderCommand;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand((Action)OpenScreenshotsFolder);
				RelayCommand val2 = val;
				openScreenshotsFolderCommand = val;
				obj = val2;
			}
			return (IRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SendDiagnosticCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0023: Expected O, but got Unknown
			AsyncRelayCommand obj = sendDiagnosticCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)SendDiagnostic);
				AsyncRelayCommand val2 = val;
				sendDiagnosticCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand OpenPrismDownloadCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0023: Expected O, but got Unknown
			RelayCommand obj = openPrismDownloadCommand;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand((Action)OpenPrismDownload);
				RelayCommand val2 = val;
				openPrismDownloadCommand = val;
				obj = val2;
			}
			return (IRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SignInBrowserCommand
	{
		get
		{
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Expected O, but got Unknown
			//IL_002f: Expected O, but got Unknown
			AsyncRelayCommand obj = signInBrowserCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)SignInBrowserAsync, (Func<bool>)CanSignIn);
				AsyncRelayCommand val2 = val;
				signInBrowserCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SignInDeviceCommand
	{
		get
		{
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Expected O, but got Unknown
			//IL_002f: Expected O, but got Unknown
			AsyncRelayCommand obj = signInDeviceCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)SignInDeviceAsync, (Func<bool>)CanSignIn);
				AsyncRelayCommand val2 = val;
				signInDeviceCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand CancelSignInCommand
	{
		get
		{
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Expected O, but got Unknown
			//IL_002f: Expected O, but got Unknown
			RelayCommand obj = cancelSignInCommand;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand((Action)CancelSignIn, (Func<bool>)CanCancelSignIn);
				RelayCommand val2 = val;
				cancelSignInCommand = val;
				obj = val2;
			}
			return (IRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SignOutCommand
	{
		get
		{
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Expected O, but got Unknown
			//IL_002f: Expected O, but got Unknown
			AsyncRelayCommand obj = signOutCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)SignOutAsync, (Func<bool>)CanSignOut);
				AsyncRelayCommand val2 = val;
				signOutCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	public ShellViewModel() : this(null, KnownVisualAssets.EnsureAsync) {}

    internal ShellViewModel(IGameProcessLookup gameLookup, Func<HttpClient,string,TransferMeter,CancellationToken,Task> ensureVisualAssets=null)
	{
        _ensureVisualAssets=ensureVisualAssets??((_, _, _, _) => Task.CompletedTask);
        _gameLookup=gameLookup??new LivePrismGameSignals(PrismCommand.DefaultDataDir(NorcomPaths.AppData),NorcomPaths.GameDir);
		_http.DefaultRequestHeaders.UserAgent.ParseAdd(NorcomVersion.UserAgent);
		_settings = LauncherSettings.Load(NorcomPaths.SettingsPath);
		Directory.CreateDirectory(NorcomPaths.GameDir);
		Directory.CreateDirectory(NorcomPaths.LauncherDir);
		try
		{
			PackUpgrade.OnStartup(NorcomPaths.NorcomHome, NorcomPaths.GameDir, NorcomPaths.LauncherDir, NorcomVersion.Current);
		}
		catch (Exception ex)
		{
			LauncherLog.Write("upgrade sweep " + ex.GetType().Name);
		}
		ShowGameMemory();
		_ = ProbeMachineSpecsAsync();
		SelectedTier = _settings.GraphicsTier;
		AutoOn = _settings.GraphicsAuto;
		LauncherSounds = _settings.LauncherSounds;
		CloseToTray = _settings.CloseToTray;
		ReduceMotion = _settings.ReduceMotion;
		PauseWhilePlaying = _settings.AnimationsPausedWhilePlaying;
		_serverUpAlerts = _settings.ServerUpAlerts;
		DiscordInvite = _settings.DiscordInviteUrl;
		FileAuthStore store = AuthStores.Create(NorcomPaths.AuthDir);
		_signIn = new NorcomSignIn(new MsalMicrosoftAccount(store), new MinecraftServicesAuth(_authHttp), store, NorcomPaths.AuthDir);
		AccountStatus = "Microsoft sign-in is handled by Prism in its normal folder. Play starts the NORCOM instance and joins the NORCOM server. Sign in once in that Prism window if it asks. Prism may show a window. Prism Launcher is a separate GPL program, not part of NORCOM. NORCOM does not read Prism's accounts.";
		RefreshCrashChannelStatus();
		NewsText = NewsComposer.Compose(NorcomVersion.Current, null, null, null);
		StatusLine = "Launcher " + NorcomVersion.Current;
		StartupHeal.ReleaseForeignClientLock(NorcomPaths.GameLockPath);
		GameRunning = StartupHeal.GameLockAlive(NorcomPaths.GameLockPath);
		AnimationsPaused = GameRunning && PauseWhilePlaying;
        _loadingSettings=false;
	}

	private async Task ProbeMachineSpecsAsync()
	{
		MachineSpecs specs;
		try
		{
			specs = await MachineSpecsProbe.ReadAsync().ConfigureAwait(true);
		}
		catch (Exception ex)
		{
			LauncherLog.Write("specs " + ex.GetType().Name);
			specs = new MachineSpecs();
		}
		try
		{
			OnUi(delegate
			{
				_specs = specs;
				OnPropertyChanged(nameof(SpecGpu));
				OnPropertyChanged(nameof(SpecVram));
				OnPropertyChanged(nameof(SpecRam));
				OnPropertyChanged(nameof(SpecCpu));
				OnPropertyChanged(nameof(SpecCores));
				if (IsBusy || BridgeRuntime.HandoffScheduled)
				{
					_ramFromSpecsPending = true;
					return;
				}
				_ramFromSpecsPending = false;
				ShowGameMemory();
			});
		}
		catch (Exception ex)
		{
			LauncherLog.Write("specs " + ex.GetType().Name);
		}
	}

	public void AdvanceClock()
	{
		if (!AnimationsPaused && !ReduceMotion)
		{
			NeonPhase = (NeonPhase + 0.35) % 1000.0;
			Glow = 0.4 + 0.6 * Math.Abs(Math.Sin(NeonPhase * 0.08));
		}
	}

	[RelayCommand]
	private void SelectPage(LauncherPage next)
	{
		Page = next;
		if (next == LauncherPage.Minecraft)
		{
			SelectGame(ChosenGame.Minecraft);
		}
		else if (next == LauncherPage.Zomboid)
		{
			SelectGame(ChosenGame.Zomboid);
		}
	}

	public async Task InitializeAsync()
	{
		if (QaGates.OfflineCheckRequested())
		{
			ServerHeadline = "Server status unknown";
			Motd = "Offline verification profile. No server connection was attempted.";
			SetPinStatus("unavailable", "Live pin checks are paused in this verification profile.");
			return;
		}
		// Queued reports remain local until the user explicitly sends diagnostics.
		await Task.WhenAll(RefreshServerAsync(), LoadNewsAsync(), LoadDiscordAsync()).ConfigureAwait(continueOnCapturedContext: true);
		StartStatusTimer();
		await SyncPackOnStartupAsync().ConfigureAwait(continueOnCapturedContext: true);
	}

	private async Task SyncPackOnStartupAsync()
	{
		if (StartupHeal.GameLockAlive(NorcomPaths.GameLockPath))
		{
			LauncherLog.Write("startup pack skipped; minecraft is open");
			return;
		}
		bool ownsPinLock = false;
		try
		{
			await _pinLock.WaitAsync().ConfigureAwait(continueOnCapturedContext: true);
			ownsPinLock = true;
			await new PackSyncService(_http).SyncAsync(NorcomPaths.GameDir, NorcomPaths.ManagedManifestPath, NorcomPaths.PackwizCacheDir, NorcomPaths.PackTomlUrl, new TransferMeter(), CancellationToken.None).ConfigureAwait(continueOnCapturedContext: true);
		}
		catch (Exception ex)
		{
			LauncherLog.Write("startup pack " + ex.GetType().Name);
		}
		finally
		{
			if (ownsPinLock)
			{
				_pinLock.Release();
			}
		}
	}

	public Task PollLivePinAsync(bool force) => PollLivePinCoreAsync(force, ownsPinLock: false, CancellationToken.None);

	private async Task PollLivePinCoreAsync(bool force, bool ownsPinLock, CancellationToken ct)
	{
		if (QaGates.OfflineCheckRequested() || GameUpdateGuard.IsBlocked(NorcomPaths.GameLockPath)) return;
		if ((IsBusy && !ownsPinLock) || BridgeRuntime.HandoffScheduled) return;
		if (force)
		{
			Interlocked.Exchange(ref _pinFixQueued, 1);
			SetPinStatus("fetching", "Fixing the live server pin");
		}
		if (!ownsPinLock && !await _pinLock.WaitAsync(0).ConfigureAwait(continueOnCapturedContext: true))
		{
			if (!force)
			{
				return;
			}
			await _pinLock.WaitAsync().ConfigureAwait(continueOnCapturedContext: true);
		}
		try
		{
			if ((IsBusy && !ownsPinLock) || BridgeRuntime.HandoffScheduled) return;
			bool again = true;
			while (again)
			{
				bool forced = force || Interlocked.Exchange(ref _pinFixQueued, 0) == 1;
				force = false;
				SetPinStatus("fetching", forced ? "Fixing the live server pin" : "Checking the live server pin");
				try
				{
					PinGate.PinSyncResult result = await PinGate.SyncPublishedAsync(_http, NorcomPaths.GameDir, ct, forced, NorcomPaths.LauncherDir).ConfigureAwait(continueOnCapturedContext: true);
					SetPinStatus(result.State, result.Detail);
				}
				catch (Exception ex)
				{
					LauncherLog.Write("pin poll " + ex.GetType().Name);
					SetPinStatus("mismatch", forced ? "Fix could not heal the live server pin" : "published pin could not be fetched");
				}
				again = Volatile.Read(ref _pinFixQueued) == 1;
			}
		}
		finally
		{
			if (!ownsPinLock) _pinLock.Release();
		}
	}

	public Task FixPinAsync()
	{
		return PollLivePinAsync(force: true);
	}

	private void SetPinStatus(string state, string detail)
	{
		_pinStatus = string.IsNullOrWhiteSpace(state) ? "mismatch" : state.Trim();
		_pinDetail = detail ?? "";
		OnPropertyChanged(nameof(PinStatus));
		OnPropertyChanged(nameof(PinDetail));
		OnPropertyChanged(nameof(ClientPackDetail));
	}

	public async Task<bool> ApplyUpdateIfNeededAsync(Action<string, double> report, CancellationToken ct, bool allowRetry = false)
	{
		if (IsBusy || BridgeRuntime.HandoffScheduled)
		{
			report("Finish the current launcher task before updating.", 1);
			return false;
		}
		IsBusy = true;
		bool ownsPinLock = false;
		try
		{
			await _pinLock.WaitAsync(ct).ConfigureAwait(true);
			ownsPinLock = true;
			return await BridgeRuntime.CheckAndScheduleAsync((text, progress) =>
			{
				StatusLine = text;
				report(text, progress);
			}, ct, allowRetry).ConfigureAwait(true);
		}
		catch (Exception ex)
		{
			StatusLine = "Launcher update unavailable. " + Redactor.Clean(ex.Message);
			report(StatusLine, 1.0);
			return false;
		}
		finally { if (ownsPinLock) _pinLock.Release(); IsBusy = BridgeRuntime.HandoffScheduled; }
	}

	private void NoteUpdate(string token)
	{
		UpdateReport.Write(NorcomPaths.LauncherDir, token);
		StatusLine = "Launcher " + NorcomVersion.Current + ". " + token;
	}

	[RelayCommand(CanExecute = "CanPlay")]
	private async Task PlayAsync()
	{
		if (QaGates.OfflineCheckRequested())
		{
			StatusLine = PlayAvailability;
			return;
		}
		await Active.PlayAsync(new ShellPlayContext(this)).ConfigureAwait(continueOnCapturedContext: true);
	}


	private void SelectGame(string id)
	{
		_selectedGameLoaded = true;
		_selectedGameId = ChosenGame.Normalize(id);
		_active = GameHost.Require(_selectedGameId);
		try
		{
			ChosenGame.Save(NorcomPaths.NorcomHome, _selectedGameId);
		}
		catch (Exception ex)
		{
			LauncherLog.Write("selected game " + ex.GetType().Name);
		}
		RefreshGamePicker();
		OnPropertyChanged(nameof(SelectedGameId));
		OnPropertyChanged(nameof(PlayServerHint));
		OnPropertyChanged(nameof(IsZomboid));
		OnPropertyChanged(nameof(PasswordEnabled));
		OnPropertyChanged(nameof(ActiveTexturePack));
		OnPropertyChanged(nameof(CanStopSelectedGame));
		OnPropertyChanged(nameof(SessionNote));
		OnPropertyChanged(nameof(PasswordPrompt));
		OnPropertyChanged(nameof(AccountTitle));
		OnPropertyChanged(nameof(AccountBody));
		OnPropertyChanged(nameof(AccountFine));
		OnPropertyChanged(nameof(AccountAction));
		OnPropertyChanged(nameof(ClientPackDetail));
		OnPropertyChanged(nameof(PlayLabel));
		OnPropertyChanged(nameof(PlayAvailability));
		OnPropertyChanged(nameof(GamePickerDetail));
		((IRelayCommand)PlayCommand).NotifyCanExecuteChanged();
		ShowGameMemory();
	}

	private void ShowGameMemory()
	{
		_syncingRam = true;
		MemoryMb = ShownBudget().ChosenMb;
		_syncingRam = false;
		NotifyRam();
	}

	private void NotifyRam()
	{
		OnPropertyChanged(nameof(MemoryLabel));
		OnPropertyChanged(nameof(RamFloorMb));
		OnPropertyChanged(nameof(RamSafeMaxMb));
		OnPropertyChanged(nameof(RamTotalMb));
		OnPropertyChanged(nameof(RamScaleCaption));
		OnPropertyChanged(nameof(RamWarning));
		OnPropertyChanged(nameof(RamHeadroom));
		OnPropertyChanged(nameof(RamFileNote));
	}

	private void RefreshGamePicker()
	{
		_gamePickerDetail = Active.PickerDetail;
	}

	private string ZomboidAvailability()
	{
		if (IsBusy)
		{
			return "Please wait for the current operation to finish.";
		}
		return _gamePickerDetail;
	}

	private string RememberZomboidPassword()
	{
		if (!_zomboidPasswordTouched && ZomboidPasswordStore.Exists(NorcomPaths.NorcomHome))
		{
			return ZomboidPasswordStore.Load(NorcomPaths.NorcomHome);
		}
		ZomboidPasswordStore.Save(NorcomPaths.NorcomHome, _pendingZomboidPassword);
		return _pendingZomboidPassword;
	}

	[RelayCommand]
	private void OpenAccountAction()
	{
		Process.Start(new ProcessStartInfo(Active.AccountUrl) { UseShellExecute = true });
	}

	private bool _repairingZomboid;

	[RelayCommand]
	private async Task RepairZomboid()
	{
		if (_repairingZomboid || IsBusy || Active is not IRepairableGame zomboid)
		{
			return;
		}
		_repairingZomboid = true;
		StatusLine = "Repairing Project Zomboid...";
		try
		{
			long total = _specs.RamBytes;
			long free = _specs.FreeRamBytes;
			string message = await Task.Run(() => zomboid.Repair(total, free));
			StatusLine = message;
		}
		catch (Exception ex)
		{
			LauncherLog.Write("zomboid repair " + ex.GetType().Name);
			StatusLine = "Repair didn't finish (" + ex.GetType().Name + "). In Steam: right-click Project Zomboid > Properties > Installed Files > Verify integrity.";
		}
		finally
		{
			_repairingZomboid = false;
			NotifyRam();
		}
	}

	public void RefreshLaunchedGame()
	{
		if (StartupHeal.ReleaseForeignClientLock(NorcomPaths.GameLockPath))
		{
			_launchedGamePid = null;
			if (GameRunning)
			{
				GameRunning = false;
			}
		}
		int? pid = _launchedGamePid ?? StartupHeal.ReadGamePid(NorcomPaths.GameLockPath);
		if (pid is int id && id > 0 && StartupHeal.ReadGamePid(NorcomPaths.GameLockPath)==id && StartupHeal.GameLockAlive(NorcomPaths.GameLockPath))
		{
			_launchedGamePid = id;
			if (!GameRunning)
			{
				GameRunning = true;
			}
			return;
		}
		if (GameUpdateGuard.IsBlocked(NorcomPaths.GameLockPath))
		{
			StatusLine = "The game status could not be confirmed. Launcher updates remain blocked.";
			return;
		}
		if (pid != null)
		{
			_launchedGamePid = null;
			_gameWatchUntilUtc = DateTime.MinValue;
			// The conservative guard alone may clear a confirmed stale lock.
			if (GameRunning)
			{
				GameRunning = false;
				if (string.Equals(ProgressLabel, "Playing", StringComparison.Ordinal))
				{
					ProgressLabel = "Ready";
				}
				StatusLine = "Minecraft closed.";
			}
			return;
		}
		if (IsBusy || DateTime.UtcNow < _gameWatchUntilUtc)
		{
			TryAttachLaunchedGame();
		}
	}

	public void StopLaunchedGame()
	{
		if (!string.Equals(Active.Id, Norcom.Launcher.Core.Games.Minecraft.MinecraftGraphics.Id, StringComparison.Ordinal))
		{
			// Each game stops only its own process. Stop never reaches Minecraft from another game's page.
			StatusLine = "Close " + Active.Title + " from its own menu.";
			return;
		}
		int? pid = _launchedGamePid ?? StartupHeal.ReadGamePid(NorcomPaths.GameLockPath);
		if (!(pid is int id) || id <= 0)
		{
			_launchedGamePid = null;
			GameRunning = false;
			StatusLine = "No verified game process is available to stop.";
			return;
		}
        var expectedTicks=StartupHeal.ReadGameStartTicks(NorcomPaths.GameLockPath);
        if(expectedTicks is not >0){StatusLine="The recorded game process cannot be verified. Close Minecraft from its own window.";return;}
        StatusLine = "Stopping Minecraft.";
		Task.Run(delegate
		{
			bool stopped = LaunchedGame.TryStop(id,expectedTicks);
			OnUi(delegate
			{
				FinishStop(id, stopped);
			});
		});
	}

	private void FinishStop(int pid, bool stopped)
	{
        if(!stopped){StatusLine="Stop could not be confirmed. Close Minecraft from its own window.";return;}
		if (!StartupHeal.IsAlive(pid))
		{
			if (_launchedGamePid == pid)
			{
				_launchedGamePid = null;
			}
			int? locked = StartupHeal.ReadGamePid(NorcomPaths.GameLockPath);
			if (locked == null || locked == pid)
			{
				LaunchedGame.Forget(NorcomPaths.GameLockPath);
			}
		}
		bool still = (_launchedGamePid is int live && StartupHeal.IsAlive(live)) || StartupHeal.GameLockAlive(NorcomPaths.GameLockPath);
		if (!still)
		{
			_gameWatchUntilUtc = DateTime.MinValue;
		}
		GameRunning = still;
		if (!still)
		{
			if (string.Equals(ProgressLabel, "Playing", StringComparison.Ordinal) || string.Equals(ProgressLabel, "Stopping Minecraft.", StringComparison.Ordinal))
			{
				ProgressLabel = "Ready";
			}
			StatusLine = "No verified game process is available to stop.";
		}
		else
		{
			StatusLine = stopped ? "Minecraft is closing." : "Minecraft is still running.";
		}
		LauncherLog.Write("game stop " + (stopped ? "ok" : "miss") + " pid=" + pid);
	}

	private void TryAttachLaunchedGame()
	{
		try
		{
			int? pid = _gameLookup.TryGameProcessId(null);
			if (pid is int id && id > 0 && StartupHeal.IsAlive(id))
			{
				RememberLaunchedGame(id);
			}
		}
		catch (Exception ex)
		{
			LauncherLog.Write("game attach " + ex.GetType().Name);
		}
	}

	private void RememberLaunchedGame(int pid)
	{
		_launchedGamePid = pid;
		LaunchedGame.Remember(NorcomPaths.GameLockPath, pid);
		if (!GameRunning)
		{
			GameRunning = true;
		}
		if (string.Equals(ProgressLabel, "Opening Prism", StringComparison.Ordinal) || string.Equals(ProgressLabel, "Prism closed", StringComparison.Ordinal) || string.Equals(ProgressLabel, PrismMessages.Starting, StringComparison.Ordinal))
		{
			ProgressLabel = "Playing";
		}
	}

	private void OnUi(Action action)
	{
		Application current = Application.Current;
		if (current == null || ((DispatcherObject)current).Dispatcher.CheckAccess())
		{
			action();
			return;
		}
		((DispatcherObject)current).Dispatcher.Invoke(action);
	}

	private Task OnUi(Func<Task> action)
	{
		Application current = Application.Current;
		if (current == null || ((DispatcherObject)current).Dispatcher.CheckAccess())
		{
			return action();
		}
		return ((DispatcherObject)current).Dispatcher.InvokeAsync(action).Task.Unwrap();
	}

	internal Task PlayActiveAsync()
	{
		return Active.PlayAsync(new ShellPlayContext(this));
	}

	private void ClearPackReady()
	{
		void Clear()
		{
			if (string.Equals(ProgressLabel, "Pack ready", StringComparison.Ordinal))
			{
				ProgressLabel = "";
				ProgressDetail = "";
			}
		}
		Application current = Application.Current;
		if (current == null || ((DispatcherObject)current).Dispatcher.CheckAccess())
		{
			Clear();
			return;
		}
		((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)(Action)Clear, Array.Empty<object>());
	}

	[RelayCommand]
	private async Task ChooseTexturePack(string choice)
	{
		if (!CanManageClient || GameUpdateGuard.IsBlocked(NorcomPaths.GameLockPath))
		{
			StatusLine = "Close Minecraft before changing the texture pack.";
			return;
		}
		if (!_pinLock.Wait(0))
		{
			StatusLine = "Wait for the pack check to finish before changing the texture pack.";
			return;
		}
		CancellationTokenSource pump = null;
		try
		{
			IsBusy = true;
			TransferMeter meter = new TransferMeter();
			pump = StartPump(meter);
			await TexturePackActivation.EnableAsync(NorcomPaths.GameDir, choice, _http, meter, CancellationToken.None).ConfigureAwait(true);
			Active.ChooseTexture(choice);
			StatusLine = TexturePackChoice.Normalize(choice) + " is the texture pack.";
		}
		catch (Exception ex)
		{
			StatusLine = PackFailureStatus("The texture pack could not be changed. ", ex);
		}
		finally
		{
			pump?.Cancel();
			_pinLock.Release();
			IsBusy = BridgeRuntime.HandoffScheduled;
			OnPropertyChanged(nameof(ActiveTexturePack));
			OnPropertyChanged(nameof(TextureChoiceLabel));
			OnPropertyChanged(nameof(TextureHint));
		}
	}

	[RelayCommand]
	private Task ApplyTier(GraphicsTier tier)
	{
		_graphicsChoice.NoteManual();
		return ApplyResolved(tier, auto: false, "from the " + GraphicsPresets.TierLabel(tier) + " button");
	}

	[RelayCommand]
	private async Task ApplyAuto()
	{
		int choice = _graphicsChoice.Capture();
		PcHardware pcHardware = await Task.Run(() => new WmiPcProbe().TryRead()).ConfigureAwait(true);
		if (!_graphicsChoice.IsCurrent(choice))
		{
			return;
		}
		GraphicsTier tier = pcHardware == null ? GraphicsTier.High : GraphicsAuto.Choose(pcHardware);
		string why = pcHardware == null ? "This PC could not be read, so High was applied." : "This PC was read as " + pcHardware.GpuName + ".";
		await ApplyResolved(tier, auto: true, why).ConfigureAwait(true);
	}

	private async Task ApplyResolved(GraphicsTier tier, bool auto, string why)
	{
		_ = why;
		if (!CanManageClient || GameUpdateGuard.IsBlocked(NorcomPaths.GameLockPath))
		{
			return;
		}
		if (!_pinLock.Wait(0))
		{
			StatusLine = "Wait for the pack check to finish before changing graphics.";
			return;
		}
		CancellationTokenSource pump = null;
		try
		{
			if (!CanManageClient || GameUpdateGuard.IsBlocked(NorcomPaths.GameLockPath))
			{
				return;
			}
			IsBusy = true;
			TransferMeter meter = new TransferMeter();
			pump = StartPump(meter);
			await TexturePackActivation.ApplyTierAsync(NorcomPaths.GameDir, tier, _graphics, _http, meter, CancellationToken.None).ConfigureAwait(true);
			IReadOnlyList<string> removed = _graphics.ClearShaderCache(NorcomPaths.GameDir);
			_settings.GraphicsTier = tier;
			_settings.GraphicsAuto = auto;
			_settings.Save(NorcomPaths.SettingsPath);
			SelectedTier = tier;
			AutoOn = auto;
			StatusLine = GraphicsPresets.TierLabel(tier) + " applied. Shader cache cleared (" + removed.Count + "). Alacrity is the texture pack.";
		}
		catch (Exception ex)
		{
			StatusLine = PackFailureStatus("Graphics could not be changed. ", ex);
		}
		finally
		{
			pump?.Cancel();
			_pinLock.Release();
			IsBusy = BridgeRuntime.HandoffScheduled;
		}
	}

	private static string PackFailureStatus(string prefix, Exception ex)
	{
		string message = Redactor.Clean(ex.Message);
		if (message.Contains("left as it was", StringComparison.Ordinal))
		{
			return message;
		}
		return prefix + message;
	}

	[RelayCommand]
	private async Task FixVisualsAsync()
	{
		if (QaGates.OfflineCheckRequested()) return;
		if (GameUpdateGuard.IsBlocked(NorcomPaths.GameLockPath))
		{
			StatusLine = "Close Minecraft and confirm its status before changing the game instance.";
			return;
		}
		if (IsBusy)
		{
			return;
		}
		IsBusy = true;
		bool ownsPinLock = false;
		CancellationTokenSource pump = null;
		try
		{
			await _pinLock.WaitAsync().ConfigureAwait(true);
			ownsPinLock = true;
		TransferMeter meter = new TransferMeter();
		pump = StartPump(meter);
			await _ensureVisualAssets(_http, NorcomPaths.GameDir, meter, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: true);
			IReadOnlyList<string> readOnlyList = _graphics.ClearShaderCache(NorcomPaths.GameDir);
			GraphicsTier tier = _settings.GraphicsTier;
			SelectedTier = tier;
			ProgressFraction = 1.0;
			ProgressLabel = "Visuals repaired";
			ProgressDetail = "";
			StatusLine = "In-game settings were left as they are. Cache entries removed: " + readOnlyList.Count + ".";
		}
		catch (Exception ex)
		{
			StatusLine = "Fix Visuals stopped. " + Redactor.Clean(ex.Message);
			ProgressLabel = "Fix Visuals didn't finish";
			ProgressDetail = "";
		}
		finally
		{
			pump?.Cancel();
			if (ownsPinLock) _pinLock.Release();
			IsBusy = BridgeRuntime.HandoffScheduled;
		}
	}

	[RelayCommand]
	private async Task RepairAsync()
	{
		if (QaGates.OfflineCheckRequested()) return;
		if (GameUpdateGuard.IsBlocked(NorcomPaths.GameLockPath))
		{
			StatusLine = "Close Minecraft and confirm its status before changing the game instance.";
			return;
		}
		if (IsBusy)
		{
			return;
		}
		IsBusy = true;
		bool ownsPinLock = false;
		CancellationTokenSource pump = null;
		try
		{
			await _pinLock.WaitAsync().ConfigureAwait(true);
			ownsPinLock = true;
		TransferMeter meter = new TransferMeter();
		pump = StartPump(meter);
			StartupHeal.ClearStale(NorcomPaths.LauncherDir, NorcomPaths.GameDir);
			GameRunning = StartupHeal.GameLockAlive(NorcomPaths.GameLockPath);
			string line = await RepairRun.ExecuteAsync(meter, (CancellationToken token) => new PackSyncService(_http).SyncAsync(NorcomPaths.GameDir, NorcomPaths.ManagedManifestPath, NorcomPaths.PackwizCacheDir, NorcomPaths.PackTomlUrl, meter, token, force: true), (CancellationToken token) => JavaRuntime.EnsureAsync(_http, meter, token), CancellationToken.None).ConfigureAwait(continueOnCapturedContext: true);
			ProgressFraction = 1.0;
			ProgressLabel = "Repair finished";
			ProgressDetail = line;
			StatusLine = line;
		}
		catch (Exception ex)
		{
			StatusLine = "Repair stopped. " + Redactor.Clean(ex.Message);
		}
		finally
		{
			pump?.Cancel();
			if (ownsPinLock) _pinLock.Release();
			IsBusy = BridgeRuntime.HandoffScheduled;
		}
	}

	[RelayCommand]
	private async Task CheckUpdatesAsync()
	{
		if (await ApplyUpdateIfNeededAsync(delegate
		{
		}, CancellationToken.None, allowRetry: true).ConfigureAwait(continueOnCapturedContext: true))
		{
			Application.Current.Shutdown();
		}
	}

	[RelayCommand]
	private async Task RefreshServer()
	{
		await RefreshServerAsync().ConfigureAwait(continueOnCapturedContext: true);
	}

	[RelayCommand]
	private void OpenDiscord()
	{
		if (DiscordLink.IsInvite(DiscordUrl))
		{
			Process.Start(new ProcessStartInfo(DiscordUrl)
			{
				UseShellExecute = true
			});
		}
	}

	[RelayCommand]
	private void OpenGameFolder()
	{
		Open(Active.GameFolder());
	}

	[RelayCommand]
	private void OpenScreenshotsFolder()
	{
		string folder = Active.ScreenshotsFolder();
		Directory.CreateDirectory(folder);
		Open(folder);
	}

	[RelayCommand]
	private async Task SendDiagnostic()
	{
		string reportPath = CrashReportService.Queue("manual", "Manual diagnostic from Settings", null);
		var delivery=await DeliverCrashAsync(reportPath).ConfigureAwait(true);
        var text=delivery.Kind==CrashReportService.DeliveryKind.SendFailed?"The report stayed on this PC. Choose Send diagnostics in Settings to retry.":delivery.UserText;
        StatusLine = text;
	}

    private async Task RefreshZomboidStatusAsync()
    {
        if(QaGates.OfflineCheckRequested() || Interlocked.Exchange(ref _zomboidRefreshing,1)!=0)return;
        try
        {
            var status=await ZomboidStatusClient.ReadAsync(_metadataHttp,CancellationToken.None);
            ZomboidOnline=status.Online;
            ZomboidHeadline=status.Online?"Online":HomeStatusClient.NotReachable;
            ZomboidPlayersText=status.Online?status.Players+" of "+status.MaxPlayers+" online":"-";
            ZomboidDetail=status.Online?"Server is up. Press Play to join.":status.Detail+" It may be off right now; ask in Discord.";
            ZomboidCheckedAt="Last check "+DateTime.Now.ToString("HH:mm:ss");
            ZomboidNamesText=status.Online?PlayerNames.Format(status.Names,status.Players):"";
            ReportCameOnline("Project Zomboid",status.Online,_zomboidWatch,ZomboidNamesText);
        }
        catch(Exception ex){ZomboidOnline=false;ZomboidHeadline="Status unknown";ZomboidPlayersText="-";ZomboidNamesText="";ZomboidDetail="The Zomboid server could not be checked. Try Refresh.";LauncherLog.Write("zomboid status "+ex.GetType().Name);}
        finally
        {
            Interlocked.Exchange(ref _zomboidRefreshing,0);
            OnPropertyChanged(nameof(ZomboidOnline));OnPropertyChanged(nameof(ZomboidHeadline));OnPropertyChanged(nameof(ZomboidPlayersText));
            OnPropertyChanged(nameof(ZomboidDetail));OnPropertyChanged(nameof(ZomboidCheckedAt));
            ZomboidChecked=true;OnPropertyChanged(nameof(ZomboidTileStatus));OnPropertyChanged(nameof(ZomboidNamesText));OnPropertyChanged(nameof(PlayServerHint));
        }
    }

    // Game switcher badges: friends see which server is up without switching tabs.
    private bool MinecraftChecked {get;set;}
    private bool ZomboidChecked {get;set;}
    public string MinecraftTileStatus => TileStatus(MinecraftChecked,IsOnline,PlayersText);
    public string ZomboidTileStatus => TileStatus(ZomboidChecked,ZomboidOnline,ZomboidPlayersText);
    private static string TileStatus(bool checkedOnce,bool online,string players)
    {
        if(!checkedOnce)return "Checking server…";
        if(!online)return "Server not reachable";
        var count=(players??"").Split(' ')[0];
        return int.TryParse(count,out var n)?"Server online · "+n+(n==1?" player":" players"):"Server online";
    }

    // Who's on, per game. Names come cleaned from the status clients.
    public string MinecraftNamesText {get;private set;}="";
    public string ZomboidNamesText {get;private set;}="";

    // Shown under Play when the chosen game's server isn't answering. Play is never blocked by it.
    public string PlayServerHint
    {
        get
        {
            var zomboid=string.Equals(SelectedGameId,ChosenGame.Zomboid,StringComparison.Ordinal);
            var checkedOnce=zomboid?ZomboidChecked:MinecraftChecked;
            var online=zomboid?ZomboidOnline:IsOnline;
            if(!checkedOnce || online)return "";
            return (zomboid?"The Project Zomboid":"The Minecraft")+" server isn't answering right now. It may be off; you can still press Play.";
        }
    }

    // "Server's up!" alerts: one watch per game so the games never affect each other.
    private readonly ServerUpWatch _minecraftWatch=new ServerUpWatch();
    private readonly ServerUpWatch _zomboidWatch=new ServerUpWatch();
    /// <summary>Raised on the UI thread when a server comes online: (game name, details line).</summary>
    public event Action<string,string> ServerCameOnline;
    private bool _serverUpAlerts=true;
    public bool ServerUpAlerts
    {
        get=>_serverUpAlerts;
        set{if(_serverUpAlerts==value)return;_serverUpAlerts=value;OnPropertyChanged(nameof(ServerUpAlerts));SaveToggles();}
    }
    private void ReportCameOnline(string game,bool online,ServerUpWatch watch,string names)
    {
        if(!watch.Observe(online) || !ServerUpAlerts || GameRunning)return;
        var detail=string.IsNullOrEmpty(names)?"Open NORCOM and press Play to join.":"On now: "+names+". Press Play to join.";
        try{ServerCameOnline?.Invoke(game,detail);}catch(Exception ex){LauncherLog.Write("server alert "+ex.GetType().Name);}
    }

    // Re-check both servers every 30 seconds while the launcher is open (also while minimized, so the
    // "server's up" alert can fire). Paused while a game is running or the launcher is busy.
    public static readonly TimeSpan StatusInterval=TimeSpan.FromSeconds(30);
    private DispatcherTimer _statusTimer;
    private void StartStatusTimer()
    {
        if(_statusTimer!=null || QaGates.OfflineCheckRequested())return;
        _statusTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=StatusInterval};
        _statusTimer.Tick+=async (_,_)=>
        {
            if(GameRunning || IsBusy)return;
            try{await RefreshServerAsync();}catch(Exception ex){LauncherLog.Write("status timer "+ex.GetType().Name);}
        };
        _statusTimer.Start();
    }

    private async Task RefreshServerAsync()
    {
        _=RefreshZomboidStatusAsync();
        if(QaGates.OfflineCheckRequested() || Interlocked.Exchange(ref _statusRefreshing,1)!=0)return;
        try
        {
            var result=await Task.Run(HomeStatusClient.Read);
            IsOnline=result.ShowOnline;ServerHeadline=result.Headline;PlayersText=result.PlayersText;
            Motd=result.Detail;LatencyText=result.Source;
            ServerCheckedAt="Last check "+DateTime.Now.ToString("HH:mm:ss");OnPropertyChanged(nameof(ServerCheckedAt));
            var count=int.TryParse((result.PlayersText??"").Split(' ')[0],out var n)?n:0;
            MinecraftNamesText=result.ShowOnline?PlayerNames.Format(result.Names,count):"";
            ReportCameOnline("Minecraft",result.ShowOnline,_minecraftWatch,MinecraftNamesText);
        }
        catch(Exception ex){IsOnline=false;ServerHeadline="Status unknown";MinecraftNamesText="";Motd="The server could not be reached. Try Refresh status.";LauncherLog.Write("status "+ex.GetType().Name);}
        finally{Interlocked.Exchange(ref _statusRefreshing,0);MinecraftChecked=true;OnPropertyChanged(nameof(MinecraftTileStatus));OnPropertyChanged(nameof(MinecraftNamesText));OnPropertyChanged(nameof(PlayServerHint));}
    }

	private async Task LoadNewsAsync()
	{
		string news = await TryGet("https://raw.githubusercontent.com/Jefftey97/norcom-pack/main/news.md").ConfigureAwait(continueOnCapturedContext: true);
		string notes = await TryGet("https://raw.githubusercontent.com/Jefftey97/norcom-pack/main/pack-notes.md").ConfigureAwait(continueOnCapturedContext: true);
		string text = await TryGet("https://github.com/Jefftey97/norcom-pack/raw/refs/heads/main/pack.toml").ConfigureAwait(continueOnCapturedContext: true);
		string version = ((text == null) ? null : TomlLite.Parse(text).Keys.GetValueOrDefault("version"));
		string manifestJson = await TryGet("https://raw.githubusercontent.com/Jefftey97/norcom-pack/main/launcher/manifest.json").ConfigureAwait(continueOnCapturedContext: true);
		if (!string.IsNullOrWhiteSpace(manifestJson))
		{
			try
			{
				LauncherManifest? manifest = JsonSerializer.Deserialize<LauncherManifest>(manifestJson);
				if (manifest != null && !string.IsNullOrWhiteSpace(manifest.Notes))
				{
					UpdateNotes.Remember(NorcomPaths.LauncherDir, manifest, NorcomVersion.Current);
				}
			}
			catch (JsonException ex)
			{
				LauncherLog.Write("update notes " + ex.GetType().Name);
			}
		}
		if (news == null && File.Exists(Path.Combine(NorcomPaths.GameDir, "news.md")))
		{
			news = await File.ReadAllTextAsync(Path.Combine(NorcomPaths.GameDir, "news.md")).ConfigureAwait(continueOnCapturedContext: true);
		}
		if (notes == null && File.Exists(Path.Combine(NorcomPaths.GameDir, "pack-notes.md")))
		{
			notes = await File.ReadAllTextAsync(Path.Combine(NorcomPaths.GameDir, "pack-notes.md")).ConfigureAwait(continueOnCapturedContext: true);
		}
		NewsText = NewsComposer.Compose(NorcomVersion.Current, news, notes, version);
	}

	private async Task LoadDiscordAsync()
	{
		string path = Path.Combine(NorcomPaths.GameDir, "discord-link.txt");
		string text = ((!File.Exists(path)) ? (await TryGet("https://raw.githubusercontent.com/Jefftey97/norcom-pack/main/discord-link.txt").ConfigureAwait(continueOnCapturedContext: true)) : (await File.ReadAllTextAsync(path).ConfigureAwait(continueOnCapturedContext: true)));
		string packText = text;
		ApplyDiscord(packText);
	}

	private void ApplyDiscord(string? packText)
	{
		if (packText != null)
		{
			_packDiscordText = packText;
		}
		string path = Path.Combine(NorcomPaths.LauncherDir, "discord-invite.txt");
		string localFileText = (File.Exists(path) ? File.ReadAllText(path) : null);
		string path2 = Path.Combine(NorcomPaths.LauncherDir, "discord-link.txt");
		string legacyLauncherFileText = (File.Exists(path2) ? File.ReadAllText(path2) : null);
		DiscordUrl = DiscordLink.Choose(_packDiscordText, _settings.DiscordInviteUrl, Environment.GetEnvironmentVariable("NORCOM_DISCORD_INVITE"), localFileText, legacyLauncherFileText);
		DiscordEnabled = DiscordUrl != null;
	}

	public void SetCrashWebhook(string? url)
	{
		if (IsBusy || BridgeRuntime.HandoffScheduled) return;
		_settings.CrashWebhookUrl = url?.Trim() ?? "";
		_settings.Save(NorcomPaths.SettingsPath);
		RefreshCrashChannelStatus();
	}

	private void RefreshCrashChannelStatus()
	{
		string path = Path.Combine(NorcomPaths.LauncherDir, "crash-webhook.url");
		string fileText = (File.Exists(path) ? File.ReadAllText(path) : null);
		if (CrashIngest.Resolve(Environment.GetEnvironmentVariable("NORCOM_CRASH_INGEST"), "https://skaahanzi.tailefd7c9.ts.net/v1/crash") != null)
		{
			CrashChannelStatus = "Crash reports use the NORCOM receiver. The address is not shown.";
			return;
		}
		string text = CrashReportService.ResolveWebhook(Environment.GetEnvironmentVariable("NORCOM_CRASH_WEBHOOK"), _settings.CrashWebhookUrl, fileText);
		CrashChannelStatus = ((text == null) ? "Crash channel is not configured." : "Crash channel is configured. The address is not shown.");
	}

	public void DeliverQueuedReport(string reportPath)
	{
        StatusLine="A diagnostic report was saved locally. You can choose to send diagnostics from Settings.";
	}

	private string? CurrentWebhook()
	{
		string path = Path.Combine(NorcomPaths.LauncherDir, "crash-webhook.url");
		string fileText = (File.Exists(path) ? File.ReadAllText(path) : null);
		return CrashReportService.ResolveWebhook(Environment.GetEnvironmentVariable("NORCOM_CRASH_WEBHOOK"), _settings.CrashWebhookUrl, fileText);
	}

	private string? CurrentIngest()
	{
		return CrashIngest.Resolve(Environment.GetEnvironmentVariable("NORCOM_CRASH_INGEST"), "https://skaahanzi.tailefd7c9.ts.net/v1/crash");
	}

	private Task FlushCrashesAsync()
	{
		return CrashReportService.FlushAsync(_crashHttp, NorcomPaths.CrashOutbox, CurrentWebhook(), CurrentIngest(), WindowsVersion(), CrashIngest.ReadLogTail(NorcomPaths.LogPath), CancellationToken.None);
	}

	private Task<CrashReportService.Delivery> DeliverCrashAsync(string reportPath)
	{
		return CrashReportService.TryDeliverAsync(_crashHttp, reportPath, CurrentWebhook(), CurrentIngest(), WindowsVersion(), CrashIngest.ReadLogTail(NorcomPaths.LogPath), CancellationToken.None);
	}

	private static string WindowsVersion()
	{
		string oSDescription = RuntimeInformation.OSDescription;
		if (oSDescription.Length <= 40)
		{
			return oSDescription;
		}
		return oSDescription.Substring(0, 40);
	}

	private async Task<string?> TryGet(string url)
	{
		try
		{
			return await _metadataHttp.GetStringAsync(url).ConfigureAwait(continueOnCapturedContext: true);
		}
		catch (Exception ex)
		{
			LauncherLog.Write("Fetch failed " + url + " " + ex.Message);
			return null;
		}
	}

	[RelayCommand]
	private void OpenPrismDownload()
	{
		Process.Start(new ProcessStartInfo("https://prismlauncher.org/download/")
		{
			UseShellExecute = true
		});
	}

	[RelayCommand(CanExecute = "CanSignIn")]
	private Task SignInBrowserAsync()
	{
		return RunSignInAsync(MicrosoftPrompt.SystemBrowser);
	}

	[RelayCommand(CanExecute = "CanSignIn")]
	private Task SignInDeviceAsync()
	{
		return RunSignInAsync(MicrosoftPrompt.DeviceCode);
	}

	private bool CanSignIn()
	{
		return !IsBusy && !QaGates.OfflineCheckRequested();
	}

	[RelayCommand(CanExecute = "CanCancelSignIn")]
	private void CancelSignIn()
	{
		_authCts?.Cancel();
	}

	private bool CanCancelSignIn()
	{
		return _authCts != null;
	}

	[RelayCommand(CanExecute = "CanSignOut")]
	private async Task SignOutAsync()
	{
		if (QaGates.OfflineCheckRequested()) return;
		if (IsBusy)
		{
			return;
		}
		IsBusy = true;
		try
		{
			await _signIn.SignOutAsync(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: true);
			SignedIn = false;
			AccountStatus = "Sign in with Microsoft in Settings. NORCOM does not read the official launcher account, and Play does not start without a verified Minecraft profile.";
			StatusLine = "Signed out of NORCOM. The official launcher account was left alone.";
		}
		catch (Exception ex)
		{
			AccountStatus = "Microsoft sign-in was refused. Play was not started.";
			LauncherLog.Write("Sign-out failed: " + ex.GetType().Name);
		}
		finally
		{
			IsBusy = false;
		}
	}

	private bool CanSignOut()
	{
		return !IsBusy && !QaGates.OfflineCheckRequested() && (SignedIn
			|| File.Exists(Path.Combine(NorcomPaths.AuthDir, "session.bin"))
			|| File.Exists(Path.Combine(NorcomPaths.AuthDir, "msal.bin"))
			|| AccountStatus == AuthMessages.StorageUnavailable);
	}

	private async Task RunSignInAsync(MicrosoftPrompt prompt)
	{
		if (QaGates.OfflineCheckRequested()) return;
		if (IsBusy)
		{
			return;
		}
		IsBusy = true;
		_authCts = new CancellationTokenSource();
		CancelSignInCommand.NotifyCanExecuteChanged();
		try
		{
			AuthResult authResult = await _signIn.SignInAsync(prompt, delegate(DeviceCodePrompt code)
			{
				string text = code.Display;
				Application current = Application.Current;
				if (current != null)
				{
					((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)(Func<string>)(() => DeviceCodeText = text), Array.Empty<object>());
				}
			}, _authCts.Token).ConfigureAwait(continueOnCapturedContext: true);
			if (authResult.Failure == AuthFailure.None && (object)authResult.Session != null)
			{
				SignedIn = true;
				AccountStatus = AuthMessages.SignedIn(authResult.Session.Name);
			}
			else
			{
				SignedIn = _signIn.RestoreStored().SignedIn;
				AccountStatus = ((authResult.Failure == AuthFailure.Cancelled && SignedIn) ? _signIn.RestoreStored().Message : authResult.Message);
			}
			StatusLine = authResult.Message;
		}
		catch (Exception ex)
		{
			AccountStatus = "Microsoft or Minecraft could not be reached. Play was not started.";
			StatusLine = AccountStatus;
			LauncherLog.Write("Sign-in failed: " + ex.GetType().Name);
		}
		finally
		{
			_authCts.Dispose();
			_authCts = null;
			DeviceCodeText = "";
			IsBusy = false;
			CancelSignInCommand.NotifyCanExecuteChanged();
		}
	}

	private void SaveToggles()
	{
        if(_loadingSettings)return;
		_settings.LauncherSounds = LauncherSounds;
		_settings.CloseToTray = CloseToTray;
		_settings.ReduceMotion = ReduceMotion;
		_settings.AnimationsPausedWhilePlaying = PauseWhilePlaying;
		_settings.ServerUpAlerts = ServerUpAlerts;
		_settings.Save(NorcomPaths.SettingsPath);
	}

	private void QueueProgress(TransferSnapshot shot, CancellationTokenSource pump)
	{
		Application current = Application.Current;
		if (current == null)
		{
			return;
		}
		((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)(Action)delegate
		{
			if (!ReferenceEquals(_pump,pump) || pump.IsCancellationRequested) return;
			ApplyProgress(shot);
		}, Array.Empty<object>());
	}

	private void ApplyProgress(TransferSnapshot snap)
	{
		if (snap.Epoch < _progressEpoch)
		{
			return;
		}
		_progressEpoch = snap.Epoch;
		if (snap.Fraction > 0.0)
		{
			ProgressFraction = snap.Fraction;
		}
		if (string.IsNullOrWhiteSpace(snap.Label))
		{
			if (string.Equals(ProgressLabel, "Pack ready", StringComparison.Ordinal))
			{
				ProgressLabel = "";
				ProgressDetail = "";
			}
			return;
		}
		ProgressLabel = snap.Label;
		ProgressDetail = TransferMeter.Format(snap);
	}

	private CancellationTokenSource StartPump(TransferMeter meter)
	{
		_pump?.Cancel();
		_progressEpoch = 0;
		CancellationTokenSource cts = new CancellationTokenSource();
		_pump = cts;
		Task.Run(async delegate
		{
			try
			{
				while (!cts.IsCancellationRequested)
				{
					QueueProgress(meter.Snapshot(),cts);
					await Task.Delay(100, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			catch (OperationCanceledException)
			{
			}
		}, cts.Token);
		return cts;
	}

	private static void Open(string path)
	{
		Directory.CreateDirectory(path);
		Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"")
		{
			UseShellExecute = true
		});
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnPageChanged(LauncherPage value)
	{
		OnPropertyChanged("IsHome");
		OnPropertyChanged("IsSettings");
		OnPropertyChanged("IsGraphics");
		OnPropertyChanged(nameof(IsMinecraftPage));
		OnPropertyChanged(nameof(IsZomboidPage));
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnIsBusyChanged(bool value)
	{
        OnPropertyChanged(nameof(PlayAvailability));
        OnPropertyChanged(nameof(CanManageClient));
		((IRelayCommand)PlayCommand).NotifyCanExecuteChanged();
		((IRelayCommand)SignInBrowserCommand).NotifyCanExecuteChanged();
		((IRelayCommand)SignInDeviceCommand).NotifyCanExecuteChanged();
		((IRelayCommand)SignOutCommand).NotifyCanExecuteChanged();
		if (!value && _ramFromSpecsPending && !BridgeRuntime.HandoffScheduled)
		{
			_ramFromSpecsPending = false;
			ShowGameMemory();
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnGameRunningChanged(bool value)
	{
		((IRelayCommand)PlayCommand).NotifyCanExecuteChanged();
		OnPropertyChanged("PlayLabel");
        OnPropertyChanged(nameof(PlayAvailability));
        OnPropertyChanged(nameof(CanManageClient));
		OnPropertyChanged(nameof(CanStopSelectedGame));
		AnimationsPaused = value && PauseWhilePlaying;
		if (value)
		{
			StatusLine = "Minecraft is running. Glow animations are paused.";
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnDiscordInviteChanged(string value)
	{
		_settings.DiscordInviteUrl = value?.Trim() ?? "";
        if(!_loadingSettings)_settings.Save(NorcomPaths.SettingsPath);
		ApplyDiscord(null);
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnSignedInChanged(bool value)
	{
		((IRelayCommand)PlayCommand).NotifyCanExecuteChanged();
		((IRelayCommand)SignOutCommand).NotifyCanExecuteChanged();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnAccountStatusChanged(string value)
	{
		OnPropertyChanged("PlayAccountText");
		((IRelayCommand)SignOutCommand).NotifyCanExecuteChanged();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnSelectedTierChanged(GraphicsTier value)
	{
		OnPropertyChanged("TierSummary");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnAutoOnChanged(bool value)
	{
		OnPropertyChanged("TierSummary");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnMemoryMbChanged(double value)
	{
		OnPropertyChanged("MemoryLabel");
        if(_loadingSettings || _syncingRam)return;
		RamBudget budget = RamBudget.Create(_specs.RamBytes, _specs.FreeRamBytes, (int)value);
		if (budget.ChosenMb != (int)value)
		{
			_syncingRam = true;
			MemoryMb = budget.ChosenMb;
			_syncingRam = false;
		}
		Active.CommitRam(budget.ChosenMb, _specs.RamBytes, _specs.FreeRamBytes);
		NotifyRam();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnLauncherSoundsChanged(bool value)
	{
		SaveToggles();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnCloseToTrayChanged(bool value)
	{
		SaveToggles();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnReduceMotionChanged(bool value)
	{
		SaveToggles();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.0.0")]
	private void OnPauseWhilePlayingChanged(bool value)
	{
		SaveToggles();
		AnimationsPaused = GameRunning && value;
	}

	private sealed class ShellPlayContext : IPlayContext
	{
		private readonly ShellViewModel _shell;

		public ShellPlayContext(ShellViewModel shell)
		{
			_shell = shell;
		}

		public HttpClient Http => _shell._http;

		public bool IsBusy => _shell.IsBusy;

		public bool HandoffScheduled => BridgeRuntime.HandoffScheduled;

		public void SetBusy(bool value)
		{
			_shell.OnUi(() => _shell.IsBusy = value);
		}

		public double ProgressFraction
		{
			get => _shell.ProgressFraction;
			set => _shell.OnUi(() => _shell.ProgressFraction = value);
		}

		public string ProgressLabel
		{
			get => _shell.ProgressLabel;
			set => _shell.OnUi(() => _shell.ProgressLabel = value);
		}

		public string ProgressDetail
		{
			get => _shell.ProgressDetail;
			set => _shell.OnUi(() => _shell.ProgressDetail = value);
		}

		public string StatusLine
		{
			get => _shell.StatusLine;
			set => _shell.OnUi(() => _shell.StatusLine = value);
		}

		public string AccountStatus
		{
			get => _shell.AccountStatus;
			set => _shell.OnUi(() => _shell.AccountStatus = value);
		}

		public bool LauncherSounds => _shell.LauncherSounds;

		public void PlaySound()
		{
			UiSound.Play();
		}

		public int MemoryMb => (int)_shell.MemoryMb;

		public bool GameRunning => _shell.GameRunning;

		public void SetGameRunning(bool value)
		{
			_shell.OnUi(() => _shell.GameRunning = value);
		}

		public CancellationTokenSource StartMeter(TransferMeter meter)
		{
			return _shell.StartPump(meter);
		}

		public void StopMeter(CancellationTokenSource pump)
		{
			pump?.Cancel();
		}

		public Task<bool> AcquirePin(TimeSpan timeout)
		{
			return _shell._pinLock.WaitAsync(timeout);
		}

		public void ReleasePin(bool owned)
		{
			if (owned)
			{
				_shell._pinLock.Release();
			}
		}

		public Task PollPin(CancellationToken ct)
		{
			return _shell.OnUi(() => _shell.PollLivePinCoreAsync(true, true, ct));
		}

		public Task LoadNews()
		{
			return _shell.OnUi(() => _shell.LoadNewsAsync());
		}

		public Task LoadDiscord()
		{
			return _shell.OnUi(() => _shell.LoadDiscordAsync());
		}

		public void ArmWatch()
		{
			_shell._gameWatchUntilUtc = DateTime.UtcNow.Add(PrismPlay.OpenBudget);
		}

		public void AttachObservers()
		{
			PrismPlay.GameObserved = _shell.ClearPackReady;
			PrismPlay.StatusObserved = delegate(string text)
			{
				_shell.OnUi(delegate
				{
					_shell.StatusLine = text;
					_shell.AccountStatus = text;
					_shell.ProgressLabel = text;
				});
			};
			PrismPlay.GameProcessObserved = delegate(int? pid)
			{
				if (pid is int id && id > 0)
				{
					_shell.OnUi(delegate
					{
						_shell.RememberLaunchedGame(id);
					});
				}
			};
		}

		public void DetachObservers()
		{
			PrismPlay.GameObserved = null;
			PrismPlay.StatusObserved = null;
			PrismPlay.GameProcessObserved = null;
		}

		public void RefreshLaunched()
		{
			_shell.OnUi(_shell.RefreshLaunchedGame);
		}

		public void Apply(PlayOutcome outcome)
		{
			_shell.OnUi(delegate
			{
				_shell.ProgressFraction = outcome.Started ? 1.0 : 0.0;
				_shell.ProgressLabel = outcome.Label;
				_shell.ProgressDetail = "";
				if (!string.IsNullOrWhiteSpace(outcome.Message))
				{
					_shell.StatusLine = outcome.Message;
					_shell.AccountStatus = outcome.Message;
				}
				if (!outcome.Started && outcome.Message == PlayAdmission.AlreadyRunning)
				{
					_shell.GameRunning = true;
				}
				LauncherLog.Write(outcome.Started ? "play started" : "play blocked");
			});
		}

		public void NotifyCommands()
		{
			_shell.OnUi(delegate
			{
				_shell.OnPropertyChanged(nameof(PlayAvailability));
				_shell.OnPropertyChanged(nameof(GamePickerDetail));
				((IRelayCommand)_shell.PlayCommand).NotifyCanExecuteChanged();
			});
		}

		public string AvailabilityText()
		{
			return _shell.PlayAvailability;
		}
	}
}
