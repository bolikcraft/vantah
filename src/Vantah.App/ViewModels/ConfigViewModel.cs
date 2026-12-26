using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vantah.App.Localization;
using Vantah.App.Services;
using Vantah.Core.Appearance;
using Vantah.Core.Autostart;
using Vantah.Core.Config;
using Vantah.Core.Errors;
using Vantah.Core.Localization;
using Vantah.Core.Logs;
using Vantah.Core.Models;
using Vantah.Core.Notifications;
using Vantah.Core.Settings;
using Vantah.Core.State;
using Vantah.Core.Update;
using Vantah.Core.Vpn;

namespace Vantah.App.ViewModels;

/// <summary>Язык интерфейса в выпадающем списке. Display — самоназвание, не переводится.</summary>
public sealed record LanguageOption(string Code, string Display);

/// <summary>
/// Категория настроек, открытая в окне. Порядок значений — порядок пунктов слева.
/// </summary>
public enum SettingsCategory { General, Connection, Tunnel, Startup, Privacy }

/// <summary>
/// Вкладка «Настройки». Тумблеры и выпадающие списки применяются сразу, текстовые поля — по кнопке.
/// Форма всегда перерисовывается из ответа CLI, а не из введённого: показываем применённое, а не желаемое.
/// </summary>
public partial class ConfigViewModel : ErrorAwareViewModel, IReloadableSection
{
    private readonly IConfigService _config;
    private readonly LanguageStore _languageStore;
    private readonly IUpdateChecker _updates;
    private readonly ILogExporter _logs;
    private readonly Func<Task<string?>> _pickFolder;
    private readonly AutoConnectStore _autoConnect;
    private readonly AutostartService _autostart;
    private readonly AppUpdateService? _appUpdates;
    private readonly KillSwitchStore _killSwitch;
    private readonly ICliUpdater? _updater;
    private readonly WindowTransparency _transparency;
    private readonly LoggingStore _logging;
    private readonly NotificationsStore _notifications;
    private readonly IAppLog _appLog;
    private bool _lastRadioWasFastest;

    // Подавляет авто-применение, пока форму заполняем программно: иначе загрузка конфига
    // тут же отправила бы обратно в CLI всё, что только что из него прочитали.
    private bool _loading;

    // Последний прочитанный из CLI конфиг: к нему возвращаем тумблер, если CLI отверг команду.
    private VpnConfig _last = new();

    public ConfigViewModel(
        IConfigService config,
        AppStateStore store,
        LanguageStore languageStore,
        IUpdateChecker updates,
        ILogExporter logs,
        Func<Task<string?>> pickFolder,
        AutoConnectStore? autoConnect = null,
        AutostartService? autostart = null,
        AppUpdateService? appUpdates = null,
        KillSwitchStore? killSwitch = null,
        ICliUpdater? updater = null,
        WindowTransparency? transparency = null,
        LoggingStore? logging = null,
        IAppLog? appLog = null,
        NotificationsStore? notifications = null)
    {
        _config = config;
        _languageStore = languageStore;
        _updates = updates;
        _logs = logs;
        _pickFolder = pickFolder;
        // Опциональны ради старых мест создания вьюмодели (тесты других вкладок), которым
        // автоподключение/автозапуск не интересны: без явных зависимостей — дефолтные пути,
        // как в App.axaml.cs. Тем, кому поведение важно (наш тест), передают свои — на temp.
        _autoConnect = autoConnect ?? new AutoConnectStore();
        _autostart = autostart ?? new AutostartService(
            VantahPaths.AutostartDir,
            Environment.ProcessPath ?? "vantah", "vantah");
        // Проверка обновлений самого Vantah тоже опциональна: без неё тумблер просто
        // показывает значение по умолчанию и никуда не пишет.
        _appUpdates = appUpdates;
        // Kill switch — свой локальный стор (флаг connect --boot); опционален как автозапуск.
        _killSwitch = killSwitch ?? new KillSwitchStore();
        // Установка обновления CLI тоже опциональна: без неё команда «Обновить сейчас»
        // ничего не делает (кнопка живёт только в баннере обновления).
        _updater = updater;
        // Прозрачность окон — своё локальное хранилище, опционально как автозапуск.
        _transparency = transparency ?? new WindowTransparency(new WindowOpacityStore());
        // Лог приложения: стор — настройка, _appLog — сам лог, который тумблер включает на лету.
        // Без переданного лога тумблер только пишет настройку (следующий запуск её подхватит).
        _logging = logging ?? new LoggingStore();
        _appLog = appLog ?? NullAppLog.Instance;
        // Уведомления об обрыве — своё локальное хранилище, опционально как автозапуск.
        _notifications = notifications ?? new NotificationsStore();

        // Пишем в backing-поле, а не в свойство: стартовый язык — не выбор пользователя,
        // сохранять его в ~/.config/vantah/language незачем.
        var current = Localizer.Instance.Language;
        _selectedLanguage = Languages.FirstOrDefault(l => l.Code == current) ?? Languages[0];

        // Статус и плашка обновления собираются в коде — после смены языка пересобираем их
        // из запомненных ключей, иначе они висят на прежнем языке до перезапуска.
        Localizer.Instance.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(RefreshTexts);

        store.Changed += (_, s) => Dispatcher.UIThread.Post(() =>
            IsConnectedWarningVisible = s.Connection == ConnectionState.Connected);
        IsConnectedWarningVisible = store.Current.Connection == ConnectionState.Connected;

        // Автоподключение и автозапуск читаются не из CLI, а из своих локальных хранилищ —
        // грузим их так же под _loading, чтобы инициализация формы не улетела обратно записью.
        _loading = true;
        try
        {
            var mode = _autoConnect.Load();
            AutoConnectEnabled = mode != AutoConnectMode.Off;
            AutoConnectUseFastest = mode == AutoConnectMode.Fastest;
            _lastRadioWasFastest = AutoConnectUseFastest;
            AutostartEnabled = _autostart.IsEnabled();
            StartMinimized = _autostart.IsMinimized();
            CheckAppUpdates = _appUpdates?.Enabled ?? true;
            KillSwitchEnabled = _killSwitch.Load();
            LoggingEnabled = _logging.Load();
            ConnectionAlerts = _notifications.Load();
            WindowOpacity = _transparency.Percent;
        }
        finally { _loading = false; }

        LoadTask = LoadAsync();
        UpdateCheckTask = CheckForUpdatesAsync();
    }

    /// <summary>
    /// Языки интерфейса. Название каждого — на нём самом, поэтому не переводится. Порядок:
    /// языки авторов первыми, дальше по алфавиту самоназваний. Список должен совпадать с
    /// <see cref="CultureSelector.Supported"/> — это проверяет тест.
    /// </summary>
    public static IReadOnlyList<LanguageOption> AllLanguages { get; } = new[]
    {
        new LanguageOption("en", "English"),
        new LanguageOption("ru", "Русский"),
        new LanguageOption("de", "Deutsch"),
        new LanguageOption("es", "Español"),
        new LanguageOption("fr", "Français"),
        new LanguageOption("id", "Bahasa Indonesia"),
        new LanguageOption("it", "Italiano"),
        new LanguageOption("pl", "Polski"),
        new LanguageOption("pt-BR", "Português (Brasil)"),
        new LanguageOption("tr", "Türkçe"),
        new LanguageOption("uk", "Українська"),
        new LanguageOption("zh-Hans", "简体中文"),
    };

    /// <summary>Тот же список для привязки в XAML (у статического свойства биндинг неудобен).</summary>
    public IReadOnlyList<LanguageOption> Languages => AllLanguages;

    [ObservableProperty] private LanguageOption _selectedLanguage;

    // Выбор языка в UI: переключаем на лету и запоминаем на следующий запуск.
    partial void OnSelectedLanguageChanged(LanguageOption value)
    {
        Localizer.Instance.SetLanguage(value.Code);
        _languageStore.Save(value.Code);
    }

    // Токены CLI — техническая номенклатура, одинаковая на всех языках, поэтому не переводятся.
    public IReadOnlyList<string> ProtocolOptions { get; } = ["auto", "http2", "quic"];
    public IReadOnlyList<string> ChannelOptions { get; } = ["release", "beta", "nightly"];
    public IReadOnlyList<string> RoutingOptions { get; } = ["auto", "script", "none"];

    [ObservableProperty] private bool _isSocksMode;
    [ObservableProperty] private string _socksPort = "1080";
    [ObservableProperty] private string _socksHost = "127.0.0.1";
    [ObservableProperty] private string _socksUsername = "";
    [ObservableProperty] private string _socksPassword = "";
    [ObservableProperty] private string _dnsUpstream = "";
    [ObservableProperty] private bool _changeSystemDns;
    [ObservableProperty] private bool _postQuantum;
    [ObservableProperty] private bool _showNotifications;
    [ObservableProperty] private bool _debugLogging;
    [ObservableProperty] private bool _crashReporting;
    [ObservableProperty] private bool _telemetry;
    [ObservableProperty] private bool _showHints;
    [ObservableProperty] private string _interfaceOverride = "";
    [ObservableProperty] private string _selectedProtocol = "auto";
    [ObservableProperty] private string _selectedChannel = "release";
    [ObservableProperty] private string _selectedRouting = "auto";

    [ObservableProperty] private bool _exclusionsTcpEarlyAck;
    [ObservableProperty] private bool _exclusionsPreresolve = true;
    [ObservableProperty] private string _exclusionsPreresolveMaxQueries = "50";
    [ObservableProperty] private string _exclusionsScannablePorts = "";
    [ObservableProperty] private string _tunDeviceName = "";
    [ObservableProperty] private bool _tunDeviceNameUseExisting;

    [ObservableProperty] private bool _isBusy;

    // Открытая категория. Панели остальных категорий остаются в дереве скрытыми.
    [ObservableProperty] private SettingsCategory _selectedCategory = SettingsCategory.General;

    /// <summary>Индекс выбранной категории: по нему связана навигация (SelectedIndex).</summary>
    /// <remarks>
    /// Список пишет -1, когда теряет выделение. Категория при этом не меняется, а уведомление
    /// возвращает списку прежний выбранный пункт.
    /// </remarks>
    public int CategoryIndex
    {
        get => (int)SelectedCategory;
        set
        {
            if (value < 0 || value > (int)SettingsCategory.Privacy)
            {
                OnPropertyChanged(nameof(CategoryIndex));
                return;
            }
            SelectedCategory = (SettingsCategory)value;
        }
    }

    public bool ShowGeneral => SelectedCategory == SettingsCategory.General;
    public bool ShowConnection => SelectedCategory == SettingsCategory.Connection;
    public bool ShowTunnel => SelectedCategory == SettingsCategory.Tunnel;
    public bool ShowStartup => SelectedCategory == SettingsCategory.Startup;
    public bool ShowPrivacy => SelectedCategory == SettingsCategory.Privacy;

    partial void OnSelectedCategoryChanged(SettingsCategory value)
    {
        OnPropertyChanged(nameof(CategoryIndex));
        OnPropertyChanged(nameof(ShowGeneral));
        OnPropertyChanged(nameof(ShowConnection));
        OnPropertyChanged(nameof(ShowTunnel));
        OnPropertyChanged(nameof(ShowStartup));
        OnPropertyChanged(nameof(ShowPrivacy));
    }

    // Состояние загрузки конфига. До первого ответа `config show` форму показывать нельзя:
    // иначе пользователь видит дефолты вьюмодели и принимает их за свои настройки.
    // Пока грузим — скелетон, при сбое — текст ошибки и «Обновить», и только потом сама форма.
    [ObservableProperty] private bool _isLoading = true;
    // Причина сбоя, а не готовая строка: после смены языка сообщение пересобирается (см. RefreshTexts).
    private UiText _loadErrorValue;
    [ObservableProperty] private string? _loadError;

    /// <summary>Конфиг прочитан — можно показывать страницы настроек, предупреждения и статус.</summary>
    public bool IsLoaded => !IsLoading && LoadError is null;

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsLoaded));
    partial void OnLoadErrorChanged(string? value) => OnPropertyChanged(nameof(IsLoaded));

    // Статус («сохранено», путь к логам) и плашка обновления — тоже значения, а не готовые
    // строки: после смены языка пересобираются из тех же ключей (см. RefreshTexts).
    private UiText _statusValue;
    private UiText _updateValue;
    [ObservableProperty] private string? _statusText;
    [ObservableProperty] private bool _isConnectedWarningVisible;
    [ObservableProperty] private bool _isUpdateAvailable;
    [ObservableProperty] private string _updateMessage = "";

    [ObservableProperty] private bool _autoConnectEnabled;
    [ObservableProperty] private bool _autoConnectUseFastest;
    [ObservableProperty] private bool _autostartEnabled;
    [ObservableProperty] private bool _startMinimized = true;
    [ObservableProperty] private bool _checkAppUpdates = true;
    [ObservableProperty] private bool _killSwitchEnabled;
    [ObservableProperty] private bool _loggingEnabled;

    /// <summary>Сообщать о потере VPN и о его возвращении. По умолчанию включено.</summary>
    [ObservableProperty] private bool _connectionAlerts = true;

    partial void OnAutoConnectEnabledChanged(bool value) => PersistAutoConnect();

    partial void OnAutoConnectUseFastestChanged(bool value)
    {
        if (_loading) return;
        _lastRadioWasFastest = value;
        PersistAutoConnect();
    }

    partial void OnAutostartEnabledChanged(bool value)
    {
        if (_loading) return;
        if (value) _autostart.Enable(StartMinimized); else _autostart.Disable();
    }

    // Ключ запуска живёт в самой записи автозапуска, поэтому её надо переписать целиком.
    // Без включённого автозапуска писать нечего: тумблер в UI в этот момент недоступен.
    partial void OnStartMinimizedChanged(bool value)
    {
        if (_loading || !AutostartEnabled) return;
        _autostart.Enable(value);
    }

    partial void OnCheckAppUpdatesChanged(bool value)
    {
        if (_loading || _appUpdates is null) return;
        _appUpdates.Enabled = value;
    }

    partial void OnKillSwitchEnabledChanged(bool value)
    {
        if (_loading) return;
        _killSwitch.Save(value);
    }

    partial void OnLoggingEnabledChanged(bool value)
    {
        if (_loading) return;
        _logging.Save(value);
        // Порядок важен: выключение записываем, пока лог ещё пишет, включение — уже после.
        if (value)
        {
            _appLog.Enabled = true;
            _appLog.Write("лог включён");
        }
        else
        {
            _appLog.Write("лог выключен");
            _appLog.Enabled = false;
        }
    }

    partial void OnConnectionAlertsChanged(bool value)
    {
        if (_loading) return;
        _notifications.Save(value);
    }

    /// <summary>Непрозрачность окон в процентах: 100 — обычное окно, 0 — фона не видно совсем.</summary>
    [ObservableProperty] private double _windowOpacity = WindowOpacityStore.Default;

    /// <summary>Текущее значение ползунка подписью — «92%».</summary>
    public string WindowOpacityText => $"{(int)Math.Round(WindowOpacity)}%";

    partial void OnWindowOpacityChanged(double value)
    {
        OnPropertyChanged(nameof(WindowOpacityText));
        if (_loading) return;
        // Применяется сразу, пока тянут ползунок: иначе выбирать прозрачность вслепую.
        _transparency.Set((int)Math.Round(value));
    }

    // Единственный источник истины — AutoConnectStore: чекбокс и радиокнопка «сжимаются»
    // в один AutoConnectMode. Выключенный чекбокс — всегда Off, независимо от радиокнопки;
    // включённый — Fastest либо LastUsed (последний выбор радиокнопки, по умолчанию LastUsed).
    private void PersistAutoConnect()
    {
        if (_loading) return;
        var mode = !AutoConnectEnabled
            ? AutoConnectMode.Off
            : (_lastRadioWasFastest ? AutoConnectMode.Fastest : AutoConnectMode.LastUsed);
        _autoConnect.Save(mode);
    }

    /// <summary>Задача авто-проверки обновления — для ожидания в тестах.</summary>
    public Task UpdateCheckTask { get; }

    /// <summary>Текущая (пере)загрузка конфигурации — чтобы её можно было дождаться в тестах.</summary>
    public Task LoadTask { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    public string Id => "settings";

    /// <inheritdoc/>
    public bool LoadFailed => LoadError is not null;

    /// <inheritdoc/>
    public Task ReloadIfFailedAsync() => LoadFailed ? LoadTask = LoadAsync() : Task.CompletedTask;

    /// <summary>
    /// Перечитать конфиг заново, чем бы ни кончилась прошлая загрузка. Настройки CLI меняются и
    /// снаружи приложения (`adguardvpn-cli config set-...`), а окно настроек живёт до конца
    /// сессии — без этого форма показывает значения, прочитанные один раз при старте.
    /// </summary>
    public Task RefreshAsync() => LoadTask = LoadAsync();

    private async Task LoadAsync()
    {
        IsLoading = true;
        _loadErrorValue = UiText.None;
        LoadError = null;
        try
        {
            var cfg = await _config.GetAsync();
            // Продолжение после await может оказаться на потоке пула (реальный CliRunner ждёт
            // внешний процесс). Apply правит привязанные к UI свойства, поэтому выполняем его
            // строго на UI-потоке — иначе Avalonia роняет cross-thread исключение и форма молча
            // остаётся с дефолтами (headless-тесты этого не ловят: там продолжение всегда на UI-потоке).
            await UiThread.RunAsync(() => Apply(cfg));
        }
        catch (Exception ex)
        {
            // Сбой чтения конфига — состояние всей вкладки (вместо формы: текст + «Обновить»),
            // поэтому не в общий Error: тот остаётся под ошибки отдельных действий (применить DNS и т.п.).
            await UiThread.RunAsync(() =>
            {
                var error = UiText.From(ex);
                _loadErrorValue = error;
                LoadError = error.Text;
            });
        }
        finally
        {
            await UiThread.RunAsync(() => IsLoading = false);
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        try
        {
            var s = await _updates.CheckAsync();
            if (s.IsLatest) return;
            await UiThread.RunAsync(() =>
            {
                SetUpdateMessage(string.IsNullOrEmpty(s.LatestVersion)
                    ? UiText.Key(LocKeys.Settings_UpdateAvailable)
                    : UiText.Key(LocKeys.Settings_UpdateAvailableFormat, s.LatestVersion));
                IsUpdateAvailable = true;
            });
        }
        catch { /* проверка обновления не критична — молчим */ }
    }

    private void Apply(VpnConfig c)
    {
        _last = c;
        _loading = true;
        try
        {
            IsSocksMode = c.Mode == VpnMode.Socks;
            SocksPort = c.SocksPort.ToString();
            SocksHost = c.SocksHost ?? "";
            SocksUsername = c.SocksUsername ?? "";
            // Дефолтный апстрим CLI показывает фразой «Default (provided by AdGuard VPN)» —
            // в поле ввода ей делать нечего, там должно быть пусто.
            DnsUpstream = c.DnsIsDefault ? "" : c.DnsUpstream;
            ChangeSystemDns = c.ChangeSystemDns;
            PostQuantum = c.PostQuantum;
            ShowNotifications = c.ShowNotifications;
            DebugLogging = c.DebugLogging;
            CrashReporting = c.CrashReporting;
            Telemetry = c.SendAnonymizedUsageData;
            ShowHints = c.ShowHints;
            InterfaceOverride = c.OutboundInterfaceOverride ?? "";
            SelectedProtocol = c.Protocol.ToString().ToLowerInvariant();
            SelectedChannel = c.UpdateChannel.ToString().ToLowerInvariant();
            SelectedRouting = c.TunnelRoutingMode.ToString().ToLowerInvariant();
            ExclusionsTcpEarlyAck = c.ExclusionsTcpEarlyAck;
            ExclusionsPreresolve = c.ExclusionsPreresolve;
            ExclusionsPreresolveMaxQueries = c.ExclusionsPreresolveMaxQueries.ToString(CultureInfo.InvariantCulture);
            ExclusionsScannablePorts = c.ExclusionsScannablePorts ?? "";
            TunDeviceName = c.TunDeviceName ?? "";
            TunDeviceNameUseExisting = c.TunDeviceNameUseExisting;
        }
        finally { _loading = false; }
    }

    partial void OnIsSocksModeChanged(bool value) =>
        AutoApply(() => _config.SetModeAsync(value ? VpnMode.Socks : VpnMode.Tun));

    partial void OnChangeSystemDnsChanged(bool value) =>
        AutoApply(() => _config.SetChangeSystemDnsAsync(value));

    partial void OnPostQuantumChanged(bool value) =>
        AutoApply(() => _config.SetPostQuantumAsync(value));

    partial void OnShowNotificationsChanged(bool value) =>
        AutoApply(() => _config.SetShowNotificationsAsync(value));

    partial void OnDebugLoggingChanged(bool value) =>
        AutoApply(() => _config.SetDebugLoggingAsync(value));

    partial void OnCrashReportingChanged(bool value) =>
        AutoApply(() => _config.SetCrashReportingAsync(value));

    partial void OnTelemetryChanged(bool value) =>
        AutoApply(() => _config.SetTelemetryAsync(value));

    partial void OnShowHintsChanged(bool value) =>
        AutoApply(() => _config.SetShowHintsAsync(value));

    partial void OnExclusionsTcpEarlyAckChanged(bool value) =>
        AutoApply(() => _config.SetExclusionsTcpEarlyAckAsync(value),
            () => ExclusionsTcpEarlyAck = _last.ExclusionsTcpEarlyAck);

    partial void OnExclusionsPreresolveChanged(bool value) =>
        AutoApply(() => _config.SetExclusionsPreresolveAsync(value),
            () => ExclusionsPreresolve = _last.ExclusionsPreresolve);

    partial void OnTunDeviceNameUseExistingChanged(bool value) =>
        AutoApply(() => _config.SetTunDeviceNameUseExistingAsync(value),
            () => TunDeviceNameUseExisting = _last.TunDeviceNameUseExisting);

    partial void OnSelectedProtocolChanged(string value) =>
        AutoApply(() => _config.SetProtocolAsync(ParseProtocol(value)));

    partial void OnSelectedChannelChanged(string value) =>
        AutoApply(() => _config.SetUpdateChannelAsync(ParseChannel(value)));

    partial void OnSelectedRoutingChanged(string value)
    {
        OnPropertyChanged(nameof(IsRouteScriptAvailable));
        AutoApply(() => _config.SetTunRoutingModeAsync(ParseRouting(value)));
    }

    /// <summary>Route-скрипт имеет смысл только при routing = script.</summary>
    public bool IsRouteScriptAvailable => SelectedRouting == "script";

    [RelayCommand]
    private Task CreateRouteScript() =>
        RunAsyncText(() => _config.CreateRouteScriptAsync());

    private void AutoApply(Func<Task<VpnConfig>> action)
    {
        if (_loading) return;
        _ = RunAsync(action);
    }

    private void AutoApply(Func<Task<VpnConfig>> action, Action restore)
    {
        if (_loading) return;
        _ = RunAsync(action, restore);
    }

    [RelayCommand]
    private Task ApplySocksPort() =>
        int.TryParse(SocksPort, out var p) && p is > 0 and <= 65535
            ? RunAsync(() => _config.SetSocksPortAsync(p))
            : Fail(LocKeys.Settings_ErrorInvalidPort);

    [RelayCommand]
    private Task ApplySocksHost() =>
        string.IsNullOrWhiteSpace(SocksHost)
            ? Fail(LocKeys.Settings_ErrorEmptyHost)
            : RunAsync(() => _config.SetSocksHostAsync(SocksHost.Trim()));

    [RelayCommand]
    private Task ApplySocksAuth() =>
        RunAsync(async () =>
        {
            var saved = await _config.SetSocksUsernameAsync(SocksUsername.Trim());
            // Пустое поле пароля — «меняем только логин», а не «сбросить пароль»: после
            // успешного применения поле очищается, и повторное «Применить» (поправить
            // опечатку в логине) иначе отправило бы в CLI пустой пароль. Сброс
            // аутентификации делает отдельная команда ClearSocksAuth.
            if (SocksPassword.Length > 0)
            {
                saved = await _config.SetSocksPasswordAsync(SocksPassword);
                // Убираем пароль из формы: он уже применён, и незачем держать его на
                // экране и в скриншотах. Гарантией затирания памяти это не является —
                // прежний экземпляр string живёт до сборки мусора (и в undo-стеке TextBox).
                SocksPassword = "";
            }
            return saved;
        });

    [RelayCommand]
    private Task ClearSocksAuth() => RunAsync(() => _config.ClearSocksAuthAsync());

    // Пустое поле — не ошибка, а осознанный сброс: CLI принимает литерал «default»
    // и возвращает разрешение имён на серверы AdGuard.
    [RelayCommand]
    private Task ApplyDns() =>
        string.IsNullOrWhiteSpace(DnsUpstream)
            ? RunAsync(() => _config.ResetDnsAsync())
            : RunAsync(() => _config.SetDnsAsync(DnsUpstream.Trim()));

    // Пресет DNS — известный публичный upstream одним кликом. Показываем его в поле
    // (чтобы было видно применённое) и шлём тем же путём, что и ручной ввод.
    [RelayCommand]
    private Task SelectDnsPreset(string upstream)
    {
        DnsUpstream = upstream;
        return RunAsync(() => _config.SetDnsAsync(upstream));
    }

    // Пустое поле — осознанное отключение override; CLI принимает пустой аргумент.
    [RelayCommand]
    private Task ApplyInterfaceOverride() =>
        RunAsync(() => _config.SetBoundIfOverrideAsync(InterfaceOverride.Trim()));

    /// <summary>Повторная загрузка конфига (кнопка «Обновить» в блоке ошибки).</summary>
    // Именно LoadAsync, а не RunAsync(GetAsync): только он снимает LoadError и возвращает
    // вкладку из состояния сбоя обратно к форме.
    [RelayCommand]
    private Task Reload() => RefreshAsync();

    [RelayCommand]
    private async Task ExportLogs()
    {
        var folder = await _pickFolder();
        if (string.IsNullOrWhiteSpace(folder)) return;   // отмена диалога
        if (IsBusy) return;
        IsBusy = true; ClearError(); SetStatus(UiText.None);
        try
        {
            var path = await _logs.ExportAsync(folder);
            SetStatus(UiText.Key(LocKeys.Settings_LogsExportedFormat, path));
        }
        catch (Exception ex) { SetError(ex); }
        finally { IsBusy = false; }
    }

    // Кнопка «Обновить сейчас» в баннере. Запускает `update -y`, по исходу прячет баннер и
    // показывает статус. Вывод CLI при ошибке — как есть (английский, не переводим).
    [RelayCommand]
    private async Task InstallUpdate()
    {
        if (_updater is null || IsBusy) return;
        IsBusy = true; ClearError(); SetStatus(UiText.None);
        try
        {
            var r = await _updater.UpdateAsync();
            switch (r.Outcome)
            {
                case UpdateOutcome.Updated:
                    IsUpdateAvailable = false;
                    SetStatus(UiText.Key(LocKeys.Settings_UpdateDone));
                    break;
                case UpdateOutcome.AlreadyLatest:
                    IsUpdateAvailable = false;
                    SetStatus(UiText.Key(LocKeys.Settings_UpdateUpToDate));
                    break;
                default:
                    SetError(UiText.Of(AppError.Cli(
                        string.IsNullOrWhiteSpace(r.Output) ? "update failed" : r.Output)));
                    break;
            }
        }
        catch (Exception ex) { SetError(ex); }
        finally { IsBusy = false; }
    }

    private async Task RunAsync(Func<Task<VpnConfig>> action, Action? restore = null)
    {
        if (IsBusy) return;
        IsBusy = true;
        ClearError();
        SetStatus(UiText.None);
        try
        {
            Apply(await action());
            SetStatus(UiText.Key(LocKeys.Common_Saved));
        }
        catch (Exception ex)
        {
            SetError(ex);
            if (restore is not null) RestoreWithoutApplying(restore);
        }
        finally { IsBusy = false; }
    }

    // Возвращает тумблер к значению из последнего прочитанного конфига: CLI отверг команду.
    // _loading гасит AutoApply, иначе возврат снова отправил бы команду.
    private void RestoreWithoutApplying(Action restore)
    {
        _loading = true;
        try { restore(); }
        finally { _loading = false; }
    }

    // Как RunAsync, но действие возвращает текст (create-route-script конфиг не меняет).
    private async Task RunAsyncText(Func<Task<string>> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        ClearError();
        SetStatus(UiText.None);
        try
        {
            var text = await action();
            // Вывод create-route-script — текст самого CLI, переводить нечего.
            SetStatus(string.IsNullOrWhiteSpace(text)
                ? UiText.Key(LocKeys.Common_Saved)
                : UiText.Of(AppError.Cli(text)));
        }
        catch (Exception ex) { SetError(ex); }
        finally { IsBusy = false; }
    }

    private void SetStatus(UiText value)
    {
        _statusValue = value;
        StatusText = value.Text;
    }

    private void SetUpdateMessage(UiText value)
    {
        _updateValue = value;
        UpdateMessage = value.Text ?? "";
    }

    /// <summary>Пересобирает статус, плашку обновления и сообщение о сбое после смены языка.</summary>
    private void RefreshTexts()
    {
        StatusText = _statusValue.Text;
        UpdateMessage = _updateValue.Text ?? "";
        LoadError = _loadErrorValue.Text;
    }

    private Task Fail(string messageKey)
    {
        SetError(messageKey);
        SetStatus(UiText.None);
        return Task.CompletedTask;
    }

    // NumberStyles.None не принимает ни знака, ни пробелов.
    [RelayCommand]
    private Task ApplyPreresolveMaxQueries() =>
        int.TryParse(ExclusionsPreresolveMaxQueries.Trim(), NumberStyles.None,
                CultureInfo.InvariantCulture, out var n) && n <= 65535
            ? RunAsync(() => _config.SetExclusionsPreresolveMaxQueriesAsync(n))
            : Fail(LocKeys.Settings_ErrorInvalidCount);

    [RelayCommand]
    private Task ApplyScannablePorts() =>
        TryNormalizePorts(ExclusionsScannablePorts, out var ports)
            ? RunAsync(() => _config.SetExclusionsScannablePortsAsync(ports))
            : Fail(LocKeys.Settings_ErrorInvalidPorts);

    // Пустое имя — не ошибка, а сброс.
    [RelayCommand]
    private Task ApplyTunDeviceName()
    {
        var name = TunDeviceName.Trim();
        if (name.Length == 0) return RunAsync(() => _config.SetTunDeviceNameAsync(""));
        return IsValidTunName(name)
            ? RunAsync(() => _config.SetTunDeviceNameAsync(name))
            : Fail(LocKeys.Settings_ErrorInvalidTunName);
    }

    // Пустое поле — тоже верное значение: оно сбрасывает порты в CLI.
    private static bool TryNormalizePorts(string? text, out string ports)
    {
        ports = "";
        if (string.IsNullOrWhiteSpace(text)) return true;
        var items = new List<string>();
        foreach (var raw in text.Split(','))
        {
            var item = raw.Trim();
            if (!TryPort(item, out var port))
            {
                var range = item.Split('-');
                if (range.Length != 2
                    || !TryPort(range[0], out var first)
                    || !TryPort(range[1], out var last)
                    || last < first)
                    return false;
                items.Add($"{first}-{last}");
            }
            else
            {
                items.Add(port.ToString(CultureInfo.InvariantCulture));
            }
        }
        ports = string.Join(',', items);
        return true;
    }

    private static bool TryPort(string text, out int port) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port)
        && port is >= 1 and <= 65535;

    private static bool IsValidTunName(string name) =>
        name.Length is >= 1 and <= 15
        && char.IsAsciiLetterOrDigit(name[0])
        && name != "."
        && name != ".."
        && name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_');

    private static VpnProtocol ParseProtocol(string v) => v switch
    {
        "http2" => VpnProtocol.Http2,
        "quic" => VpnProtocol.Quic,
        _ => VpnProtocol.Auto,
    };

    private static UpdateChannel ParseChannel(string v) => v switch
    {
        "beta" => UpdateChannel.Beta,
        "nightly" => UpdateChannel.Nightly,
        _ => UpdateChannel.Release,
    };

    private static TunnelRoutingMode ParseRouting(string v) => v switch
    {
        "script" => TunnelRoutingMode.Script,
        "none" => TunnelRoutingMode.None,
        _ => TunnelRoutingMode.Auto,
    };
}
