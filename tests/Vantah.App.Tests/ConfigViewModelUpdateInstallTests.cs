using Avalonia.Headless.XUnit;
using Vantah.App.Tests.Fakes;
using Vantah.App.ViewModels;
using Vantah.Core.Localization;
using Vantah.Core.State;
using Vantah.Core.Update;
using Xunit;

/// <summary>
/// Тест ждёт работу вьюмодели, которая выполняется на UI-потоке. Экранный тест идёт на потоке
/// диспетчера, и работа выполняется сразу. Обычный [Fact] мог ждать её вечно: между тестами
/// диспетчер мог достаться фоновому потоку, который очередь не прокачивает.
/// </summary>
public class ConfigViewModelUpdateInstallTests
{
    private static ConfigViewModel Vm(FakeCliUpdater updater) =>
        new(new FakeConfigService(), new AppStateStore(),
            new LanguageStore(Path.Combine(Path.GetTempPath(), "vantah-tests", Guid.NewGuid().ToString("N"), "language")),
            new FakeUpdateChecker(new UpdateStatus(IsLatest: false, LatestVersion: "1.8.0")),
            new FakeLogExporter(), () => Task.FromResult<string?>(null),
            updater: updater);

    [AvaloniaFact]
    public async Task Successful_install_hides_banner_and_runs_updater()
    {
        var updater = new FakeCliUpdater(new UpdateResult(UpdateOutcome.Updated, "done"));
        var vm = Vm(updater);
        await vm.UpdateCheckTask;                 // проставит IsUpdateAvailable = true
        Assert.True(vm.IsUpdateAvailable);

        await vm.InstallUpdateCommand.ExecuteAsync(null);

        Assert.Equal(1, updater.Calls);
        Assert.False(vm.IsUpdateAvailable);       // баннер спрятан
    }

    [AvaloniaFact]
    public async Task Failed_install_keeps_the_banner_and_shows_cli_output()
    {
        var updater = new FakeCliUpdater(new UpdateResult(UpdateOutcome.Failed, "Unable to check for updates"));
        var vm = Vm(updater);
        await vm.UpdateCheckTask;

        await vm.InstallUpdateCommand.ExecuteAsync(null);

        Assert.Equal(1, updater.Calls);
        Assert.True(vm.IsUpdateAvailable);
        Assert.Contains("Unable to check for updates", vm.Error);
    }
}
