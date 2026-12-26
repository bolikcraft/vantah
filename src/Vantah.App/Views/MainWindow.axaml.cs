using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vantah.App.Localization;
using Vantah.App.Services;
using Vantah.App.ViewModels;

namespace Vantah.App.Views;

public partial class MainWindow : Window
{
    private readonly DialogHost _dialogs = new();

    public MainWindow()
    {
        InitializeComponent();
        WindowTransparency.Enable(this);
    }

    private MainWindowViewModel? Vm => DataContext as MainWindowViewModel;

    private void OnProcessesClick(object? sender, RoutedEventArgs e) =>
        Open("processes", LocKeys.Menu_Processes, vm => new ProcessesView { DataContext = vm.Processes });

    // Размер окна настроек. Ширина прежняя: при более узком окне колонка подписей сжимается,
    // и подписи полей переносятся на три строки. Высота подобрана по самой высокой странице
    // («Подключение» в SOCKS на русском) с учётом шапки 36 px, которую окно рисует само на
    // Wayland; проверяет No_page_scrolls_in_the_default_window.
    internal const double SettingsWidth = 820;
    internal const double SettingsHeight = 720;

    // Минимальная ширина держит колонку подписей, высота взята с запасом под одну группу.
    internal const double SettingsMinWidth = 760;
    internal const double SettingsMinHeight = 480;

    // Слева навигация по категориям, справа одна выбранная. Строки выбранной категории
    // должны помещаться в окне без прокрутки.
    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        // Окно закрывается прятанием и данные помнит с прошлого открытия, а конфиг CLI меняют и
        // снаружи приложения. Открытие — естественный момент перечитать его.
        _ = Vm?.Config.RefreshAsync();
        Open("settings", LocKeys.Menu_Settings, vm => new ConfigView { DataContext = vm.Config },
             width: SettingsWidth, height: SettingsHeight,
             minWidth: SettingsMinWidth, minHeight: SettingsMinHeight);
    }

    // Экран аккаунта — одна карточка и кнопка обновления: высоким окном ему быть незачем.
    private void OnLicenseClick(object? sender, RoutedEventArgs e) =>
        Open("license", LocKeys.Menu_License, vm => new LicenseView { DataContext = vm.License },
             width: 560, height: 320);

    // «О программе» — две строки версий, ссылка и правовая сноска: окно по умолчанию (560×720)
    // оставляло под ними полэкрана пустоты. Размер проверяет TranslatedTextFitsTests на всех языках.
    internal const double AboutWidth = 460;
    internal const double AboutHeight = 280;

    private void OnAboutClick(object? sender, RoutedEventArgs e) =>
        Open("about", LocKeys.Menu_About, vm => new AboutView { DataContext = vm.About },
             width: AboutWidth, height: AboutHeight);

    /// <summary>
    /// Открытие откладываем на следующий такт диспетчера: Avalonia поднимает Click ДО того, как
    /// закроет MenuFlyout, и окно, показанное прямо из обработчика, всплывает поверх ещё открытого
    /// попапа — а закрытие попапа следом возвращает фокус главному окну. Post показывает окно, когда
    /// меню уже свёрнуто. Тестом эта защита не покрыта: headless-ввод сам прокручивает диспетчер,
    /// поэтому снятие Post ничего там не меняет (см. MainWindowTests: клик через раскрытый флайаут).
    /// Вьюмодель берём из DataContext ровно один раз — в момент клика: фабрика контента выполняется
    /// позже и лениво (только при первом открытии окна), и читать DataContext оттуда нельзя.
    /// </summary>
    private void Open(string key, string titleKey, Func<MainWindowViewModel, Control> createContent,
                     double width = 560, double height = 720,
                     double minWidth = 0, double minHeight = 0)
    {
        if (Vm is not { } vm) return;

        // Заголовок — фабрикой: окно живёт до конца сессии и обязано пережить смену языка.
        // Многоточие в пункте меню обещает диалог; в заголовке самого окна оно лишнее.
        Dispatcher.UIThread.Post(() =>
            _dialogs.Open(
                key,
                () => Localizer.Instance[titleKey].TrimEnd('…'),
                () => createContent(vm),
                this,
                width,
                height,
                minWidth,
                minHeight));
    }
}
