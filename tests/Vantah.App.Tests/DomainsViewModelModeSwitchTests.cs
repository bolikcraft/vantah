using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Vantah.App.ViewModels;
using Vantah.Core.Exclusions;
using Vantah.Core.Models;
using Vantah.Core.State;

/// <summary>
/// Переключение режима исключений: вкладка показывает список нового режима таким,
/// каким его отдал CLI, а при сбое команды режим не «залипает» на переключателях.
/// </summary>
public class DomainsViewModelModeSwitchTests
{
    // Отдаёт список текущего режима; переключение меняет режим, как это делает CLI.
    private sealed class SwitchingExclusions(SiteExclusionMode start) : IExclusionsService
    {
        private SiteExclusionMode _mode = start;
        public List<SiteExclusionMode> SwitchedTo { get; } = new();
        public Exception? SwitchThrows { get; set; }

        public async Task<ExclusionsSnapshot> GetAsync(CancellationToken ct = default)
        {
            await Task.Yield();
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
}
