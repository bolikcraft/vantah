// Двойник экземпляра Vantah, потерявшего главный поток. Держит замок единственного экземпляра,
// печатает «ready» и заканчивает главный поток. Рабочий поток оставляет процесс живым.
// Аргумент — путь к файлу замка.
using System.Runtime.InteropServices;
using System.Text;

var hold = new FileStream(args[0], FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
hold.Write(Encoding.UTF8.GetBytes(Environment.ProcessId.ToString()));
hold.Flush();
new Thread(() => Thread.Sleep(Timeout.Infinite)) { Name = "keepalive" }.Start();
Console.Out.WriteLine($"ready {Environment.ProcessId}");
Console.Out.Flush();
Libc.pthread_exit(IntPtr.Zero);

internal static partial class Libc
{
    [LibraryImport("libc")]
    internal static partial void pthread_exit(IntPtr value);
}
