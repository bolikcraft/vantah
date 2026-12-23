using Vantah.App.Services;
using Vantah.App.Tests.Fakes;
using Vantah.App.Tests.Notifications;
using Vantah.Core.History;
using Vantah.Core.Models;
using Vantah.Core.State;
using Vantah.Core.Traffic;
using Vantah.Core.Vpn;
using Xunit;

namespace Vantah.App.Tests;

public class VpnCoordinatorCliWarningsTests
{
    private static readonly string[] Warnings = ["System DNS could not be configured."];

    [Fact]
    public async Task Poll_puts_the_warnings_of_the_answer_into_the_snapshot()
    {
        var (coord, store, vpn) = Make(new FakeLinkVpnService(new VpnStatus(true, "AMSTERDAM", "TUN", "tun0") { Warnings = Warnings }));

        await coord.PollOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Warnings, store.Current.CliWarnings);

        // Ответ без предупреждений очищает список.
        vpn.Status = VpnStatus.Disconnected;
        await coord.PollOnceAsync(TestContext.Current.CancellationToken);
        Assert.Empty(store.Current.CliWarnings);
    }

    [Fact]
    public async Task Starting_answer_carries_the_warnings()
    {
        var (coord, store, _) = Make(new FakeLinkVpnService(new VpnStatus(false, null, null, null)
            { Phase = VpnPhase.Starting, Warnings = Warnings }));

        await coord.PollOnceAsync(TestContext.Current.CancellationToken);

        Assert.Equal(Warnings, store.Current.CliWarnings);
    }

    [Fact]
    public async Task Disconnect_clears_the_warnings()
    {
        var (coord, store, _) = Make(new FakeLinkVpnService(new VpnStatus(true, "AMSTERDAM", "TUN", "tun0") { Warnings = Warnings }));
        await coord.PollOnceAsync(TestContext.Current.CancellationToken);

        await coord.DisconnectAsync(TestContext.Current.CancellationToken);

        Assert.Empty(store.Current.CliWarnings);
    }

    [Fact]
    public async Task Missing_cli_clears_the_warnings()
    {
        var vpn = new FakeLinkVpnService(new VpnStatus(true, "AMSTERDAM", "TUN", "tun0") { Warnings = Warnings });
        var (coord, store, _) = Make(vpn);
        await coord.PollOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Warnings, store.Current.CliWarnings);

        // Следующий опрос не находит CLI.
        vpn.Missing = true;
        await coord.PollOnceAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ConnectionState.CliMissing, store.Current.Connection);
        Assert.Empty(store.Current.CliWarnings);
    }

    private static (VpnCoordinator Coordinator, AppStateStore Store, FakeLinkVpnService Vpn) Make(IVpnService vpn)
    {
        var dir = Path.Combine(Path.GetTempPath(), "vantah-tests", Guid.NewGuid().ToString("N"));
        var link = new RecordingLinkObserver();
        var store = new AppStateStore();
        var history = new ConnectionHistoryTracker(
            new ConnectionHistoryStore(Path.Combine(dir, "connections-history")),
            new ActiveSessionStore(Path.Combine(dir, "connection-active")));
        var coord = new VpnCoordinator(
            vpn, new TrafficMonitor(new FakeTrafficReader()), store, history,
            new IpVersionStore(Path.Combine(dir, "ip-version")), new FakeAuthService(),
            new LastLocationStore(Path.Combine(dir, "last-location")), link: link);
        return (coord, store, (FakeLinkVpnService)vpn);
    }
}
