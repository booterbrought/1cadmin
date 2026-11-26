using OneCAdmin.Core;
using OneCAdmin.Core.Configuration;
using OneCAdmin.Core.Platform;
using OneCAdmin.Tui.Ui;

namespace OneCAdmin.Tui;

internal static class Program
{
    private static void Main(string[] args)
    {
        // без терминала: пройти все экраны на реальном кластере и сложить кадры в папку
        if (args.Length >= 2 && args[0] == "--smoke")
        {
            Environment.ExitCode = Smoke.Run(args[1]);
            return;
        }

        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Это интерактивное TUI-приложение — запустите его в терминале без перенаправления ввода.");
            return;
        }

        // Кириллица: вывод и ввод консоли в UTF-8 (вывод rac декодируется отдельно,
        // см. RacClient). На Linux терминал уже в UTF-8 — переустановка не нужна.
        if (OperatingSystem.IsWindows())
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.InputEncoding = System.Text.Encoding.UTF8;
        }
        ScreenBuffer.EnableVirtualTerminal();

        // Исходный режим консоли: лечим VT-ввод, оставшийся от незавершённого запуска,
        // и гарантируем восстановление при любом выходе.
        Interactive.CaptureBaseMode();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Environment.Exit(0);
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Interactive.RestoreBaseMode();

        // Весь интерфейс — собственный (таблицы + попапы), поэтому мышь и VT-ввод
        // включаются один раз на всё время работы.
        ScreenBuffer.EnterAlternateScreen();
        ScreenBuffer.EnableMouse();
        UiSize.Sync();
        try
        {
            var platforms = PlatformInstallation.Discover();
            if (platforms.Count == 0)
            {
                Console.Error.WriteLine("Не найдено ни одной установленной платформы 1С (нужны утилиты rac/ras).");
                return;
            }

            new ClustersScreen(ConfigStore.Load(), platforms).Run();
        }
        finally
        {
            ScreenBuffer.DisableMouse();
            ScreenBuffer.LeaveAlternateScreen();
            ScreenBuffer.ShowCursor();
            Interactive.RestoreBaseMode();
        }
    }
}
