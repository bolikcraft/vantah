using Vantah.App.Services;
using Vantah.App.Tests.Fakes;
using Vantah.Core.Auth;
using Vantah.Core.Cli;
using Vantah.Core.Errors;
using Vantah.Core.History;
using Vantah.Core.Models;
using Vantah.Core.Notifications;
using Vantah.Core.State;
using Vantah.Core.Traffic;
using Vantah.Core.Vpn;
using Xunit;

namespace Vantah.App.Tests;

public class VpnCoordinatorAutoReconnectTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly VpnStatus Amsterdam = new(true, "AMSTERDAM", "TUN", "tun0");

    private sealed record Rig(VpnCoordinator Coordinator, AppStateStore Store, ScriptedReconnectVpnService Vpn,
        RecordingLinkObserver Link, FakeAppLog Log, FakeTimeProvider Time);

    private static Rig Make(bool killSwitch)
    {
        var dir = Path.Combine(Path.GetTempPath(), "vantah-tests", Guid.NewGuid().ToString("N"));
        var store = new AppStateStore();
        store.Set(s => s with { LoginState = LoginState.LoggedIn });   // иначе первый опрос ждёт зонд логина
        var history = new ConnectionHistoryTracker(
            new ConnectionHistoryStore(Path.Combine(dir, "connections-history")),
            new ActiveSessionStore(Path.Combine(dir, "connection-active")));
        var killStore = new KillSwitchStore(Path.Combine(dir, "killswitch"));
        killStore.Save(killSwitch);
        var log = new FakeAppLog();
        var time = new FakeTimeProvider { Now = T0 };
        var vpn = new ScriptedReconnectVpnService();
        var link = new RecordingLinkObserver();
        var coord = new VpnCoordinator(vpn, new TrafficMonitor(new FakeTrafficReader()), store, history,
            new IpVersionStore(Path.Combine(dir, "ip-version")), new FakeAuthService(),
            new LastLocationStore(Path.Combine(dir, "last-location")), killStore, log, link: link, time: time);
        return new Rig(coord, store, vpn, link, log, time);
    }

    private static Task Poll(Rig rig) => rig.Coordinator.PollOnceAsync(TestContext.Current.CancellationToken);

    private static void Advance(Rig rig, int seconds) => rig.Time.Now += TimeSpan.FromSeconds(seconds);

    private static async Task Lose(Rig rig)
    {
        rig.Vpn.Status = Amsterdam;
        await Poll(rig);
        rig.Vpn.Status = VpnStatus.Disconnected;
        await Poll(rig);
    }

    private static async Task ForAMinute(Rig rig)
    {
        for (var i = 0; i < 15; i++)
        {
            Advance(rig, 4);
            await Poll(rig);
        }
    }

    private static string[] KillSwitchLines(Rig rig) =>
        rig.Log.Lines.Where(l => l.StartsWith("kill switch:", StringComparison.Ordinal)).ToArray();

    [Fact]
    public async Task Daemon_stop_reconnects_to_the_last_location_after_five_seconds()
    {
        var rig = Make(true);
        await Lose(rig);

        Assert.True(rig.Store.Current.KillSwitchReconnecting);
        Advance(rig, 5);
        await Poll(rig);

        Assert.Equal([("AMSTERDAM", false, true)], rig.Vpn.Connects);
        Assert.DoesNotContain(LinkEvent.UserConnect, rig.Link.Events);
        Assert.Contains("kill switch: туннель остановился без команды пользователя, попытка 1: AMSTERDAM", rig.Log.Lines);
        Assert.Contains(rig.Log.Lines, l => l.StartsWith("state:", StringComparison.Ordinal) && l.EndsWith("(kill switch)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task First_attempt_does_not_run_before_five_seconds()
    {
        var rig = Make(true);
        await Lose(rig);
        Advance(rig, 4);
        await Poll(rig);

        Assert.Empty(rig.Vpn.Connects);
        Assert.True(rig.Store.Current.KillSwitchReconnecting);
    }

    [Fact]
    public async Task Disconnected_answer_right_after_an_attempt_starts_no_second_attempt()
    {
        var rig = Make(true);
        await Lose(rig);
        Advance(rig, 5);
        await Poll(rig);
        Assert.Single(rig.Vpn.Connects);
        Advance(rig, 1);
        await Poll(rig);
        Assert.Single(rig.Vpn.Connects);
        Advance(rig, 3);
        await Poll(rig);

        Assert.Single(rig.Vpn.Connects);
    }

    [Fact]
    public async Task Next_attempts_wait_5_15_30_and_60_seconds()
    {
        var rig = Make(true);
        await Lose(rig);
        int[] waits = [5, 5, 15, 30, 60];   // первое — от потери до попытки 1, остальные — паузы после попыток
        for (var i = 0; i < 5; i++)
        {
            Advance(rig, waits[i] - 1);
            await Poll(rig);
            Assert.Equal(i, rig.Vpn.Connects.Count);
            Advance(rig, 1);
            await Poll(rig);
            Assert.Equal(i + 1, rig.Vpn.Connects.Count);
        }
    }

    [Fact]
    public async Task Connected_state_resets_the_attempt_counter()
    {
        var rig = Make(true);
        await Lose(rig);
        Advance(rig, 5);
        await Poll(rig);
        Advance(rig, 15);
        await Poll(rig);
        rig.Vpn.Status = Amsterdam;
        await Poll(rig);
        rig.Vpn.Status = VpnStatus.Disconnected;
        await Poll(rig);
        Advance(rig, 5);
        await Poll(rig);

        Assert.Equal(3, rig.Vpn.Connects.Count);
        Assert.Equal(2, KillSwitchLines(rig).Count(l => l.Contains("попытка 1:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Flag_is_set_from_the_loss_until_connected()
    {
        var rig = Make(true);
        await Lose(rig);
        Assert.True(rig.Store.Current.KillSwitchReconnecting);
        Advance(rig, 5);
        await Poll(rig);
        Assert.True(rig.Store.Current.KillSwitchReconnecting);

        rig.Vpn.Status = Amsterdam;
        await Poll(rig);

        Assert.False(rig.Store.Current.KillSwitchReconnecting);
    }

    [Fact]
    public async Task Kill_switch_off_makes_no_attempts()
    {
        var rig = Make(false);
        await Lose(rig);
        await ForAMinute(rig);

        Assert.Empty(rig.Vpn.Connects);
        Assert.False(rig.Store.Current.KillSwitchReconnecting);
        Assert.Equal(["kill switch: туннель остановился, kill switch выключен или выполнен выход — не переподключаем"], KillSwitchLines(rig));
    }

    [Fact]
    public async Task Disconnect_between_the_loss_and_the_attempt_stops_reconnects()
    {
        var rig = Make(true);
        await Lose(rig);
        Advance(rig, 2);
        await rig.Coordinator.DisconnectAsync(TestContext.Current.CancellationToken);
        await ForAMinute(rig);

        Assert.Empty(rig.Vpn.Connects);
        Assert.False(rig.Store.Current.KillSwitchReconnecting);
    }

    [Fact]
    public async Task Logout_during_the_pause_stops_reconnects()
    {
        var rig = Make(true);
        await Lose(rig);
        Advance(rig, 5);
        await Poll(rig);
        rig.Store.Set(s => s with { LoginState = LoginState.LoggedOut });
        await ForAMinute(rig);

        Assert.Single(rig.Vpn.Connects);
        Assert.False(rig.Store.Current.KillSwitchReconnecting);
        Assert.Equal(1, KillSwitchLines(rig).Count(l => l.Contains("не переподключаем", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Logout_before_the_first_attempt_makes_no_attempts()
    {
        var rig = Make(true);
        await Lose(rig);
        rig.Store.Set(s => s with { LoginState = LoginState.LoggedOut });
        await ForAMinute(rig);

        Assert.Empty(rig.Vpn.Connects);
        Assert.False(rig.Store.Current.KillSwitchReconnecting);
        Assert.Equal(1, KillSwitchLines(rig).Count(l => l.Contains("не переподключаем", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Hold_defers_the_attempt_until_released()
    {
        var rig = Make(true);
        await Lose(rig);
        var hold = rig.Coordinator.HoldAutoReconnect();
        await ForAMinute(rig);
        Assert.Empty(rig.Vpn.Connects);
        Assert.True(rig.Store.Current.KillSwitchReconnecting);

        hold.Dispose();
        await Poll(rig);

        Assert.Single(rig.Vpn.Connects);
    }

    [Fact]
    public async Task Disposing_the_same_hold_twice_keeps_the_other_hold()
    {
        var rig = Make(true);
        await Lose(rig);
        var h1 = rig.Coordinator.HoldAutoReconnect();
        var h2 = rig.Coordinator.HoldAutoReconnect();
        h1.Dispose();
        h1.Dispose();
        await ForAMinute(rig);
        Assert.Empty(rig.Vpn.Connects);

        h2.Dispose();
        await Poll(rig);

        Assert.Single(rig.Vpn.Connects);
    }

    [Fact]
    public async Task Starting_answer_after_an_attempt_starts_no_new_one()
    {
        var rig = Make(true);
        await Lose(rig);
        Advance(rig, 5);
        await Poll(rig);
        rig.Vpn.Status = VpnStatus.Starting;
        await ForAMinute(rig);
        Assert.Single(rig.Vpn.Connects);
        rig.Vpn.Status = VpnStatus.Disconnected;
        await Poll(rig);

        Assert.Equal(2, rig.Vpn.Connects.Count);
    }

    [Fact]
    public async Task Silent_poll_starts_no_attempt()
    {
        var rig = Make(true);
        await Lose(rig);
        rig.Vpn.Fail = true;
        await ForAMinute(rig);

        Assert.Empty(rig.Vpn.Connects);
    }

    [Fact]
    public async Task Missing_cli_during_the_wait_clears_the_flag_and_resumes_later()
    {
        var rig = Make(true);
        await Lose(rig);
        rig.Vpn.Missing = true;
        await Poll(rig);
        Assert.Equal(ConnectionState.CliMissing, rig.Store.Current.Connection);
        Assert.False(rig.Store.Current.KillSwitchReconnecting);
        Assert.Empty(rig.Vpn.Connects);
        rig.Vpn.Missing = false;
        await Poll(rig);
        Assert.True(rig.Store.Current.KillSwitchReconnecting);
        Assert.Empty(rig.Vpn.Connects);
        Advance(rig, 5);
        await Poll(rig);

        Assert.Single(rig.Vpn.Connects);
    }

    [Fact]
    public async Task Disconnected_tunnel_never_seen_connected_is_left_alone()
    {
        var rig = Make(true);
        await ForAMinute(rig);

        Assert.Empty(rig.Vpn.Connects);
        Assert.False(rig.Store.Current.KillSwitchReconnecting);
        Assert.Empty(KillSwitchLines(rig));
    }

    [Fact]
    public async Task Kill_switch_lines_are_logged_once_per_event()
    {
        var rig = Make(true);
        await Lose(rig);
        Advance(rig, 5);
        await Poll(rig);
        Advance(rig, 2);
        await Poll(rig);
        Advance(rig, 2);
        await Poll(rig);

        Assert.Equal(1, KillSwitchLines(rig).Count(l => l.EndsWith("попытка 1: AMSTERDAM", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Failed_attempt_shows_the_error_and_the_next_one_waits_the_pause()
    {
        var rig = Make(true);
        await Lose(rig);
        rig.Vpn.ConnectFail = true;
        Advance(rig, 5);
        await Poll(rig);
        Assert.Equal(ConnectionState.Error, rig.Store.Current.Connection);
        Assert.NotNull(rig.Store.Current.Error);
        Assert.Single(rig.Vpn.Connects);
        Advance(rig, 4);
        await Poll(rig);
        Assert.Single(rig.Vpn.Connects);
        Advance(rig, 1);
        await Poll(rig);

        Assert.Equal(2, rig.Vpn.Connects.Count);
    }

    [Fact]
    public async Task Connect_button_result_clears_the_flag_and_starts_tracking()
    {
        // Выход из аккаунта останавливает переподключение: туннель отслеживается снова только
        // после подключённого ответа на команду пользователя.
        var rig = Make(true);
        await Lose(rig);
        rig.Store.Set(s => s with { LoginState = LoginState.LoggedOut });
        await Poll(rig);
        rig.Store.Set(s => s with { LoginState = LoginState.LoggedIn });

        rig.Vpn.ConnectResult = Amsterdam;
        await rig.Coordinator.ConnectAsync("AMSTERDAM", false, TestContext.Current.CancellationToken);
        Assert.Single(rig.Vpn.Connects);
        Assert.False(rig.Store.Current.KillSwitchReconnecting);

        rig.Vpn.Status = VpnStatus.Disconnected;
        await Poll(rig);
        Assert.True(rig.Store.Current.KillSwitchReconnecting);

        Advance(rig, 5);
        await Poll(rig);

        Assert.Equal(2, rig.Vpn.Connects.Count);
        Assert.Equal(("AMSTERDAM", false, true), rig.Vpn.Connects[1]);
    }

    [Fact]
    public async Task Connect_button_clears_the_flag_while_connect_does_not_connect()
    {
        var rig = Make(true);
        await Lose(rig);
        Assert.True(rig.Store.Current.KillSwitchReconnecting);

        await rig.Coordinator.ConnectAsync("AMSTERDAM", false, TestContext.Current.CancellationToken);

        Assert.False(rig.Store.Current.KillSwitchReconnecting);
    }

    /// <summary>Дубль VPN-сервиса: ответ status, сбой, пропажа CLI и ответ connect задаются тестом.</summary>
    private sealed class ScriptedReconnectVpnService : IVpnService
    {
        public VpnStatus Status { get; set; } = VpnStatus.Disconnected;
        public bool Fail { get; set; }
        public bool Missing { get; set; }
        public VpnStatus ConnectResult { get; set; } = VpnStatus.Disconnected;
        public bool ConnectFail { get; set; }
        public TaskCompletionSource? ConnectGate { get; set; }
        public TaskCompletionSource ConnectEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<(string? Location, bool Fastest, bool KillSwitch)> Connects { get; } = [];

        private void CheckMissing()
        {
            if (Missing)
                throw new CliMissingException(new AppError(AppErrorCode.CliMissing, "adguardvpn-cli"), new System.ComponentModel.Win32Exception(2));
        }

        public Task<VpnStatus> GetStatusAsync(CancellationToken ct = default)
        {
            CheckMissing();
            return Fail ? Task.FromException<VpnStatus>(new InvalidOperationException("CLI молчит")) : Task.FromResult(Status);
        }

        public async Task<VpnStatus> ConnectAsync(string? location, bool fastest,
            IpVersionPreference ipVersion = IpVersionPreference.Auto,
            bool killSwitch = false, CancellationToken ct = default)
        {
            CheckMissing();
            Connects.Add((location, fastest, killSwitch));
            if (ConnectFail) throw new InvalidOperationException("connect failed");
            if (ConnectGate is { } gate)
            {
                ConnectEntered.TrySetResult();
                await gate.Task;
            }
            return ConnectResult;
        }

        public Task<VpnStatus> DisconnectAsync(CancellationToken ct = default)
        {
            CheckMissing();
            return Task.FromResult(VpnStatus.Disconnected);
        }

        public Task<IReadOnlyList<Location>> GetLocationsAsync(int count = 300, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Location>>([]);

        public Task<License> GetLicenseAsync(CancellationToken ct = default) =>
            Task.FromResult(new Vantah.Core.Models.License("", "", 0, null));

        public Task<string?> GetCliVersionAsync(CancellationToken ct = default) =>
            Task.FromResult<string?>("test");
    }
}
