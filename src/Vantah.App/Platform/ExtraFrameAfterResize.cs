using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Vantah.App.Platform;

/// <summary>
/// После смены размера окна четыре раза с интервалом 60 мс переключает сдвиг контента
/// на 0,01 px и обратно. Нужны нативному Wayland. Первый кадр после уменьшения окна Avalonia
/// рисует в буфере прежнего размера, а новый размер передаёт композитору через
/// <c>wp_viewport.set_destination</c> без <c>set_source</c>. Композитор масштабирует весь буфер,
/// и окно остаётся сжатым, пока содержимое не изменится. Кадр после изменения содержимого выходит
/// в буфере нового размера и показывает окно правильно.
/// </summary>
internal static class ExtraFrameAfterResize
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(60);
    private const int Ticks = 4;

    public static void Enable(Window window)
    {
        var tick = 0;
        // Анимационные кадры для этого не годятся: после первого кадра рендер-цикл может не тикать.
        var timer = new DispatcherTimer { Interval = Interval };
        timer.Tick += (_, _) =>
        {
            tick++;
            if (window.Content is Visual content)
                content.RenderTransform = tick % 2 == 1 ? new TranslateTransform(0.01, 0) : null;
            if (tick >= Ticks) timer.Stop();
        };
        window.Resized += (_, _) =>
        {
            // Класс drawn-frame есть только у окна нативного Wayland.
            if (!window.Classes.Contains(WindowingBackendProbe.DrawnFrameClass)) return;
            // Серия начинается заново с каждым изменением размера: при перетаскивании края окно
            // уменьшается много раз, а лишние кадры нужны после последнего.
            tick = 0;
            timer.Stop();
            timer.Start();
        };
    }
}
