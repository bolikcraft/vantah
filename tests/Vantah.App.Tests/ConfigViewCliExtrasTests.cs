using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Vantah.App.Localization;
using Vantah.App.Tests;
using Vantah.App.Tests.Fakes;
using Vantah.App.ViewModels;
using Vantah.App.Views;
using Vantah.Core.Autostart;
using Vantah.Core.Models;
using Vantah.Core.Settings;
using Vantah.Core.State;
using Vantah.Core.Vpn;
using Xunit;

/// <summary>
/// Страница «Туннель» в отрисованном окне.
/// </summary>
public class ConfigViewCliExtrasTests
{
    private static ConfigViewModel MakeVm(FakeConfigService svc)
    {
        var root = Path.Combine(Path.GetTempPath(), "vantah-tests", Guid.NewGuid().ToString("N"));
        return new ConfigViewModel(
            svc,
            new AppStateStore(),
            new Vantah.Core.Localization.LanguageStore(Path.Combine(root, "language")),
            new FakeUpdateChecker(),
            new FakeLogExporter(),
            () => Task.FromResult<string?>(null),
            new AutoConnectStore(Path.Combine(root, "autoconnect")),
            new AutostartService(Path.Combine(root, "autostart"), "vantah", "vantah"));
    }

    private static Window Show(ConfigViewModel vm) => ConfigViewRig.Show(vm);

    // Поле, к которому относится кнопка «Применить» с этим именем.
    private static TextBox FieldOf(Window window, string buttonName) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == buttonName)
            .FindLogicalAncestorOfType<Grid>()!.Children.OfType<TextBox>().Single();

    [AvaloniaFact]
    public async Task Tunnel_page_renders_its_controls()
    {
        var svc = new FakeConfigService(new VpnConfig
        {
            ExclusionsScannablePorts = "443,80",
            ExclusionsPreresolveMaxQueries = 120,
            TunDeviceName = "tun9",
        });
        var vm = MakeVm(svc);
        var window = Show(vm);
        await vm.LoadTask;

        Assert.Equal("443,80", FieldOf(window, "ApplyScannablePortsButton").Text);
        Assert.Equal("120", FieldOf(window, "ApplyPreresolveMaxQueriesButton").Text);
        Assert.Equal("tun9", FieldOf(window, "ApplyTunDeviceNameButton").Text);

        var loc = Localizer.Instance;
        Assert.NotNull(ConfigViewRig.Toggle(window, loc[LocKeys.Settings_ExclusionsTcpEarlyAck]));
        Assert.NotNull(ConfigViewRig.Toggle(window, loc[LocKeys.Settings_ExclusionsPreresolve]));
        Assert.NotNull(ConfigViewRig.Toggle(window, loc[LocKeys.Settings_TunUseExisting]));

        var headers = window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("header")).Select(t => t.Text).ToList();
        Assert.Contains(loc[LocKeys.Settings_ExclusionsDetectionSection], headers);
    }
}
