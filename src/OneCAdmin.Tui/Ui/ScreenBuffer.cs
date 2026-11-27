using System.Runtime.InteropServices;

namespace OneCAdmin.Tui.Ui;

/// <summary>Низкоуровневые операции с консолью Windows: VT-режим, курсор, мышь.</summary>
internal static class ScreenBuffer
{
    public static void ShowCursor() => Console.Out.Write("\x1b[?25h");

    private static string? _lastTitle;

    /// <summary>Заголовок окна терминала (OSC 0). Пишется только при изменении —
    /// кадры перерисовываются часто, а заголовок меняется редко.</summary>
    public static void SetTitle(string title)
    {
        if (_lastTitle == title)
            return;
        _lastTitle = title;
        Console.Out.Write($"\x1b]0;{title}\x07");
    }

    /// <summary>Сохраняет текущий заголовок (стек, xterm 22;0t) — перед установкой своего;
    /// терминалы без поддержки стека просто игнорируют и заголовок останется нашим.</summary>
    public static void PushTitle() => Console.Out.Write("\x1b[22;0t");

    /// <summary>Восстанавливает сохранённый заголовок (xterm 23;0t).</summary>
    public static void PopTitle() => Console.Out.Write("\x1b[23;0t");

    /// <summary>
    /// Альтернативный экранный буфер (как у vim/htop): без прокрутки и скроллбэка.
    /// Пока приложение рисует в основном буфере, любое смещение вида (колесо мыши,
    /// прокрутка) заставляет абсолютные координаты строк писать поверх старого
    /// содержимого — появляются «призраки» прежних кадров. В alt-буфере скроллбэка
    /// нет вовсе, а при выходе восстанавливается прежнее содержимое окна.
    /// </summary>
    public static void EnterAlternateScreen() => Console.Out.Write("\x1b[?1049h");
    public static void LeaveAlternateScreen() => Console.Out.Write("\x1b[?1049l");

    /// <summary>Включает режим отслеживания мыши: VT-последовательности (Windows Terminal) + Win32-события (conhost).</summary>
    public static void EnableMouse()
    {
        Interactive.EnableMouseMode();
        Console.Out.Write("\x1b[?1000h\x1b[?1006h");
    }

    public static void DisableMouse() => Console.Out.Write("\x1b[?1000l\x1b[?1006l");

    /// <summary>Включает обработку ANSI/VT-последовательностей в консоли Windows.</summary>
    public static void EnableVirtualTerminal()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var handle = GetStdHandle(STD_OUTPUT_HANDLE);
        if (!GetConsoleMode(handle, out var mode))
            return;
        SetConsoleMode(handle, mode | ENABLE_VIRTUAL_TERMINAL_PROCESSING);
    }

    private const int STD_OUTPUT_HANDLE = -11;
    private const uint ENABLE_VIRTUAL_TERMINAL_PROCESSING = 0x0004;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);
}
