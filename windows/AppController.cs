// DeepSeek Peak Widget — контроллер приложения: трей, таймеры, баланс, автозагрузка, связь окон.
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeepSeekPeakWidget;

internal sealed class AppController : ApplicationContext
{
    private readonly string _configPath;
    private AppConfig _config;
    private BalanceState _balance = new() { Status = "no_key" };

    private readonly WidgetForm _widget;
    private SettingsForm? _settings;
    private readonly NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _tickTimer;
    private readonly System.Windows.Forms.Timer _balanceTimer;

    private readonly SynchronizationContext _sync;
    private readonly EventWaitHandle _showEvent;
    private readonly RegisteredWaitHandle _showWait;

    private int _balanceSeq;
    private int _balanceInFlightSeq;
    private bool _balanceInFlight;
    private CancellationTokenSource? _balanceCts;
    private bool _exiting;

    public AppConfig Config => _config;
    public string ConfigPath => _configPath;
    public BalanceState CurrentBalance => _balance;

    public AppController()
    {
        _sync = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

        _configPath = ConfigStore.ConfigPath();
        _config = ConfigStore.Load(_configPath);
        try
        {
            if (!File.Exists(_configPath)) ConfigStore.Save(_config, _configPath);
        }
        catch (Exception)
        {
            // ignore
        }
        ApplyAutostart();
        InitBalanceFromCache();

        _widget = new WidgetForm(this, _config);

        _tray = new NotifyIcon
        {
            Icon = AppIcon.Load(),
            Text = AppInfo.Name,
            Visible = true,
        };
        _tray.ContextMenuStrip = BuildTrayMenu();
        _tray.DoubleClick += (_, _) => OpenSettings();
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenSettings();
        };

        _tickTimer = new System.Windows.Forms.Timer { Interval = 200 };
        _tickTimer.Tick += OnTick;

        _balanceTimer = new System.Windows.Forms.Timer();
        _balanceTimer.Tick += (_, _) =>
        {
            if (!_exiting && _config.ShowBalance && !string.IsNullOrEmpty(_config.ApiKey))
                _ = RefreshBalanceAsync(manual: false);
        };
        RestartBalanceTimer();

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowSettingsEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(
            _showEvent,
            (_, _) => PostToUi(OpenSettings),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        _widget.Show();
        UpdateWidget();
        _tickTimer.Start();

        if (_config.ShowBalance && !string.IsNullOrEmpty(_config.ApiKey) &&
            !CacheIsFresh(_config.BalanceCache, _config.BalanceRefreshMin))
        {
            _ = RefreshBalanceAsync(manual: false);
        }
    }

    private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private void PostToUi(Action action)
    {
        try
        {
            _sync.Post(_ =>
            {
                if (!_exiting) action();
            }, null);
        }
        catch (Exception)
        {
            // ignore
        }
    }

    // ------------------------------------------------------------------
    // Контекстные меню и трей
    // ------------------------------------------------------------------

    private ContextMenuStrip BuildTrayMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Настройки…", null, (_, _) => OpenSettings());
        menu.Items.Add("Обновить баланс", null, (_, _) => RefreshBalance(manual: true));
        menu.Items.Add("Сбросить позицию", null, (_, _) => ResetPosition());
        menu.Items.Add("Сайт: " + AppInfo.SiteHost, null, (_, _) => OpenSite());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem($"{AppInfo.Name} {AppInfo.Version}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => ExitApp());
        return menu;
    }

    public void ShowWidgetMenu(WidgetForm owner)
    {
        if (_exiting) return;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Настройки…", null, (_, _) => OpenSettings());
        menu.Items.Add("Обновить баланс", null, (_, _) => RefreshBalance(manual: true));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Сбросить позицию", null, (_, _) => ResetPosition());
        menu.Items.Add("Сайт: " + AppInfo.SiteHost, null, (_, _) => OpenSite());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem($"{AppInfo.Name} {AppInfo.Version}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => ExitApp());
        menu.Closed += (_, _) =>
        {
            try { menu.Dispose(); }
            catch (Exception) { }
        };
        try { Win32.SetForegroundWindow(owner.Handle); }
        catch (Exception) { }
        menu.Show(owner, owner.PointToClient(Cursor.Position));
    }

    public void OpenSettings()
    {
        if (_exiting) return;
        if (_settings is null || _settings.IsDisposed)
            _settings = new SettingsForm(this);
        _settings.RefreshFromConfig();
        if (_settings.WindowState == FormWindowState.Minimized)
            _settings.WindowState = FormWindowState.Normal;
        _settings.Show();
        _settings.BringToFront();
        _settings.Activate();
    }

    public void OpenSite()
    {
        try
        {
            Process.Start(new ProcessStartInfo(AppInfo.SiteUrl) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // ignore
        }
    }

    // ------------------------------------------------------------------
    // Обновление виджета и конфигурации
    // ------------------------------------------------------------------

    private void OnTick(object? sender, EventArgs e)
    {
        if (_exiting) return;
        UpdateWidget();
        if (_settings is { Visible: true }) _settings.UpdateDynamic();
    }

    private void UpdateWidget()
    {
        if (_exiting) return;
        var now = NowMs();
        var state = Schedule.GetState(now, _config);
        var disp = TimeZones.BuildDisplay(state, now, _config);
        _widget.UpdateView(state, disp, _balance, _config);
    }

    private void SaveConfig()
    {
        try
        {
            ConfigStore.Save(_config, _configPath);
        }
        catch (Exception)
        {
            // ignore
        }
    }

    public void UpdateConfig(Action<AppConfig> mutate)
    {
        var prev = _config;
        var next = _config.Clone();
        mutate(next);
        next = ConfigStore.Normalize(next);
        var keyChanged = !string.Equals(prev.ApiKey, next.ApiKey, StringComparison.Ordinal);
        if (keyChanged)
        {
            next.BalanceCache = null;
            next = ConfigStore.Normalize(next);
        }
        _config = next;
        SaveConfig();

        var positionChanged = prev.Position != next.Position || prev.Margin != next.Margin ||
                              prev.CustomX != next.CustomX || prev.CustomY != next.CustomY;
        _widget.ApplyConfig(_config, reposition: positionChanged);
        if (prev.Autostart != next.Autostart) ApplyAutostart();
        _settings?.RefreshFromConfig();
        HandleBalanceConfigChange(prev, keyChanged);
        UpdateWidget();
    }

    public void SaveWidgetPosition(int x, int y)
    {
        var next = _config.Clone();
        next.Position = "free";
        next.CustomX = Math.Clamp(x, ConfigStore.MinCoord, ConfigStore.MaxCoord);
        next.CustomY = Math.Clamp(y, ConfigStore.MinCoord, ConfigStore.MaxCoord);
        next = ConfigStore.Normalize(next);
        if (next.Position == _config.Position && next.CustomX == _config.CustomX && next.CustomY == _config.CustomY)
            return;
        _config = next;
        SaveConfig();
        _settings?.RefreshFromConfig();
    }

    public void ResetPosition()
    {
        UpdateConfig(c =>
        {
            c.Position = "top-right";
            c.CustomX = null;
            c.CustomY = null;
        });
        _widget.ApplyConfig(_config, reposition: true);
        if (!_widget.Visible) _widget.Show();
        UpdateWidget();
    }

    public void ResetAllSettings()
    {
        var prev = _config;
        _config = ConfigStore.Default();
        SaveConfig();

        _balanceSeq++;
        try { _balanceCts?.Cancel(); }
        catch (Exception) { }
        _balanceInFlight = false;
        _balance = new BalanceState { Status = "no_key" };

        _widget.ApplyConfig(_config, reposition: true);
        ApplyAutostart();
        RestartBalanceTimer();
        _settings?.RefreshFromConfig();
        _settings?.UpdateBalanceStatus(_balance);
        UpdateWidget();
        if (!_widget.Visible) _widget.Show();
    }

    // ------------------------------------------------------------------
    // Автозагрузка (HKCU\Software\Microsoft\Windows\CurrentVersion\Run)
    // ------------------------------------------------------------------

    private void ApplyAutostart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if (key is null) return;
            if (_config.Autostart)
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe))
                    key.SetValue(AppInfo.TrayRunName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(AppInfo.TrayRunName, throwOnMissingValue: false);
            }
        }
        catch (Exception)
        {
            // ignore
        }
    }

    // ------------------------------------------------------------------
    // Баланс DeepSeek
    // ------------------------------------------------------------------

    private static BalanceState StateFromCache(BalanceCache cache) => new()
    {
        Status = "ok",
        IsAvailable = cache.IsAvailable,
        BalanceInfos = cache.BalanceInfos.Select(i => i.Clone()).ToList(),
        FetchedAt = cache.FetchedAt,
        DailyDate = cache.DailyDate,
        DailyBaseline = new Dictionary<string, double>(cache.DailyBaseline),
        LastDate = cache.LastDate,
        LastBalances = new Dictionary<string, double>(cache.LastBalances),
    };

    private void InitBalanceFromCache()
    {
        if (_config.ShowBalance && !string.IsNullOrEmpty(_config.ApiKey) &&
            _config.BalanceCache is { Ok: true } cache)
        {
            _balance = StateFromCache(cache);
        }
        else
        {
            _balance = new BalanceState { Status = "no_key" };
        }
    }

    private static bool CacheIsFresh(BalanceCache? cache, int refreshMin)
    {
        if (cache is not { Ok: true } || cache.FetchedAt <= 0) return false;
        var age = NowMs() - cache.FetchedAt;
        var ttl = Math.Clamp(refreshMin, ConfigStore.MinBalanceRefreshMin, ConfigStore.MaxBalanceRefreshMin) * 60_000L;
        return age >= 0 && age < ttl;
    }

    private void RestartBalanceTimer()
    {
        _balanceTimer.Stop();
        var minutes = Math.Clamp(_config.BalanceRefreshMin, ConfigStore.MinBalanceRefreshMin, ConfigStore.MaxBalanceRefreshMin);
        _balanceTimer.Interval = minutes * 60_000;
        _balanceTimer.Start();
    }

    private void SetBalanceState(BalanceState next)
    {
        _balance = next;
        _settings?.UpdateBalanceStatus(next);
        UpdateWidget();
    }

    public void RefreshBalance(bool manual = false)
    {
        if (_exiting) return;
        _ = RefreshBalanceAsync(manual);
    }

    private async Task RefreshBalanceAsync(bool manual)
    {
        var key = _config.ApiKey;
        if (string.IsNullOrEmpty(key))
        {
            SetBalanceState(new BalanceState { Status = "no_key" });
            return;
        }
        if (!manual && _balanceInFlight && _balanceInFlightSeq == _balanceSeq && _config.ApiKey == key)
            return;

        var seq = ++_balanceSeq;
        try { _balanceCts?.Cancel(); }
        catch (Exception) { }
        var cts = new CancellationTokenSource();
        _balanceCts = cts;
        _balanceInFlight = true;
        _balanceInFlightSeq = seq;

        if (manual || _balance.Status != "ok")
            SetBalanceState(new BalanceState { Status = "loading" });

        BalanceFetchResult result;
        try
        {
            result = await DeepSeekPeakWidget.Balance.FetchBalanceAsync(key, null, DeepSeekPeakWidget.Balance.BalanceUrl, DeepSeekPeakWidget.Balance.DefaultTimeoutMs, cts.Token)
                .ConfigureAwait(false);
        }
        catch (Exception)
        {
            result = new BalanceFetchResult { Ok = false, Code = "network" };
        }

        PostToUi(() => OnBalanceFetched(seq, key, result));
    }

    private void OnBalanceFetched(int seq, string key, BalanceFetchResult result)
    {
        if (seq == _balanceInFlightSeq) _balanceInFlight = false;
        if (_exiting) return;
        if (seq != _balanceSeq) return;
        if (!string.Equals(key, _config.ApiKey, StringComparison.Ordinal)) return;
        if (!_config.ShowBalance) return;

        if (result.Ok)
        {
            var cache = Balance.BuildCache(result, _config.BalanceCache, NowMs());
            var next = _config.Clone();
            next.BalanceCache = cache;
            _config = ConfigStore.Normalize(next);
            SaveConfig();
            SetBalanceState(StateFromCache(cache));
        }
        else
        {
            if (result.Code == "unauthorized" && _config.BalanceCache is not null)
            {
                var next = _config.Clone();
                next.BalanceCache = null;
                _config = ConfigStore.Normalize(next);
                SaveConfig();
            }
            SetBalanceState(new BalanceState
            {
                Status = result.Code == "unauthorized" ? "unauthorized" : "error",
            });
        }
    }

    private void HandleBalanceConfigChange(AppConfig prev, bool keyChanged)
    {
        if (prev.BalanceRefreshMin != _config.BalanceRefreshMin)
            RestartBalanceTimer();

        if (keyChanged)
        {
            _balanceSeq++;
            try { _balanceCts?.Cancel(); }
            catch (Exception) { }
            _balanceInFlight = false;
            if (!string.IsNullOrEmpty(_config.ApiKey) && _config.ShowBalance)
                _ = RefreshBalanceAsync(manual: true);
            else
                SetBalanceState(new BalanceState { Status = "no_key" });
            return;
        }

        if (prev.ShowBalance == _config.ShowBalance) return;

        if (!_config.ShowBalance)
        {
            _balanceSeq++;
            try { _balanceCts?.Cancel(); }
            catch (Exception) { }
            _balanceInFlight = false;
            SetBalanceState(new BalanceState { Status = "no_key" });
            return;
        }

        if (string.IsNullOrEmpty(_config.ApiKey))
        {
            SetBalanceState(new BalanceState { Status = "no_key" });
            return;
        }

        if (CacheIsFresh(_config.BalanceCache, _config.BalanceRefreshMin) && _config.BalanceCache is { Ok: true } fresh)
        {
            SetBalanceState(StateFromCache(fresh));
        }
        else if (_config.BalanceCache is { Ok: true } cached)
        {
            SetBalanceState(StateFromCache(cached));
            _ = RefreshBalanceAsync(manual: false);
        }
        else
        {
            _ = RefreshBalanceAsync(manual: true);
        }
    }

    // ------------------------------------------------------------------
    // Выход
    // ------------------------------------------------------------------

    public void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        try { _tickTimer.Stop(); }
        catch (Exception) { }
        try { _balanceTimer.Stop(); }
        catch (Exception) { }
        try { _balanceCts?.Cancel(); }
        catch (Exception) { }
        SaveConfig();
        try { _tray.Visible = false; _tray.Dispose(); }
        catch (Exception) { }
        try { _settings?.CloseForExit(); _settings?.Dispose(); }
        catch (Exception) { }
        try { _widget.CloseForExit(); _widget.Dispose(); }
        catch (Exception) { }
        try { _showWait.Unregister(null); }
        catch (Exception) { }
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _showWait.Unregister(null); }
            catch (Exception) { }
            try { _showEvent.Dispose(); }
            catch (Exception) { }
            try { _tickTimer.Dispose(); }
            catch (Exception) { }
            try { _balanceTimer.Dispose(); }
            catch (Exception) { }
            try { _tray.Dispose(); }
            catch (Exception) { }
            try { _settings?.Dispose(); }
            catch (Exception) { }
            try { _widget.Dispose(); }
            catch (Exception) { }
        }
        base.Dispose(disposing);
    }
}
