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
using Vantah.Core.Update;
using Vantah.Core.Vpn;
using Xunit;

namespace Vantah.App.Tests;

public class AutoReconnectHoldUpdaterTests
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
    [Fact]
    public async Task Update_holds_auto_reconnect_exactly_while_it_runs()
    {
        var rig = Make(killSwitch: true);
        var inner = new GatedUpdater();
        var updater = new AutoReconnectHoldUpdater(inner, rig.Coordinator);
        await Lose(rig);

        var update = updater.UpdateAsync(TestContext.Current.CancellationToken);
        await inner.Entered.Task;
        await ForAMinute(rig);
        Assert.Empty(rig.Vpn.Connects);
        Assert.True(rig.Store.Current.KillSwitchReconnecting);   // приостановка флаг не снимает

        inner.Release.SetResult();
        await update;
        await Poll(rig);

        Assert.Single(rig.Vpn.Connects);
    }

    [Fact]
    public async Task Update_waits_for_an_attempt_in_flight()
    {
        var rig = Make(killSwitch: true);
        var inner = new GatedUpdater();
        var updater = new AutoReconnectHoldUpdater(inner, rig.Coordinator);
        await Lose(rig);
        rig.Vpn.ConnectGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Advance(rig, 5);

        var poll = Poll(rig);
        await rig.Vpn.ConnectEntered.Task;      // попытка подключения висит
        var update = updater.UpdateAsync(TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(inner.Entered.Task.IsCompleted);

        rig.Vpn.ConnectGate.SetResult();
        await poll;
        await inner.Entered.Task;
        inner.Release.SetResult();
        await update;
    }

    /// <summary>Дубль обновлялщика: обновление висит, пока тест его не отпустит.</summary>
    private sealed class GatedUpdater : ICliUpdater
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<UpdateResult> UpdateAsync(CancellationToken ct = default)
        {
            Entered.TrySetResult();
            await Release.Task;
            return new UpdateResult(UpdateOutcome.Updated, "");
        }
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
