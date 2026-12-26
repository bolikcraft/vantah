using Avalonia.Headless.XUnit;
using Vantah.App.Tests.Fakes;
using Vantah.App.ViewModels;
using Vantah.Core.Localization;
using Vantah.Core.State;
using Xunit;

namespace Vantah.App.Tests;

/// <summary>
/// Выбранная категория окна «Настройки»: видима ровно одна страница, индекс навигации
/// и категория — одно и то же состояние.
/// </summary>
public class ConfigViewModelCategoriesTests
{
    private static ConfigViewModel Vm() =>
        new(new FakeConfigService(), new AppStateStore(),
            new LanguageStore(Path.Combine(Path.GetTempPath(), "vantah-tests",
                Guid.NewGuid().ToString("N"), "language")),
            new FakeUpdateChecker(), new FakeLogExporter(), () => Task.FromResult<string?>(null));

    private static readonly string[] Pages =
    [
        nameof(ConfigViewModel.ShowGeneral), nameof(ConfigViewModel.ShowConnection),
        nameof(ConfigViewModel.ShowTunnel), nameof(ConfigViewModel.ShowStartup),
        nameof(ConfigViewModel.ShowPrivacy),
    ];

    [AvaloniaFact]
    public void General_is_selected_by_default()
    {
        var vm = Vm();

        Assert.Equal(SettingsCategory.General, vm.SelectedCategory);
        Assert.Equal(0, vm.CategoryIndex);
        Assert.True(vm.ShowGeneral);
    }

    [AvaloniaTheory]
    [InlineData(SettingsCategory.General, 0)]
    [InlineData(SettingsCategory.Connection, 1)]
    [InlineData(SettingsCategory.Tunnel, 2)]
    [InlineData(SettingsCategory.Startup, 3)]
    [InlineData(SettingsCategory.Privacy, 4)]
    public void Exactly_one_page_is_shown_for_each_category(SettingsCategory category, int index)
    {
        var vm = Vm();

        vm.CategoryIndex = index;

        Assert.Equal(category, vm.SelectedCategory);
        Assert.Equal(index, vm.CategoryIndex);
        Assert.Equal(category == SettingsCategory.General, vm.ShowGeneral);
        Assert.Equal(category == SettingsCategory.Connection, vm.ShowConnection);
        Assert.Equal(category == SettingsCategory.Tunnel, vm.ShowTunnel);
        Assert.Equal(category == SettingsCategory.Startup, vm.ShowStartup);
        Assert.Equal(category == SettingsCategory.Privacy, vm.ShowPrivacy);
    }

    [AvaloniaFact]
    public void Selecting_a_category_updates_its_index()
    {
        var vm = Vm();

        vm.SelectedCategory = SettingsCategory.Privacy;

        Assert.Equal(4, vm.CategoryIndex);
        Assert.True(vm.ShowPrivacy);
    }

    // Индекс вне перечня не должен прятать все панели разом.
    [AvaloniaTheory]
    [InlineData(-1)]
    [InlineData(5)]
    public void Index_outside_the_list_keeps_the_category(int index)
    {
        var vm = Vm();
        vm.SelectedCategory = SettingsCategory.Tunnel;

        vm.CategoryIndex = index;

        Assert.Equal(SettingsCategory.Tunnel, vm.SelectedCategory);
        Assert.True(vm.ShowTunnel);
    }

    // Навигация связана по индексу, а панели — по свойствам Show…: оба обязаны узнать о смене.
    [AvaloniaFact]
    public void Category_change_notifies_the_index_and_every_page()
    {
        var vm = Vm();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.SelectedCategory = SettingsCategory.Tunnel;

        Assert.Contains(nameof(ConfigViewModel.CategoryIndex), raised);
        foreach (var page in Pages) Assert.Contains(page, raised);
    }
}
