using Avalonia;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace justPDF;

sealed partial class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't
    // initialized yet and stuff will break.
    [STAThread]
    public static void Main(string[] args)
    {
        // 启动环境诊断（配置路径排查用，输出到 stderr）
        Console.Error.WriteLine(
            $"[ENV] ApplicationData='{Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)}' HOME='{Environment.GetEnvironmentVariable("HOME")}'");

        // 最低系统要求：Windows 10 1803（build 17134，AF_UNIX 单实例守卫所需）
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17134))
        {
            MessageBox(nint.Zero,
                "This app requires Windows 10 version 1803 (April 2018 Update) or later.",
                "justPDF", 0x10 /* MB_ICONERROR */);
            return;
        }

        // 单实例：已有实例在运行时，发出激活信号后本进程直接退出
        if (!SingleInstanceGuard.TryAcquire())
            return;

        // Linux 输入法接入：Avalonia X11/XWayland 后端仅支持 XIM 协议，依赖 XMODIFIERS
        // 环境变量定位输入法服务；GNOME Wayland 会话默认不设置该变量，导致输入框无法
        // 唤起 fcitx5。缺失时按正在运行的输入法框架补上，须在 Avalonia 初始化前完成。
        if (OperatingSystem.IsLinux() && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XMODIFIERS")))
        {
            var imHint = Environment.GetEnvironmentVariable("GTK_IM_MODULE")
                         ?? Environment.GetEnvironmentVariable("QT_IM_MODULE") ?? string.Empty;
            if (imHint.Contains("fcitx", StringComparison.OrdinalIgnoreCase) || IsProcessRunning("fcitx5"))
                Environment.SetEnvironmentVariable("XMODIFIERS", "@im=fcitx");
            else if (imHint.Contains("ibus", StringComparison.OrdinalIgnoreCase) || IsProcessRunning("ibus-daemon"))
                Environment.SetEnvironmentVariable("XMODIFIERS", "@im=ibus");
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // 进程存在性探测：手写遍历 /proc/<pid>/comm（内核记录的进程名）而非
    // Process.GetProcessesByName——后者读取每个进程的 cmdline，在 snap 等受限
    // 沙箱内会被 AppArmor 拒绝访问 /proc/1/*（保护宿主 init 进程）而整体抛异常。
    // 逐个容错后 /proc/1 之外的普通用户进程（fcitx5/ibus-daemon 均为会话进程）
    // 仍可正常检测，沙箱内外行为一致。
    private static bool IsProcessRunning(string name)
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/proc"))
            {
                var dirName = Path.GetFileName(dir.AsSpan());
                if (dirName.IsEmpty || !char.IsAsciiDigit(dirName[0]))
                    continue; // 只关注数字 PID 目录（跳过 self、irq 等条目）

                try
                {
                    if (File.ReadAllText(Path.Join(dir, "comm")).TrimEnd('\n') == name)
                        return true;
                }
                catch (IOException) { /* 无权限读取的进程（如沙箱内的 PID 1）：跳过 */ }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (Exception)
        {
            // /proc 不可用的极端环境：视为未检测到
        }
        return false;
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint hWnd, string text, string caption, uint type);

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
