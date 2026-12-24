using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Vantah.App.Platform;
using Xunit;

/// <summary>
/// После смены размера окна нативный Wayland должен получить от приложения ещё кадры с реальным
/// изменением: первый кадр после уменьшения окна композитор показывает сжатым (проверено живым
/// прогоном). Здесь проверяем сам запрос: контент сдвигается на 0,01 px и возвращается на место.
/// </summary>
public class ExtraFrameAfterResizeTests
{
    private static Window Shown(bool drawnFrame)
    {
        var window = new Window { Width = 200, Height = 200, Content = new Border() };
        ExtraFrameAfterResize.Enable(window);
        window.Show();
        // Класс drawn-frame окно получает при открытии (как MainWindow в App).
        if (drawnFrame) WindowingBackendProbe.MarkDrawnFrame(window);
        WaitForSeries();
        return window;
    }

    // Серия идёт по настоящему времени: таймер UI-потока, четыре такта по 60 мс. Таймеры
    // срабатывают только в цикле диспетчера, RunJobs их не продвигает.
    private static void WaitForSeries()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        Dispatcher.UIThread.MainLoop(stop.Token);
    }

    private static List<ITransform?> TrackTransform(Window window)
    {
        var content = Assert.IsType<Border>(window.Content);
        var changes = new List<ITransform?>();
        content.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.RenderTransformProperty) changes.Add(content.RenderTransform);
        };
        return changes;
    }

    [AvaloniaFact]
    public void After_resize_the_content_is_shifted_twice_and_put_back()
    {
        var window = Shown(drawnFrame: true);
        var changes = TrackTransform(window);

        window.Width = 300;
        WaitForSeries();

        // Два сдвига и два возврата: каждое переключение даёт свой кадр.
        Assert.Equal(4, changes.Count);
        Assert.IsType<TranslateTransform>(changes[0]);
        Assert.Null(changes[1]);
        Assert.IsType<TranslateTransform>(changes[2]);
        Assert.Null(changes[3]);
    }

    // На X11 класса drawn-frame у окна нет — там лишние кадры не нужны.
    [AvaloniaFact]
    public void Window_without_drawn_frame_is_not_redrawn()
    {
        var window = Shown(drawnFrame: false);
        var changes = TrackTransform(window);

        window.Width = 300;
        WaitForSeries();

        Assert.Empty(changes);
    }
}
