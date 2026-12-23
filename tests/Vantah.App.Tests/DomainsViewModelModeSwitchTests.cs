using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vantah.App.ViewModels;
using Vantah.App.Views;
using Vantah.Core.Cli;
using Vantah.Core.Errors;
using Vantah.Core.Exclusions;
using Vantah.Core.Models;
using Vantah.Core.State;

/// <summary>
/// Переключение режима исключений: вкладка показывает список нового режима таким,
/// каким его отдал CLI, при сбое команды режим не «залипает» на переключателях,
/// а после смены режима прежний список не остаётся на экране.
/// </summary>
public class DomainsViewModelModeSwitchTests
{
    // Отдаёт список текущего режима; переключение меняет режим, как это делает CLI.
    private sealed class SwitchingExclusions(SiteExclusionMode start) : IExclusionsService
    {
        private SiteExclusionMode _mode = start;
        private int _loads;
        public List<SiteExclusionMode> SwitchedTo { get; } = new();
        public Exception? SwitchThrows { get; set; }
        public int? FailLoadNumber { get; set; }   // какой по счёту запрос списка падает

        public async Task<ExclusionsSnapshot> GetAsync(CancellationToken ct = default)
        {
            await Task.Yield();
            if (Interlocked.Increment(ref _loads) == FailLoadNumber)
                throw new CliTimeoutException(new AppError(AppErrorCode.Timeout,
                    "adguardvpn-cli site-exclusions show"));
            string[] domains = _mode == SiteExclusionMode.Selective ? ["bank.example"] : ["a.com"];
            return new ExclusionsSnapshot(_mode, domains);
        }

        public Task AddAsync(string domain, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveAsync(string domain, CancellationToken ct = default) => Task.CompletedTask;

        public Task SetModeAsync(SiteExclusionMode to, CancellationToken ct = default)
        {
            if (SwitchThrows is not null) return Task.FromException(SwitchThrows);
            SwitchedTo.Add(to);
            _mode = to;
            return Task.CompletedTask;
        }
    }

    // Переключение запускается из обработчика свойства и не возвращает Task — ждём по IsBusy.
    private static async Task SettleAsync(DomainsViewModel vm)
    {
        for (var i = 0; i < 50 && vm.IsBusy; i++) { Dispatcher.UIThread.RunJobs(); await Task.Yield(); }
        Assert.False(vm.IsBusy);
    }

    private static async Task<DomainsViewModel> LoadedVmAsync(IExclusionsService service)
    {
        var vm = new DomainsViewModel(service, new ExclusionsStore(), new AppStateStore());
        await vm.LoadTask;
        return vm;
    }

    private static Control Named(Window window, string name) =>
        window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);

    [AvaloniaFact]
    public async Task Switch_shows_the_list_of_the_new_mode_from_cli()
    {
        var service = new SwitchingExclusions(SiteExclusionMode.General);
        var vm = await LoadedVmAsync(service);
        Assert.Equal(["a.com"], vm.Items.Select(i => i.Domain));

        vm.IsSelective = true;
        await SettleAsync(vm);

        Assert.Equal([SiteExclusionMode.Selective], service.SwitchedTo);
        Assert.True(vm.IsSelective);
        Assert.False(vm.IsGeneral);
        Assert.Equal(["bank.example"], vm.Items.Select(i => i.Domain));
    }

    [AvaloniaFact]
    public async Task Failed_switch_returns_the_switches_to_the_previous_mode()
    {
        var service = new SwitchingExclusions(SiteExclusionMode.General)
        {
            SwitchThrows = new InvalidOperationException("CLI недоступен"),
        };
        var vm = await LoadedVmAsync(service);

        vm.IsSelective = true;
        await SettleAsync(vm);

        Assert.True(vm.IsGeneral);
        Assert.False(vm.IsSelective);
        Assert.Equal("CLI недоступен", vm.Error);
        Assert.Equal(["a.com"], vm.Items.Select(i => i.Domain));
    }

    // Команда mode прошла, а перечитать список не удалось: CLI уже в новом режиме,
    // прежний список к нему не относится.
    [AvaloniaFact]
    public async Task Failed_reload_after_a_switch_shows_the_load_error_instead_of_the_old_list()
    {
        var service = new SwitchingExclusions(SiteExclusionMode.General) { FailLoadNumber = 2 };
        var vm = new DomainsViewModel(service, new ExclusionsStore(), new AppStateStore());
        var window = new Window
        {
            Content = new DomainsView { DataContext = vm }, Width = 600, Height = 600,
        };
        window.Show();
        await vm.LoadTask;
        Dispatcher.UIThread.RunJobs();

        vm.IsSelective = true;
        await SettleAsync(vm);
        window.UpdateLayout();

        Assert.True(vm.IsSelective);
        Assert.False(vm.IsGeneral);
        Assert.NotNull(vm.LoadError);
        Assert.False(Named(window, "DomainsContent").IsEffectivelyVisible);
        Assert.True(Named(window, "DomainsLoadError").IsEffectivelyVisible);

        vm.ReloadCommand.Execute(null);
        await vm.LoadTask;
        window.UpdateLayout();

        Assert.Null(vm.LoadError);
        Assert.True(Named(window, "DomainsContent").IsEffectivelyVisible);
        Assert.Equal(["bank.example"], vm.Items.Select(i => i.Domain));
    }

    [AvaloniaFact]
    public async Task App_state_keeps_the_new_mode_when_the_reload_after_a_switch_fails()
    {
        var appState = new AppStateStore();
        var service = new SwitchingExclusions(SiteExclusionMode.General) { FailLoadNumber = 2 };
        var vm = new DomainsViewModel(service, new ExclusionsStore(), appState);
        await vm.LoadTask;

        vm.IsSelective = true;
        await SettleAsync(vm);

        // Проверка ниже имеет смысл, только если перечитка действительно упала.
        Assert.True(vm.LoadFailed);
        Assert.Equal(SiteExclusionMode.Selective, appState.Current.ExclusionsMode);
    }
}
