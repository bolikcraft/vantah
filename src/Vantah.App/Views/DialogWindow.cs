using System;
using Avalonia.Controls;
using Vantah.App.Platform;
using Vantah.App.Localization;
using Vantah.App.Services;

namespace Vantah.App.Views;

/// <summary>
/// Служебное окно: заголовок и слот контента. Закрытие крестиком не разрушает окно, а прячет —
/// контент (вью со своей вьюмоделью) остаётся подключённым и не теряет состояние.
/// </summary>
public sealed class DialogWindow : Window
{
    /// <param name="title">
    /// Фабрика заголовка, а не готовая строка: язык интерфейса переключают внутри одного из этих
    /// самых окон («Настройки»), поэтому заголовок обязан переехать на новый язык сразу, а не
    /// дожидаться закрытия и переоткрытия.
    /// </param>
    public DialogWindow(Func<string> title, Control content, double width = 560, double height = 720,
                        double minWidth = 0, double minHeight = 0)
    {
        Title = title();
        Content = content;
        // Тонкая рамка по краю контента (стиль Window.dialog в App.axaml): без неё служебное окно
        // сливается с главным — фон у них общий, а рамку окна тёмная тема почти не показывает.
        Classes.Add("dialog");
        Opened += (_, _) => WindowingBackendProbe.MarkDrawnFrame(this);
        ExtraFrameAfterResize.Enable(this);
        WindowTransparency.Enable(this);
        Width = width;
        Height = height;
        // Ноль — без минимума.
        MinWidth = minWidth;
        MinHeight = minHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // Отписки нет намеренно: окон конечное число (по одному на пункт меню), закрытие их не
        // разрушает, и живут они ровно столько же, сколько синглтон Localizer, — течь нечему.
        Localizer.Instance.LanguageChanged += (_, _) => Title = title();

        // Только закрытие пользователем прячет окно. Завершение сеанса
        // (ApplicationShutdown/OSShutdown) обязано закрыть его по-настоящему: Avalonia участвует
        // в X11-сессии (XSMP), и вето на закрытие менеджер сеанса понимает как отмену выключения.
        Closing += (_, e) =>
        {
            if (e.CloseReason != WindowCloseReason.WindowClosing) return;
            e.Cancel = true;
            Hide();
        };
    }
}
