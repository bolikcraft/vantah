using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Vantah.App.Services;
using Vantah.App.Tests.Fakes;
using Vantah.App.ViewModels;
using Vantah.App.Views;
using Vantah.Core.History;
using Vantah.Core.Logs;
using Vantah.Core.State;
using Vantah.Core.Traffic;
using Vantah.Core.Vpn;

namespace Vantah.App.Tests;

internal static class StatusViewTestRig
{
    internal static (StatusViewModel Vm, AppStateStore Store) MakeStatusVm()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vantah-tests", Guid.NewGuid().ToString("N"));
        var store = new AppStateStore();
        var traffic = new TrafficMonitor(new FakeTrafficReader());
        var ipStore = new IpVersionStore(Path.Combine(dir, "ip-version"));
        var history = new ConnectionHistoryTracker(
            new ConnectionHistoryStore(Path.Combine(dir, "connections-history")),
            new ActiveSessionStore(Path.Combine(dir, "connection-active")));
        var coord = new VpnCoordinator(new FakeVpnService(), traffic, store, history, ipStore, new FakeAuthService());
        var logReader = new VpnLogReader(Path.Combine(dir, "vpn.log"));
        var vm = new StatusViewModel(coord, store, logReader, new HistoryViewModel(coord, store), ipStore);
        return (vm, store);
    }

    internal static Window Show(StatusViewModel vm)
    {
        var window = new Window { Content = new StatusView { DataContext = vm }, Width = 800, Height = 800 };
        window.Show();
        return window;
    }

    internal static void Render(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
