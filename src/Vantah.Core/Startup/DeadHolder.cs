using System.Runtime.InteropServices;
using System.Text;

namespace Vantah.Core.Startup;

/// <summary>
/// Ищет держатель замка единственного экземпляра, у которого вышел главный поток: такой
/// экземпляр не отвечает второму запуску и сам уже не оживает.
/// </summary>
internal static partial class DeadHolder
{
    // Флаг O_RDONLY.
    private const int ReadOnly = 0;

    private const int PidBufferSize = 32;

    /// <summary>
    /// PID держателя, у которого вышел главный поток; null — PID не читается, процесса нет
    /// или поток жив.
    /// </summary>
    internal static int? Find(string lockPath)
    {
        // Читаем через libc: держатель открыл файл с FileShare.None, а управляемый FileStream
        // берёт разделяемый flock и падает с IOException.
        var fd = open(lockPath, ReadOnly);
        if (fd < 0) return null;

        var buffer = new byte[PidBufferSize];
        int count;
        unsafe
        {
            fixed (byte* pointer = buffer)
            {
                count = (int)read(fd, pointer, (nuint)buffer.Length);
            }
            close(fd);
        }
        if (count <= 0) return null;

        if (!int.TryParse(Encoding.UTF8.GetString(buffer, 0, count), out var pid)) return null;
        return HasDeadMainThread(pid) ? pid : null;
    }

    /// <summary>Состояние главного потока — первый символ после «)»: comm может содержать скобки.</summary>
    private static bool HasDeadMainThread(int pid)
    {
        try
        {
            var stat = File.ReadAllText($"/proc/{pid}/stat");
            var afterComm = stat[(stat.LastIndexOf(')') + 2)..];
            return afterComm.Length > 0 && afterComm[0] == 'Z';
        }
        catch
        {
            // Процесс уже ушёл или /proc недоступен.
            return false;
        }
    }

    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int open(string path, int flags);

    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial nint read(int fd, byte* buffer, nuint count);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int close(int fd);
}
