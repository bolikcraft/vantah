using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Vantah.App.Localization;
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
/// Карточки «TUN-интерфейс» и «Распознавание сайтов для исключений» в отрисованном окне.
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

    private static Window Show(ConfigViewModel vm)
    {
        var window = new Window { Content = new ConfigView { DataContext = vm }, Width = 600, Height = 900 };
        window.Show();
        return window;
    }

    // Поле, к которому относится кнопка «Применить» с этим именем.
    private static TextBox FieldOf(Window window, string buttonName) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == buttonName)
            .FindLogicalAncestorOfType<Grid>()!.Children.OfType<TextBox>().Single();

    // Подпись тумблера: у части тумблеров страницы это строка, у части — TextBlock с переносом.
    private static string? ToggleLabel(ToggleSwitch toggle) =>
        toggle.OnContent switch { TextBlock block => block.Text, { } other => other.ToString(), null => null };

    [AvaloniaFact]
    public async Task Both_cards_are_rendered_with_their_controls()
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

        var labels = window.GetVisualDescendants().OfType<ToggleSwitch>().Select(ToggleLabel).ToList();
        var loc = Localizer.Instance;
        Assert.Contains(loc[LocKeys.Settings_ExclusionsTcpEarlyAck], labels);
        Assert.Contains(loc[LocKeys.Settings_ExclusionsPreresolve], labels);
        Assert.Contains(loc[LocKeys.Settings_TunUseExisting], labels);

        var headers = window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("header")).Select(t => t.Text).ToList();
        Assert.Contains(loc[LocKeys.Settings_TunInterfaceSection], headers);
        Assert.Contains(loc[LocKeys.Settings_ExclusionsDetectionSection], headers);
    }
}
