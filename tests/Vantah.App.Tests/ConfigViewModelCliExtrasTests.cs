using Avalonia.Headless.XUnit;
using Vantah.App.Localization;
using Vantah.App.Tests.Fakes;
using Vantah.App.ViewModels;
using Vantah.Core.Autostart;
using Vantah.Core.Errors;
using Vantah.Core.Models;
using Vantah.Core.Settings;
using Vantah.Core.State;
using Vantah.Core.Vpn;

/// <summary>
/// Шесть настроек CLI на вкладке «Настройки»: загрузка, тумблеры, поля и их проверки.
/// </summary>
public class ConfigViewModelCliExtrasTests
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

    [AvaloniaFact]
    public async Task Loading_fills_the_six_controls_without_writing_them_back()
    {
        var svc = new FakeConfigService(new VpnConfig
        {
            ExclusionsTcpEarlyAck = true,
            ExclusionsPreresolve = false,
            ExclusionsPreresolveMaxQueries = 0,
            ExclusionsScannablePorts = "443,80",
            TunDeviceName = "tun9",
            TunDeviceNameUseExisting = true,
        });
        var vm = MakeVm(svc);
        await vm.LoadTask;

        Assert.True(vm.ExclusionsTcpEarlyAck);
        Assert.False(vm.ExclusionsPreresolve);
        Assert.Equal("0", vm.ExclusionsPreresolveMaxQueries);
        Assert.Equal("443,80", vm.ExclusionsScannablePorts);
        Assert.Equal("tun9", vm.TunDeviceName);
        Assert.True(vm.TunDeviceNameUseExisting);
        Assert.Equal(["get"], svc.Calls);
    }

    [AvaloniaFact]
    public void Toggles_apply_to_the_cli()
    {
        var svc = new FakeConfigService();
        var vm = MakeVm(svc);

        vm.ExclusionsTcpEarlyAck = true;
        vm.ExclusionsPreresolve = false;
        vm.TunDeviceNameUseExisting = true;

        Assert.Contains("set-exclusions-tcp-early-ack:True", svc.Calls);
        Assert.Contains("set-exclusions-preresolve:False", svc.Calls);
        Assert.Contains("set-tun-device-name-use-existing:True", svc.Calls);
    }

    [AvaloniaFact]
    public async Task Valid_fields_apply_to_the_cli()
    {
        var svc = new FakeConfigService();
        var vm = MakeVm(svc);

        vm.ExclusionsPreresolveMaxQueries = "120";
        await vm.ApplyPreresolveMaxQueriesCommand.ExecuteAsync(null);
        vm.ExclusionsScannablePorts = " 443, 080 ,8000-8080 ";
        await vm.ApplyScannablePortsCommand.ExecuteAsync(null);
        vm.TunDeviceName = "tun_1-a.b";
        await vm.ApplyTunDeviceNameCommand.ExecuteAsync(null);

        Assert.Contains("set-exclusions-preresolve-max-queries:120", svc.Calls);
        // Пробелы по краям элементов и ведущие нули убраны.
        Assert.Contains("set-exclusions-scannable-ports:443,80,8000-8080", svc.Calls);
        Assert.Contains("set-tun-device-name:tun_1-a.b", svc.Calls);
        Assert.Null(vm.Error);
    }

    [AvaloniaFact]
    public async Task Empty_ports_and_name_reset_them_in_the_cli()
    {
        var svc = new FakeConfigService();
        var vm = MakeVm(svc);

        vm.ExclusionsScannablePorts = "";
        await vm.ApplyScannablePortsCommand.ExecuteAsync(null);
        vm.TunDeviceName = "  ";
        await vm.ApplyTunDeviceNameCommand.ExecuteAsync(null);

        Assert.Equal("set-exclusions-scannable-ports:", svc.Calls.Single(c => c.StartsWith("set-exclusions-scannable-ports:")));
        Assert.Equal("set-tun-device-name:", svc.Calls.Single(c => c.StartsWith("set-tun-device-name:")));
        Assert.Null(vm.Error);
    }

    [AvaloniaFact]
    public async Task Boundary_values_are_accepted()
    {
        var svc = new FakeConfigService();
        var vm = MakeVm(svc);

        vm.ExclusionsPreresolveMaxQueries = "0";
        await vm.ApplyPreresolveMaxQueriesCommand.ExecuteAsync(null);
        vm.ExclusionsPreresolveMaxQueries = "65535";
        await vm.ApplyPreresolveMaxQueriesCommand.ExecuteAsync(null);
        vm.ExclusionsScannablePorts = "1,65535";
        await vm.ApplyScannablePortsCommand.ExecuteAsync(null);
        // 15 символов — предел для имени интерфейса.
        vm.TunDeviceName = "abcdefghijklmno";
        await vm.ApplyTunDeviceNameCommand.ExecuteAsync(null);

        Assert.Contains("set-exclusions-preresolve-max-queries:0", svc.Calls);
        Assert.Contains("set-exclusions-preresolve-max-queries:65535", svc.Calls);
        Assert.Contains("set-exclusions-scannable-ports:1,65535", svc.Calls);
        Assert.Contains("set-tun-device-name:abcdefghijklmno", svc.Calls);
        Assert.Null(vm.Error);
    }

    [AvaloniaTheory]
    [InlineData("70000")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("")]
    public async Task Invalid_count_shows_an_error_and_sends_nothing(string input)
    {
        var svc = new FakeConfigService();
        var vm = MakeVm(svc);

        vm.ExclusionsPreresolveMaxQueries = input;
        await vm.ApplyPreresolveMaxQueriesCommand.ExecuteAsync(null);

        Assert.DoesNotContain(svc.Calls, c => c.StartsWith("set-exclusions-preresolve-max-queries"));
        Assert.Equal(Localizer.Instance[LocKeys.Settings_ErrorInvalidCount], vm.Error);
    }

    [AvaloniaTheory]
    [InlineData("not-ports")]
    [InlineData("443,,80")]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("8080-8000")]
    [InlineData("443,")]
    public async Task Invalid_ports_show_an_error_and_sends_nothing(string input)
    {
        var svc = new FakeConfigService();
        var vm = MakeVm(svc);

        vm.ExclusionsScannablePorts = input;
        await vm.ApplyScannablePortsCommand.ExecuteAsync(null);

        Assert.DoesNotContain(svc.Calls, c => c.StartsWith("set-exclusions-scannable-ports"));
        Assert.Equal(Localizer.Instance[LocKeys.Settings_ErrorInvalidPorts], vm.Error);
    }

    [AvaloniaTheory]
    [InlineData("bad name")]
    [InlineData("tun/0")]
    // 16 символов — за пределом.
    [InlineData("abcdefghijklmnop")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("-tun")]
    public async Task Invalid_tun_name_shows_an_error_and_sends_nothing(string input)
    {
        var svc = new FakeConfigService();
        var vm = MakeVm(svc);

        vm.TunDeviceName = input;
        await vm.ApplyTunDeviceNameCommand.ExecuteAsync(null);

        Assert.DoesNotContain(svc.Calls, c => c.StartsWith("set-tun-device-name:"));
        Assert.Equal(Localizer.Instance[LocKeys.Settings_ErrorInvalidTunName], vm.Error);
    }

    // CLI отверг команду: тумблер возвращается к значению из последнего прочитанного конфига.
    [AvaloniaFact]
    public async Task Toggles_return_to_the_cli_value_when_it_rejects_the_change()
    {
        var svc = new FakeConfigService { SetError = new ConfigCommandException(AppError.Cli("CLI rejected")) };
        var vm = MakeVm(svc);
        await vm.LoadTask;

        vm.ExclusionsTcpEarlyAck = true;
        vm.ExclusionsPreresolve = false;
        vm.TunDeviceNameUseExisting = true;

        Assert.False(vm.ExclusionsTcpEarlyAck);
        Assert.True(vm.ExclusionsPreresolve);
        Assert.False(vm.TunDeviceNameUseExisting);
        // Команда уходит один раз: возврат тумблера не отправляет её снова.
        Assert.Equal(1, svc.Calls.Count(c => c == "set-exclusions-tcp-early-ack:True"));
        Assert.Equal(1, svc.Calls.Count(c => c == "set-exclusions-preresolve:False"));
        Assert.Equal(1, svc.Calls.Count(c => c == "set-tun-device-name-use-existing:True"));
        Assert.NotNull(vm.Error);
    }
}
