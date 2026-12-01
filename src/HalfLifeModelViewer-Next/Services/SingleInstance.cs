using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace HalfLifeModelViewer_Next.Services;

/// <summary>
/// 单实例转发：同一个程序目录的第一个进程持有命名互斥体，并在后台线程上监听命名管道；
/// 之后启动的进程把模型路径写进管道就退出，由第一个进程在已有窗口的新标签页里打开。
/// 互斥体与管道名里带程序目录的哈希，Portable 副本与安装版互不干扰；
/// <c>Local\</c> 前缀保证每个登录会话各有一个实例。
/// </summary>
internal static class SingleInstance
{
    /// <summary>没有文件、只是激活窗口时的标记；模型路径不会以 <c>--</c> 开头。</summary>
    private const string ActivateCommand = "--activate";

    /// <summary><c>AllowSetForegroundWindow</c> 的 ASFW_ANY：把前台权限交给任意进程。</summary>
    private const int AsfwAny = -1;

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly object Gate = new();

    /// <summary>窗口还没建好时收到的路径；由 <see cref="Subscribe"/> 取走。</summary>
    private static readonly List<IReadOnlyList<string>> Pending = [];

    private static Action<IReadOnlyList<string>>? _handler;
    private static Mutex? _mutex;
    private static Thread? _listener;
    private static string? _id;

    private static string Id => _id ??= CreateId();

    private static string MutexName => $@"Local\HalfLifeModelViewer-Next.{Id}";

    private static string PipeName => $"HalfLifeModelViewer-Next.{Id}";

    /// <summary>
    /// 尝试成为唯一实例。返回 false 表示已有实例在运行（调用方决定转发还是照常启动）；
    /// 互斥体无法创建时当作多实例处理，返回 true 但 <see cref="StartListening"/> 不会生效。
    /// </summary>
    public static bool TryBecomePrimary()
    {
        try
        {
            var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
            if (!createdNew)
            {
                mutex.Dispose();
                return false;
            }

            _mutex = mutex;
            return true;
        }
        catch (Exception)
        {
            return true;
        }
    }

    /// <summary>在后台线程上接受转发连接；重复调用无效果。</summary>
    public static void StartListening()
    {
        if (_mutex is null || _listener is not null)
        {
            return;
        }

        _listener = new Thread(ListenLoop)
        {
            IsBackground = true,
            Name = "Single instance listener",
        };
        _listener.Start();
    }

    /// <summary>
    /// 订阅转发来的模型路径。窗口建好之前收到的路径会先排队，在这里补发；
    /// 回调在监听线程上触发，调用方需自行切回界面线程。
    /// </summary>
    public static void Subscribe(Action<IReadOnlyList<string>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        IReadOnlyList<string>[] pending;
        lock (Gate)
        {
            _handler = handler;
            pending = [.. Pending];
            Pending.Clear();
        }

        foreach (IReadOnlyList<string> files in pending)
        {
            handler(files);
        }
    }

    /// <summary>把模型路径交给已运行的实例；成功后调用方应直接退出。没有可用文件时返回 false。</summary>
    public static bool TrySendToRunningInstance(IReadOnlyList<string> files)
    {
        var paths = new List<string>(files.Count);
        foreach (string file in files)
        {
            if (File.Exists(file))
            {
                paths.Add(Path.GetFullPath(file));
            }
        }

        // 传入了文件但一个都不存在：让本进程自己启动，好把错误显示在状态栏。
        if (files.Count > 0 && paths.Count == 0)
        {
            return false;
        }

        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect((int)ConnectTimeout.TotalMilliseconds);

            // 本进程由资源管理器启动，拥有前台权限；交给已运行的实例，让它的窗口能提到最前。
            AllowSetForegroundWindow(AsfwAny);

            using var writer = new StreamWriter(client, Utf8NoBom) { AutoFlush = true };
            if (paths.Count == 0)
            {
                writer.WriteLine(ActivateCommand);
            }

            foreach (string path in paths)
            {
                writer.WriteLine(path);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException)
        {
            return false;
        }
    }

    private static void ListenLoop()
    {
        while (true)
        {
            try
            {
                using var server = new NamedPipeServerStream(
                    PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                server.WaitForConnection();

                var files = new List<string>();
                using (var reader = new StreamReader(server, Utf8NoBom))
                {
                    string? line;
                    while ((line = reader.ReadLine()) is not null)
                    {
                        if (line.Length == 0 || line == ActivateCommand)
                        {
                            continue;
                        }

                        files.Add(line);
                    }
                }

                Deliver(files);
            }
            catch (Exception)
            {
                // 客户端中途断开或管道暂时被占用：稍后重建，不让监听线程退出。
                Thread.Sleep(200);
            }
        }
    }

    private static void Deliver(IReadOnlyList<string> files)
    {
        Action<IReadOnlyList<string>>? handler;
        lock (Gate)
        {
            handler = _handler;
            if (handler is null)
            {
                Pending.Add(files);
                return;
            }
        }

        handler(files);
    }

    private static string CreateId()
    {
        string directory = Path.GetFullPath(AppContext.BaseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar)
            .ToLowerInvariant();
        byte[] hash = SHA256.HashData(Utf8NoBom.GetBytes(directory));
        return Convert.ToHexString(hash, 0, 8);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
