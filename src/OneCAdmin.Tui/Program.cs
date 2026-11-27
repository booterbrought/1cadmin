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
        // и гарантируем восстановление при любом выходе — включая Ctrl+C и
        // Environment.Exit (они минуют finally, поэтому полный сброс терминала —
        // мышь, альт-буфер, курсор — живёт в ProcessExit; повторный вызов безопасен).
        Interactive.CaptureBaseMode();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Environment.Exit(0);
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RestoreTerminal();

        // Заголовок терминала: сохранить исходный, поставить свой; при выходе — вернуть.
        ScreenBuffer.PushTitle();
        ScreenBuffer.SetTitle("1cAdmin");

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
            RestoreTerminal();
        }
    }

    /// <summary>Возвращает терминал в исходное состояние: гасит режим мыши (?1000l/?1006l),
    /// иначе колесо и клики перестают работать после выхода; восстанавливает курсор,
    /// основной экранный буфер и заголовок окна; возвращает Win32-режимы консоли.</summary>
    private static void RestoreTerminal()
    {
        ScreenBuffer.DisableMouse();
        ScreenBuffer.ShowCursor();
        ScreenBuffer.LeaveAlternateScreen();
        ScreenBuffer.PopTitle();
        Interactive.RestoreBaseMode();
    }
}
