// Vantah — только Linux, поэтому Unix-права доступны всегда (CA1416 предупреждает про Windows).
#pragma warning disable CA1416

using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace Vantah.Core.Startup;

/// <summary>Роль процесса относительно замка единственного экземпляра.</summary>
public enum InstanceRole
{
    /// <summary>Замок наш — работаем дальше как единственный экземпляр.</summary>
    Owner,

    /// <summary>Замок у живого экземпляра, окно показал он — этому процессу пора выйти.</summary>
    Duplicate,

    /// <summary>Замок недоступен, и ответить по сокету некому — работаем без защиты от дубля.</summary>
    Unguarded,

    /// <summary>
    /// Владелец замка жив, но за таймаут не ответил: его UI-поток занят, окно покажет он,
    /// этому процессу пора выйти.
    /// </summary>
    Unresponsive,
}

/// <summary>Чем закончился запрос вторым запуском уже запущенного владельца.</summary>
public enum SignalResult
{
    /// <summary>Владелец ответил, окно показано.</summary>
    Answered,

    /// <summary>Ответа за срок нет.</summary>
    Unanswered,

    /// <summary>До сокета не достучались.</summary>
    NotDelivered,
}

/// <summary>
/// Замок единственного экземпляра: блокировка файла плюс unix-сокет рядом с ним. Первый процесс
/// держит замок и слушает сокет, второй по этому же сокету просит показать окно и выходит.
///
/// Замок — именно блокировка открытого файла (flock), а не «файл существует»: ядро снимает её
/// само, когда процесс умирает, поэтому осиротевший после kill -9 файл запуск не блокирует.
/// Осиротевший сокет тоже не мешает — перед bind мы его удаляем.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string LockFileName = "instance.lock";
    private const string SocketFileName = "instance.sock";

    /// <summary>Сообщение второго экземпляра. Читается целиком, поэтому нужен и разделитель.</summary>
    private const string ActivateMessage = "show\n";

    /// <summary>Ответ владельца: окно показано.</summary>
    private const string AckMessage = "shown\n";

    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private const UnixFileMode PrivateDir =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>
    /// Срок ответа владельца на запрос второго запуска: соединение, показ окна и ответ должны
    /// уложиться в него.
    /// </summary>
    private static readonly TimeSpan ResponseTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Сколько ждём освобождения замка после завершения мёртвого держателя.</summary>
    private static readonly TimeSpan LockWaitTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Пауза между попытками достучаться до сокета и между попытками взять замок.
    /// </summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    private readonly FileStream _lockFile;
    private readonly string _socketPath;
    private readonly CancellationTokenSource _cts = new();

    private Socket? _listener;

    /// <summary>PID экземпляра, которого этот процесс завершил и чей замок занял.</summary>
    public int? ReplacedPid { get; private set; }

    private SingleInstance(FileStream lockFile, string socketPath)
    {
        _lockFile = lockFile;
        _socketPath = socketPath;
    }

    /// <summary>
    /// Разбирается, кто мы: владелец замка, лишний запуск или процесс без защиты.
    /// <list type="bullet">
    /// <item><see cref="InstanceRole.Owner"/> — замок свободен либо его отдал мёртвый держатель
    /// (тогда заполнен <see cref="ReplacedPid"/>).</item>
    /// <item><see cref="InstanceRole.Duplicate"/> — живой владелец показал окно, этому процессу
    /// пора выйти.</item>
    /// <item><see cref="InstanceRole.Unresponsive"/> — владелец за таймаут не ответил, этому
    /// процессу пора выйти.</item>
    /// <item><see cref="InstanceRole.Unguarded"/> — замок взять не вышло, а достучаться не до
    /// кого: каталог недоступен на запись, кривые права, кончилось место. Молча выйти в этом
    /// случае нельзя — пользователь щёлкнул по значку и не получил ровно ничего; видимое окно
    /// без защиты от дубля лучше тишины.</item>
    /// </list>
    /// </summary>
    /// <param name="instance">Замок — только у <see cref="InstanceRole.Owner"/>, иначе null.</param>
    public static InstanceRole Acquire(string directory, out SingleInstance? instance, TimeSpan? signalTimeout = null)
    {
        instance = TryAcquire(directory);
        if (instance is not null) return InstanceRole.Owner;

        var lockPath = Path.Combine(directory, LockFileName);
        // Держатель с мёртвым главным потоком окно не покажет: завершаем сразу, не ждём таймаут.
        var deadChecked = false;
        if (DeadHolder.Find(lockPath) is { } dead)
        {
            deadChecked = true;   // завершение бывает один раз за запуск
            instance = TakeOver(directory, dead);
            if (instance is not null) return InstanceRole.Owner;
        }

        var signal = TrySignal(directory, signalTimeout);
        if (signal == SignalResult.Answered) return InstanceRole.Duplicate;

        // Владелец мог выйти, пока мы стучались: сокет закрылся или соединение оборвалось.
        instance = TryAcquire(directory);
        if (instance is not null) return InstanceRole.Owner;

        // Владелец мог потерять главный поток, пока мы ждали ответа.
        if (!deadChecked && DeadHolder.Find(lockPath) is { } diedLater)
        {
            instance = TakeOver(directory, diedLater);
            if (instance is not null) return InstanceRole.Owner;
        }

        if (signal == SignalResult.NotDelivered)
        {
            // За время ожидания замок мог перейти к другому запуску: он ещё не открывал сокет,
            // когда мы стучались.
            signal = TrySignal(directory, signalTimeout ?? LockWaitTimeout);
            if (signal == SignalResult.NotDelivered)
            {
                instance = TryAcquire(directory);
                if (instance is not null) return InstanceRole.Owner;
            }
        }

        return signal switch
        {
            SignalResult.Answered => InstanceRole.Duplicate,
            SignalResult.Unanswered => InstanceRole.Unresponsive,
            _ => InstanceRole.Unguarded,
        };
    }

    /// <summary>
    /// Завершает мёртвого держателя и ждёт его замок. null — замок за срок не достался: его взял
    /// параллельный запуск.
    /// </summary>
    private static SingleInstance? TakeOver(string directory, int pid)
    {
        try
        {
            // Параллельный запуск мог уже завершить держателя — тогда GetProcessById бросает.
            Process.GetProcessById(pid).Kill();
        }
        catch (Exception) { /* завершить не вышло; ниже ждём замок всё равно */ }

        var deadline = DateTime.UtcNow + LockWaitTimeout;
        while (true)
        {
            var instance = TryAcquire(directory);
            if (instance is not null)
            {
                instance.ReplacedPid = pid;
                return instance;
            }
            if (DateTime.UtcNow >= deadline) return null;
            Thread.Sleep(RetryDelay);
        }
    }

    /// <summary>
    /// Пытается стать единственным экземпляром. null — замок занят живым процессом либо взять его
    /// не удалось вовсе; разбирает эти случаи <see cref="Acquire"/>.
    /// </summary>
    public static SingleInstance? TryAcquire(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory, PrivateDir);
            var path = Path.Combine(directory, LockFileName);
            // FileShare.None на Unix — это flock(LOCK_EX|LOCK_NB): занятый замок даёт IOException.
            var stream = new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.OpenOrCreate,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                UnixCreateMode = PrivateFile,
            });
            // Файл от прежней версии мог создаться с правами по umask — поджимаем.
            try { File.SetUnixFileMode(path, PrivateFile); } catch { /* не критично */ }

            // PID — для диагностики: по нему видно, кто держит замок.
            stream.SetLength(0);
            stream.Write(Encoding.UTF8.GetBytes(Environment.ProcessId.ToString()));
            stream.Flush();

            return new SingleInstance(stream, Path.Combine(directory, SocketFileName));
        }
        catch (IOException)
        {
            // Замок занят — это и есть «уже запущены». Прочие сбои (нет каталога, нет прав)
            // сюда тоже попадают: запускать второе окно из-за них хуже, чем один раз промолчать.
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Открывает сокет и ждёт на нём просьбы показать окно. Колбэк зовётся с потока пула —
    /// работу с UI вызывающий обязан сам перевести на UI-поток.
    /// </summary>
    /// <param name="onActivate">Возвращает задачу показа окна.</param>
    /// <param name="responseTimeout">
    /// Срок на чтение запроса и на ожидание показа окна: соединение закрывается, когда истёк.
    /// </param>
    public void StartListening(Func<Task> onActivate, TimeSpan? responseTimeout = null)
    {
        try
        {
            // Осиротевший файл сокета (после kill -9) занимает путь: bind поверх него не проходит.
            // Замок мы к этому моменту уже держим, значит живого слушателя за ним нет.
            File.Delete(_socketPath);

            var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(_socketPath));
            listener.Listen(4);
            try { File.SetUnixFileMode(_socketPath, PrivateFile); } catch { /* не критично */ }
            _listener = listener;
            _ = AcceptLoopAsync(listener, onActivate, responseTimeout ?? ResponseTimeout);
        }
        catch
        {
            // Замок остаётся у нас, но ответить по сокету нельзя: второй запуск не покажет окно
            // и пойдёт без защиты от дубля.
        }
    }

    /// <summary>
    /// Просит уже запущенный экземпляр показать окно. <see cref="SignalResult.NotDelivered"/> —
    /// достучаться не удалось (сокета нет, очередь соединений полна); <see
    /// cref="SignalResult.Unanswered"/> — ответа за срок нет. Что делать дальше, решает
    /// <see cref="Acquire"/>.
    /// </summary>
    public static SignalResult TrySignal(string directory, TimeSpan? timeout = null)
    {
        var path = Path.Combine(directory, SocketFileName);
        var endpoint = new UnixDomainSocketEndPoint(path);
        // Повторяем до таймаута: замок берётся раньше, чем открывается сокет, и второй запуск
        // может прийти ровно в этот зазор.
        var deadline = DateTime.UtcNow + (timeout ?? ResponseTimeout);
        while (true)
        {
            using var socket = TryConnect(endpoint);
            // Соединились — повтора нет: запрос мог дойти, второй запрос показал бы окно дважды.
            if (socket is not null) return AskToShow(socket, deadline);

            if (DateTime.UtcNow >= deadline) return SignalResult.NotDelivered;
            Thread.Sleep(RetryDelay);
        }
    }

    /// <summary>null — соединиться не удалось: сокет закрыт или его очередь полна.</summary>
    private static Socket? TryConnect(UnixDomainSocketEndPoint endpoint)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        // Синхронный Connect при полной очереди ждёт вечно, асинхронный сразу даёт ошибку.
        try
        {
            socket.ConnectAsync(endpoint).GetAwaiter().GetResult();
            return socket;
        }
        catch (SocketException)
        {
            socket.Dispose();
            return null;
        }
    }

    /// <summary>Отправляет запрос и ждёт ответ. Любой сбой после соединения — без ответа.</summary>
    private static SignalResult AskToShow(Socket socket, DateTime deadline)
    {
        try
        {
            socket.Send(Encoding.UTF8.GetBytes(ActivateMessage));
            return WaitAnswer(socket, deadline);
        }
        catch (SocketException)
        {
            return SignalResult.Unanswered;
        }
    }

    /// <summary>Читает ответ до конца срока. Закрытое соединение, обрыв и таймаут — без ответа.</summary>
    private static SignalResult WaitAnswer(Socket socket, DateTime deadline)
    {
        try
        {
            var buffer = new byte[AckMessage.Length];
            var received = 0;
            while (received < buffer.Length)
            {
                var left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero) return SignalResult.Unanswered;
                socket.ReceiveTimeout = (int)Math.Ceiling(left.TotalMilliseconds);
                var count = socket.Receive(buffer, received, buffer.Length - received, SocketFlags.None);
                if (count == 0) break;
                received += count;
            }

            return Encoding.UTF8.GetString(buffer, 0, received) == AckMessage
                ? SignalResult.Answered
                : SignalResult.Unanswered;
        }
        catch (SocketException)
        {
            return SignalResult.Unanswered;
        }
    }

    private async Task AcceptLoopAsync(Socket listener, Func<Task> onActivate, TimeSpan responseTimeout)
    {
        // Цикл только принимает: пока одна активация ждёт свой UI-поток, остальные тоже должны
        // дойти до своего колбэка.
        while (!_cts.IsCancellationRequested)
        {
            Socket client;
            try { client = await listener.AcceptAsync(_cts.Token).ConfigureAwait(false); }
            catch { return; }   // сокет закрыт или отменён — слушать больше нечего

            _ = ServeAsync(client, onActivate, responseTimeout);
        }
    }

    private async Task ServeAsync(
        Socket client, Func<Task> onActivate, TimeSpan responseTimeout)
    {
        using (client)
        {
            try
            {
                // Срок один на чтение и на ожидание показа: молчащий клиент не занимает соединение
                // навсегда, а зависшая активация не держит его.
                using var session = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                session.CancelAfter(responseTimeout);
                var buffer = new byte[ActivateMessage.Length];
                var count = await client.ReceiveAsync(buffer, SocketFlags.None, session.Token)
                    .ConfigureAwait(false);
                if (Encoding.UTF8.GetString(buffer, 0, count) != ActivateMessage) return;
                // Ответ только после показа окна: второй запуск судит по нему, сработало ли.
                await onActivate().WaitAsync(session.Token).ConfigureAwait(false);
                client.Send(Encoding.UTF8.GetBytes(AckMessage));
            }
            catch
            {
                // Обрыв соединения или таймаут — ответа не будет.
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener?.Dispose();
        try { File.Delete(_socketPath); } catch { /* уборка best-effort */ }
        // Файл замка НЕ удаляем: другой процесс мог уже открыть его и ждать блокировку, и
        // удаление подсунуло бы следующему запуску новый файл — замок стал бы двойным.
        _lockFile.Dispose();
        _cts.Dispose();
    }
}
