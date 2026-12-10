using System.Diagnostics;

namespace Vantah.Core.Tests.Startup;

/// <summary>
/// Двойник экземпляра, потерявшего главный поток: проект Vantah.DeadHolder. Держит замок
/// единственного экземпляра, его главный поток уже вышел, рабочий поток оставляет процесс живым.
/// </summary>
internal sealed class DeadHolderProcess : IDisposable
{
    private readonly Process _process;

    public int Pid { get; }

    public DeadHolderProcess(string lockPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
        var start = new ProcessStartInfo(
            Path.Combine(AppContext.BaseDirectory, "Vantah.DeadHolder"))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
        };
        start.ArgumentList.Add(lockPath);
        _process = Process.Start(start)!;
        Pid = _process.Id;
        // «ready» печатается после того, как замок взят. Главный поток выходит сразу за этим.
        _process.StandardOutput.ReadLine();

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (MainThreadState(Pid) != "Z" && DateTime.UtcNow < deadline) Thread.Sleep(10);
        if (MainThreadState(Pid) != "Z")
        {
            var state = MainThreadState(Pid);
            Dispose();
            throw new TimeoutException(
                $"двойник {Pid} за 5 секунд не потерял главный поток, состояние «{state}»");
        }
    }

    public bool WaitForExit(TimeSpan timeout) => _process.WaitForExit(timeout);

    public void Dispose()
    {
        try
        {
            if (!_process.HasExited) _process.Kill();
            _process.WaitForExit(2000);
        }
        catch (InvalidOperationException) { /* процесс уже ушёл */ }
        _process.Dispose();
    }

    // Состояние главного потока — первый символ после «)»: comm может содержать пробелы и скобки.
    internal static string MainThreadState(int pid)
    {
        var stat = File.ReadAllText($"/proc/{pid}/stat");
        return stat[(stat.LastIndexOf(')') + 2)..].Split(' ')[0];
    }
}
