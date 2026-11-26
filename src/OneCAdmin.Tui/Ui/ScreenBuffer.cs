using System.Runtime.InteropServices;

namespace OneCAdmin.Tui.Ui;

/// <summary>Низкоуровневые операции с консолью Windows: VT-режим, курсор, мышь.</summary>
internal static class ScreenBuffer
{
    public static void ShowCursor() => Console.Out.Write("\x1b[?25h");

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
