// Vantah — только Linux, поэтому Unix-права доступны всегда (CA1416 предупреждает про Windows).
#pragma warning disable CA1416

using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Vantah.Core.Startup;
using Xunit;

namespace Vantah.Core.Tests.Startup;

public class SingleInstanceTests
{
    private const UnixFileMode Private600 = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    // Путь unix-сокета ограничен 108 байтами, поэтому каталог короткий — не под GetTempPath()/guid.
    private static string TempDir() =>
        Path.Combine("/tmp", "vantah-si", Guid.NewGuid().ToString("N")[..8]);

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(300);

    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Задача, которая не выполняется никогда: так выглядит показ окна на остановленном UI-потоке.
    /// </summary>
    private static Task Never() => new TaskCompletionSource().Task;

    private static Socket Connect(string dir)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Connect(new UnixDomainSocketEndPoint(Path.Combine(dir, "instance.sock")));
        return socket;
    }

    /// <summary>
    /// Принимает продолжения и не выполняет их: очередь потока никто не разбирает.
    /// </summary>
    private sealed class UnpumpedContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    [Fact]
    public void First_instance_takes_the_lock_and_the_second_does_not()
    {
        var dir = TempDir();
        using var first = SingleInstance.TryAcquire(dir);

        Assert.NotNull(first);
        Assert.Null(SingleInstance.TryAcquire(dir));
    }

    [Fact]
    public void The_lock_is_released_on_dispose()
    {
        var dir = TempDir();
        SingleInstance.TryAcquire(dir)!.Dispose();

        using var second = SingleInstance.TryAcquire(dir);

        Assert.NotNull(second);
    }

    [Fact]
    public void Lock_file_is_private()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);

        Assert.Equal(Private600, File.GetUnixFileMode(Path.Combine(dir, "instance.lock")));
    }

    /// <summary>
    /// kill -9 оставляет и файл замка, и файл сокета. Блокировку ядро снимает само, а сокет
    /// надо удалить перед bind — иначе следующий запуск остался бы без связи навсегда.
    /// </summary>
    [Fact]
    public void Orphaned_lock_and_socket_files_do_not_block_the_next_start()
    {
        var dir = TempDir();
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "instance.lock"), "999999");
        File.WriteAllText(Path.Combine(dir, "instance.sock"), "мусор от упавшего процесса");

        using var instance = SingleInstance.TryAcquire(dir);
        Assert.NotNull(instance);

        var activated = new ManualResetEventSlim();
        instance!.StartListening(() => { activated.Set(); return Task.CompletedTask; });

        Assert.Equal(SignalResult.Answered, SingleInstance.TrySignal(dir, Short));
        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_signal_reaches_the_running_instance()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);
        var activated = new ManualResetEventSlim();
        instance!.StartListening(() => { activated.Set(); return Task.CompletedTask; });

        Assert.Equal(SignalResult.Answered, SingleInstance.TrySignal(dir, Short));

        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Repeated_signals_are_all_delivered()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);
        var count = 0;
        var second = new ManualResetEventSlim();
        instance!.StartListening(() => { if (Interlocked.Increment(ref count) == 2) second.Set(); return Task.CompletedTask; });

        Assert.Equal(SignalResult.Answered, SingleInstance.TrySignal(dir, Short));
        Assert.Equal(SignalResult.Answered, SingleInstance.TrySignal(dir, Short));

        Assert.True(second.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_signal_without_a_listener_fails_instead_of_hanging()
    {
        Assert.Equal(SignalResult.NotDelivered, SingleInstance.TrySignal(TempDir(), Short));
    }

    [Fact]
    public void Acquire_reports_the_owner_of_a_free_lock()
    {
        Assert.Equal(InstanceRole.Owner, SingleInstance.Acquire(TempDir(), out var instance, Short));

        using (instance) Assert.NotNull(instance);
    }

    [Fact]
    public void Acquire_reports_a_duplicate_when_the_running_instance_answers()
    {
        var dir = TempDir();
        using var first = SingleInstance.TryAcquire(dir);
        var activated = new ManualResetEventSlim();
        first!.StartListening(() => { activated.Set(); return Task.CompletedTask; });

        var role = SingleInstance.Acquire(dir, out var second, Short);

        Assert.Equal(InstanceRole.Duplicate, role);
        Assert.Null(second);
        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
    }

    /// <summary>
    /// Каталог замка недоступен (здесь на его месте файл), и отвечать по сокету некому. Молча
    /// выйти нельзя: пользователь щёлкнул по значку и не получил ничего. Запускаемся без защиты.
    /// </summary>
    [Fact]
    public void Acquire_falls_back_to_unguarded_when_the_lock_directory_is_unusable()
    {
        var path = Path.Combine("/tmp", "vantah-si", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "не каталог");

        var role = SingleInstance.Acquire(path, out var instance, Short);

        Assert.Equal(InstanceRole.Unguarded, role);
        Assert.Null(instance);
    }

    // Замок занят, но слушателя за ним нет (сокет не открылся). Показать окно всё равно некому,
    // поэтому запускаемся без защиты — тишина хуже лишнего окна.
    [Fact]
    public void Acquire_falls_back_to_unguarded_when_the_lock_holder_does_not_listen()
    {
        var dir = TempDir();
        using var first = SingleInstance.TryAcquire(dir);

        var role = SingleInstance.Acquire(dir, out var second, Short);

        Assert.Equal(InstanceRole.Unguarded, role);
        Assert.Null(second);
    }

    [Fact]
    public void Dispose_removes_the_socket_file()
    {
        var dir = TempDir();
        var instance = SingleInstance.TryAcquire(dir);
        instance!.StartListening(() => Task.CompletedTask);
        var socket = Path.Combine(dir, "instance.sock");
        Assert.True(File.Exists(socket));

        instance.Dispose();

        Assert.False(File.Exists(socket));
    }

    /// <summary>
    /// Поток, вызвавший StartListening, перестаёт разбирать свою очередь продолжений — так
    /// выглядит остановленный UI-поток. Приём от него зависеть не должен.
    /// </summary>
    [Fact]
    public void The_listener_does_not_depend_on_the_callers_thread()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);
        var activated = new ManualResetEventSlim();
        var listening = new ManualResetEventSlim();
        var activatedOn = 0;
        var ownerThread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new UnpumpedContext());
            instance!.StartListening(() =>
            {
                activatedOn = Environment.CurrentManagedThreadId;
                activated.Set();
                return Task.CompletedTask;
            });
            // Сигнал после StartListening: первый accept уже ждёт с захваченным контекстом.
            listening.Set();
            activated.Wait(Long);
        }) { IsBackground = true };
        ownerThread.Start();
        Assert.True(listening.Wait(Long));

        var signal = SingleInstance.TrySignal(dir, Long);

        Assert.Equal(SignalResult.Answered, signal);
        Assert.True(activated.Wait(Long),
            "колбэк не вызван: продолжение приёма осталось в очереди потока-владельца");
        Assert.NotEqual(ownerThread.ManagedThreadId, activatedOn);
    }

    [Fact]
    public void The_answer_comes_only_after_the_window_is_shown()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        instance!.StartListening(() => shown.Task);

        Assert.Equal(SignalResult.Unanswered, SingleInstance.TrySignal(dir, Short));
        shown.SetResult();
        Assert.Equal(SignalResult.Answered, SingleInstance.TrySignal(dir, Short));
    }

    [Fact]
    public void The_next_connection_is_served_while_an_activation_is_pending()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);
        var count = 0;
        var second = new ManualResetEventSlim();
        // Срок больше времени теста: иначе последовательный цикл успел бы освободиться сам.
        instance!.StartListening(() =>
        {
            if (Interlocked.Increment(ref count) == 2) second.Set();
            return Never();
        }, TimeSpan.FromSeconds(30));

        Assert.Equal(SignalResult.Unanswered, SingleInstance.TrySignal(dir, Short));
        Assert.Equal(SignalResult.Unanswered, SingleInstance.TrySignal(dir, Short));

        Assert.True(second.Wait(Long),
            "второе соединение не принято, пока первая задача не выполнена");
    }

    [Fact]
    public void A_silent_client_is_disconnected_after_the_response_timeout()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);
        instance!.StartListening(Never, Short);
        using var silent = Connect(dir);
        // Висящее чтение уронит тест, а не повесит.
        silent.ReceiveTimeout = (int)Long.TotalMilliseconds;

        Assert.Equal(0, silent.Receive(new byte[1]));   // 0 — владелец закрыл соединение
    }

    [Fact]
    public void A_wrong_message_does_not_show_the_window()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);
        var shown = false;
        instance!.StartListening(() => { shown = true; return Task.CompletedTask; });
        using var client = Connect(dir);
        client.ReceiveTimeout = (int)Long.TotalMilliseconds;
        client.Send(Encoding.UTF8.GetBytes("hide\n"));

        Assert.Equal(0, client.Receive(new byte[8]));   // владелец закрыл соединение без ответа
        Assert.False(shown);
    }

    /// <summary>
    /// Владелец жив, но его UI-поток остановлен: окно он не показал. Завершать его нельзя —
    /// главный поток жив, окно покажется, когда очередь разберётся.
    /// </summary>
    [Fact]
    public void Acquire_reports_unresponsive_when_the_owner_does_not_answer()
    {
        var dir = TempDir();
        using var owner = SingleInstance.TryAcquire(dir);
        owner!.StartListening(Never);

        var role = SingleInstance.Acquire(dir, out var second, Short);

        Assert.Equal(InstanceRole.Unresponsive, role);
        Assert.Null(second);
        Assert.Null(SingleInstance.TryAcquire(dir));   // замок остался у живого владельца
    }

    /// <summary>
    /// Очередь сокета полна: так стоит экземпляр старой версии с остановленным UI-потоком.
    /// Синхронный connect в этом случае ждёт вечно.
    /// </summary>
    [Fact]
    public void Acquire_returns_within_the_timeout_when_the_socket_backlog_is_full()
    {
        var dir = TempDir();
        using var holder = SingleInstance.TryAcquire(dir);
        using var listener =
            new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(Path.Combine(dir, "instance.sock")));
        listener.Listen(4);
        var held = new List<Socket>();
        for (var i = 0; i < 5; i++) held.Add(Connect(dir));   // больше очередь не принимает
        try
        {
            InstanceRole role = InstanceRole.Owner;
            SingleInstance? second = null;
            var attempt = new Thread(
                () => role = SingleInstance.Acquire(dir, out second, Short))
            { IsBackground = true };
            var clock = Stopwatch.StartNew();
            attempt.Start();

            Assert.True(attempt.Join(Long),
                "Acquire не вернулся за 5 секунд: connect висит на полной очереди");
            Assert.Equal(InstanceRole.Unguarded, role);
            Assert.Null(second);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), $"Acquire шёл {clock.Elapsed}");
        }
        finally
        {
            foreach (var socket in held) socket.Dispose();
        }
    }

    /// <summary>
    /// Рядом может стоять версия постарше: она читает ровно «show\n», показывает окно и закрывает
    /// соединение, не отвечая. Формат запроса менять нельзя.
    /// </summary>
    [Fact]
    public async Task The_request_stays_show_newline_for_an_older_owner()
    {
        var dir = TempDir();
        Directory.CreateDirectory(dir);
        using var owner =
            new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        owner.Bind(new UnixDomainSocketEndPoint(Path.Combine(dir, "instance.sock")));
        owner.Listen(4);
        var received =
            new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldOwner = Task.Run(async () =>
        {
            using var client = await owner.AcceptAsync();
            var buffer = new byte[5];
            var count = await client.ReceiveAsync(buffer, SocketFlags.None);
            received.TrySetResult(Encoding.UTF8.GetString(buffer, 0, count));
        });

        var signal = SingleInstance.TrySignal(dir, Short);

        Assert.Equal("show\n", await received.Task.WaitAsync(Long));
        Assert.Equal(SignalResult.Unanswered, signal);
        await oldOwner;
    }

    /// <summary>
    /// Замок берётся раньше, чем открывается сокет: второй запуск может попасть в этот зазор.
    /// </summary>
    [Fact]
    public void A_signal_sent_before_the_socket_opens_is_delivered_when_it_opens()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);
        var activated = new ManualResetEventSlim();
        var opener = new Thread(() =>
        {
            Thread.Sleep(300);
            instance!.StartListening(() => { activated.Set(); return Task.CompletedTask; });
        }) { IsBackground = true };
        opener.Start();

        Assert.Equal(SignalResult.Answered, SingleInstance.TrySignal(dir, Long));

        Assert.True(activated.Wait(Long));
        opener.Join(Long);
    }

    [Fact]
    public async Task Concurrent_signals_are_all_answered()
    {
        var dir = TempDir();
        using var instance = SingleInstance.TryAcquire(dir);
        var count = 0;
        instance!.StartListening(() =>
        {
            Interlocked.Increment(ref count);
            return Task.CompletedTask;
        });
        var signals = Enumerable.Range(0, 10)
            .Select(_ => Task.Run(() => SingleInstance.TrySignal(dir, Long)))
            .ToArray();

        var results = await Task.WhenAll(signals.Select(task => task.WaitAsync(Long)));

        Assert.All(results, result => Assert.Equal(SignalResult.Answered, result));
        Assert.Equal(10, count);
    }

    [Fact]
    public void The_dead_holder_helper_holds_the_lock_with_a_dead_main_thread()
    {
        var dir = TempDir();
        using var holder = new DeadHolderProcess(Path.Combine(dir, "instance.lock"));

        Assert.Equal("Z", DeadHolderProcess.MainThreadState(holder.Pid));
        Assert.Null(SingleInstance.TryAcquire(dir));
    }

    [Fact]
    public void Acquire_kills_the_holder_with_a_dead_main_thread_and_takes_the_lock()
    {
        var dir = TempDir();
        using var holder = new DeadHolderProcess(Path.Combine(dir, "instance.lock"));

        var clock = Stopwatch.StartNew();
        var role = SingleInstance.Acquire(dir, out var instance, TimeSpan.FromSeconds(10));
        using (instance)
        {
            Assert.Equal(InstanceRole.Owner, role);
            Assert.Equal(holder.Pid, instance!.ReplacedPid);
            Assert.True(clock.Elapsed < Long,
                $"Acquire шёл {clock.Elapsed}: мёртвого держателя завершают до ожидания ответа");
            Assert.True(holder.WaitForExit(Long), "двойник не завершился");
        }
    }

    [Fact]
    public void Acquire_takes_over_a_holder_that_died_while_the_answer_was_pending()
    {
        var dir = TempDir();
        // Без using: владелец освобождается посреди теста, а второй Dispose бросит исключение.
        var livingOwner = SingleInstance.TryAcquire(dir)!;
        InstanceRole role = InstanceRole.Owner;
        SingleInstance? instance = null;
        // Двойник должен занять замок до конца срока, поэтому срок больше двух секунд.
        var wait = TimeSpan.FromSeconds(3);
        var attempt = new Thread(() => role = SingleInstance.Acquire(dir, out instance, wait))
        { IsBackground = true };
        attempt.Start();
        Thread.Sleep(300);
        // Владелец умер, а его место занял экземпляр без UI-потока.
        livingOwner.Dispose();
        using var holder = new DeadHolderProcess(Path.Combine(dir, "instance.lock"));

        Assert.True(attempt.Join(TimeSpan.FromSeconds(10)), "Acquire не вернулся");
        using (instance)
        {
            Assert.Equal(InstanceRole.Owner, role);
            Assert.Equal(holder.Pid, instance!.ReplacedPid);
        }
    }

    /// <summary>
    /// Пока один запуск ждал ответа, замок перешёл к другому. Новый владелец ещё не открывал
    /// сокет, когда первый стучался: без второго запроса выйдут два экземпляра.
    /// </summary>
    [Fact]
    public void Acquire_asks_the_new_owner_when_the_lock_changed_hands_while_the_answer_was_pending()
    {
        var dir = TempDir();
        var livingOwner = SingleInstance.TryAcquire(dir)!;
        InstanceRole role = InstanceRole.Owner;
        SingleInstance? instance = null;
        var wait = TimeSpan.FromSeconds(3);
        var attempt = new Thread(() => role = SingleInstance.Acquire(dir, out instance, wait))
        { IsBackground = true };
        var clock = Stopwatch.StartNew();
        attempt.Start();
        Thread.Sleep(300);
        // Владелец умер, а его место занял экземпляр без UI-потока.
        livingOwner.Dispose();
        using var holder = new DeadHolderProcess(Path.Combine(dir, "instance.lock"));
        // Другой запуск завершает его и берёт замок, но слушатель открывает не сразу.
        Process.GetProcessById(holder.Pid).Kill();
        Assert.True(holder.WaitForExit(Long));
        using var newOwner = SingleInstance.TryAcquire(dir)!;
        // Первый запрос уже вернулся без соединения: слушатель открывается после его срока.
        var pause = wait - clock.Elapsed + TimeSpan.FromMilliseconds(700);
        if (pause > TimeSpan.Zero) Thread.Sleep(pause);
        newOwner.StartListening(() => Task.CompletedTask);

        Assert.True(attempt.Join(TimeSpan.FromSeconds(10)), "Acquire не вернулся");
        Assert.Equal(InstanceRole.Duplicate, role);
        Assert.Null(instance);
        Assert.Null(SingleInstance.TryAcquire(dir));   // замок остался у нового владельца
    }

    /// <summary>
    /// Пользователь вышел из Vantah и сразу запустил его снова. Сокет закрывается раньше, чем
    /// освобождается замок: запуск занимает свободный замок, а не ждёт второй запрос.
    /// </summary>
    [Fact]
    public void Acquire_takes_the_lock_when_the_owner_exits_while_the_signal_is_pending()
    {
        var dir = TempDir();
        var livingOwner = SingleInstance.TryAcquire(dir)!;
        InstanceRole role = InstanceRole.Owner;
        SingleInstance? instance = null;
        var attempt = new Thread(
            () => role = SingleInstance.Acquire(dir, out instance, TimeSpan.FromSeconds(1)))
        { IsBackground = true };
        attempt.Start();
        Thread.Sleep(300);
        livingOwner.Dispose();   // владелец вышел: замок свободен, сокета нет

        Assert.True(attempt.Join(TimeSpan.FromSeconds(10)), "Acquire не вернулся");
        using (instance)
        {
            Assert.Equal(InstanceRole.Owner, role);
            Assert.Null(instance!.ReplacedPid);   // никого не завершали
        }
    }

    /// <summary>
    /// Владелец получил запрос и вышел, не показав окно: соединение оборвалось без ответа.
    /// Замок свободен — запуск занимает его, а не выходит молча.
    /// </summary>
    [Fact]
    public void Acquire_takes_the_lock_when_the_owner_exits_after_receiving_the_request()
    {
        var dir = TempDir();
        var livingOwner = SingleInstance.TryAcquire(dir)!;
        livingOwner.StartListening(Never);
        InstanceRole role = InstanceRole.Owner;
        SingleInstance? instance = null;
        var attempt = new Thread(() => role = SingleInstance.Acquire(dir, out instance, Long))
        { IsBackground = true };
        attempt.Start();
        Thread.Sleep(300);
        livingOwner.Dispose();   // соединение оборвалось, ответа не было

        Assert.True(attempt.Join(Long), "Acquire не вернулся");
        using (instance)
        {
            Assert.Equal(InstanceRole.Owner, role);
            Assert.Null(instance!.ReplacedPid);
        }
    }

    /// <summary>
    /// Серия щелчков даёт несколько запусков сразу. Они завершают одного держателя, а замок берёт
    /// один из них. Остальные выходят по ответу нового владельца.
    /// </summary>
    [Fact]
    public void Two_launches_on_a_dead_holder_leave_one_owner_and_one_duplicate()
    {
        var dir = TempDir();
        using var holder = new DeadHolderProcess(Path.Combine(dir, "instance.lock"));
        var roles = new InstanceRole[2];
        var instances = new SingleInstance?[2];
        var launches = Enumerable.Range(0, 2).Select(i => new Thread(() =>
        {
            roles[i] = SingleInstance.Acquire(dir, out instances[i], Long);
            // Победитель открывает слушателя сразу: так делает приложение после взятия замка.
            instances[i]?.StartListening(() => Task.CompletedTask);
        }) { IsBackground = true }).ToArray();
        try
        {
            foreach (var launch in launches) launch.Start();
            foreach (var launch in launches)
                Assert.True(launch.Join(TimeSpan.FromSeconds(15)), "запуск не вернулся");

            Assert.Single(roles, role => role == InstanceRole.Owner);
            Assert.Single(roles, role => role == InstanceRole.Duplicate);
            Assert.Equal(holder.Pid,
                instances.Single(instance => instance is not null)!.ReplacedPid);
        }
        finally
        {
            foreach (var instance in instances) instance?.Dispose();
        }
    }

    [Theory]
    [InlineData("не число")]
    [InlineData("")]
    [InlineData("2147483646")]
    public void Acquire_survives_a_broken_pid_in_the_lock_file(string content)
    {
        var dir = TempDir();
        Directory.CreateDirectory(dir);
        // Замок держит сам тест: записать в файл чужого замка из .NET нельзя.
        using var lockFile = new FileStream(Path.Combine(dir, "instance.lock"),
            FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        lockFile.Write(Encoding.UTF8.GetBytes(content));
        lockFile.Flush();

        var role = SingleInstance.Acquire(dir, out var second, Short);

        Assert.Equal(InstanceRole.Unguarded, role);
        Assert.Null(second);
    }
}
