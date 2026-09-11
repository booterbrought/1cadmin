using System.Runtime.InteropServices;
using System.Text;
using Spectre.Console;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Отрисовка кадров без мигания: кадр собирается в буфер и печатается с
/// перемещением курсора в "домашнюю" позицию поверх предыдущего кадра
/// (вместо AnsiConsole.Clear, который вызывает мигание при каждой перерисовке).
/// </summary>
internal static class ScreenBuffer
{
    public static string Capture(Action<IAnsiConsole> render)
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.Yes,
            Interactive = InteractionSupport.No,
            ColorSystem = ColorSystemSupport.Standard,
        });
        console.Profile.Width = Console.WindowWidth;
        render(console);
        return writer.ToString();
    }

    public static void Draw(string content) =>
        Console.Out.Write("\x1b[?25l" + content);

    public static void DrawFullClear(string content) =>
        Console.Out.Write("\x1b[?25l\x1b[2J\x1b[H" + content);

    public static void DrawAtHome(string content) =>
        Console.Out.Write("\x1b[H\x1b[0J" + content);

    public static void ShowCursor() => Console.Out.Write("\x1b[?25h");

    private static uint _savedInputMode;
    private static int _promptDepth;

    /// <summary>Включает режим отслеживания мыши: VT-последовательности (Windows Terminal) + Win32-события (conhost).</summary>
    public static void EnableMouse()
    {
        _savedInputMode = Interactive.EnableMouseMode();
        Console.Out.Write("\x1b[?1000h\x1b[?1006h");
    }

    public static void DisableMouse()
    {
        Console.Out.Write("\x1b[?1000l\x1b[?1006l");
        Interactive.RestoreConsoleMode(_savedInputMode);
        _savedInputMode = 0;
    }

    /// <summary>
    /// Выполняет действие в режиме обычного консольного ввода: Spectre-промпты
    /// (Confirm, TextPrompt, SelectionPrompt) не понимают VT-режим. Вложенность
    /// учитывается: режим консоли переключается только на границе.
    /// </summary>
    public static void WithPrompts(Action action)
    {
        if (++_promptDepth == 1)
            DisableMouse();
        try
        {
            action();
        }
        finally
        {
            if (--_promptDepth == 0)
                EnableMouse();
        }
    }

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
    private const int ENABLE_VIRTUAL_TERMINAL_PROCESSING = 0x0004;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);
}
