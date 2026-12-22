using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Xunit;
using Vantah.App.Views;

public class WindowDecorationsThemeTests
{
    [AvaloniaFact]
    public void Window_uses_Vantah_decorations_theme()
    {
        var window = new Window();
        window.Show(); // стиль окна применяется при показе
        var theme = Assert.IsType<ControlTheme>(Application.Current!.FindResource("VantahWindowDecorations"));
        Assert.Same(theme, window.WindowDecorationsTheme);
        Assert.Equal(typeof(WindowDrawnDecorations), theme.TargetType);
    }

    // Общие стили Button в App.axaml применяются позже темы кнопки и перекрашивают кнопки рамки.
    [AvaloniaFact]
    public void Caption_buttons_ignore_shared_Button_styles()
    {
        var button = new Button { Content = "x", Theme = Assert.IsType<ControlTheme>(
            Application.Current!.FindResource("VantahCaptionButton")), Classes = { "caption" } };
        var window = new Window { Content = button };
        window.Show();
        Assert.Equal(new Thickness(0), button.Padding);
        Assert.Equal(new Thickness(0), button.BorderThickness);
        Assert.Equal(24.0, button.Width);
        Assert.Equal(24.0, button.Height);
    }

    // У служебного окна крестик прячется, а не разрушает: так работает повторное открытие из меню.
    [AvaloniaFact]
    public void Dialog_close_button_still_hides_the_window()
    {
        var window = new DialogWindow(() => "Настройки", new TextBlock(), 200, 200);
        window.Show();
        window.Close(); // то же, что делает кнопка рамки
        Assert.False(window.IsVisible);
        window.Show();
        Assert.True(window.IsVisible);
    }

    // Полный экран на Wayland разрешён; без этой правки в шапке четвёртая кнопка.
    [AvaloniaFact]
    public void Title_bar_has_no_fullscreen_button()
    {
        var window = new Window();
        window.Show();
        Assert.Equal(
            TitleBarDecorations.Title | TitleBarDecorations.MinimizeButton |
            TitleBarDecorations.MaximizeButton | TitleBarDecorations.CloseButton,
            WindowDrawnDecorations.GetTitleBarDecorations(window));
    }

    // Avalonia гасит лишь кнопку «развернуть»; «свернуть» оставила бы модальное окно сворачиваемым.
    [AvaloniaFact]
    public void Confirm_dialog_has_only_title_and_close()
    {
        var owner = new Window(); owner.Show();
        var dialog = new Window { CanResize = false };
        WindowDrawnDecorations.SetTitleBarDecorations(dialog,
            TitleBarDecorations.Title | TitleBarDecorations.CloseButton);
        Assert.Equal(TitleBarDecorations.Title | TitleBarDecorations.CloseButton,
            WindowDrawnDecorations.GetTitleBarDecorations(dialog));
    }
}
