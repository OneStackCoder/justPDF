using System;
using System.IO;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace justPDF;

/// <summary>
/// 单实例守卫：首个实例绑定一个用户级 Unix 域套接字（AF_UNIX 跨平台，Win10 1803+ 支持），
/// 后续实例启动时连接该套接字发送「激活」信号后立即退出；首个实例收到信号后把主窗口带回前台。
/// 任何初始化失败都优雅降级为不限制，绝不阻塞应用启动。
/// </summary>
internal static class SingleInstanceGuard
{
    private static Socket? _listener;

    /// <summary>已有实例收到另一实例的激活请求（后台线程触发，UI 操作须切回 UI 线程）。</summary>
    public static event Action? Activated;

    /// <summary>返回 false = 已有实例在运行（已发出激活信号），当前进程应立即退出。</summary>
    public static bool TryAcquire()
    {
        try
        {
            var path = SocketPath();
            var endPoint = new UnixDomainSocketEndPoint(path);
            var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                listener.Bind(endPoint);
            }
            catch (SocketException)
            {
                // 路径被占：可能活实例在线，也可能上次崩溃留下的僵尸套接字文件
                if (TrySignalExisting(endPoint))
                    return false;
                try { File.Delete(path); } catch { /* 忽略 */ }
                try
                {
                    listener.Bind(endPoint);
                }
                catch
                {
                    return true; // 仍拿不到（占用方正在退出等）→ 放弃限制，不阻塞启动
                }
            }

            listener.Listen(1);
            _listener = listener;
            _ = Task.Run(AcceptLoopAsync);
            return true;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>Linux 优先用按用户生命周期管理的 XDG_RUNTIME_DIR，其余环境回退临时目录。</summary>
    private static string SocketPath()
    {
        var dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            dir = Path.GetTempPath();
        return Path.Combine(dir, "justPDF-instance.sock");
    }

    private static bool TrySignalExisting(UnixDomainSocketEndPoint endPoint)
    {
        try
        {
            using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            client.Connect(endPoint); // 无监听方（僵尸文件）时抛异常
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task AcceptLoopAsync()
    {
        var listener = _listener!;
        while (true)
        {
            try
            {
                using var client = await listener.AcceptAsync();
                Activated?.Invoke();
            }
            catch
            {
                return; // 监听器异常（应用退出等）
            }
        }
    }
}
