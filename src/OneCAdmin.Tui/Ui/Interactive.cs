using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace OneCAdmin.Tui.Ui;

internal enum InputKind { Key, MouseClick, WheelUp, WheelDown, MouseIgnored, Tick }

internal readonly record struct InputEvent(InputKind Kind, ConsoleKey Key, char Char, int MouseX, int MouseY);

/// <summary>
/// Ожидание ввода с перерисовкой при изменении размера окна терминала.
/// Мышь — два пути:
///  1) VT-ввод (ENABLE_VIRTUAL_TERMINAL_INPUT + SGR-последовательности ESC[&lt;b;x;yM) —
///     работает под Windows Terminal/conpty и conhost; основной;
///  2) Win32 MOUSE_EVENT INPUT_RECORD — fallback, если VT-ввод недоступен.
/// Клавиатура в обоих случаях через Console.ReadKey (обычные клавиши приходят
/// как раньше; стрелки/PgUp при VT-вводе парсим из последовательностей сами).
/// </summary>
internal static class Interactive
{
    private const ushort MOUSE_EVENT = 0x0002;
    private const uint FROM_LEFT_1ST_BUTTON_PRESSED = 0x0001;
    private const uint MOUSE_WHEELED = 0x0004;

    private static volatile bool _mouseOkay = true;
    private static volatile bool _modeSetOk;
    private static volatile bool _vtInput;

    /// <summary>Диагностика мыши — показывается в подсказке экранов.</summary>
    public static string MouseDebugInfo =>
        $"мышь: событий={_mouseEventsReceived}, режим={(_modeSetOk ? "установлен" : "НЕ установлен")}, " +
        $"путь={(_vtInput ? "VT" : "Win32")}" +
        (_lastMouseEvent.Length > 0 ? $", {_lastMouseEvent}" : "") +
        (_lastKeyEvent.Length > 0 ? $" | клав: {_lastKeyEvent}" : "");

    private static int _mouseEventsReceived;
    private static string _lastMouseEvent = "";
    private static string _lastKeyEvent = "";

    private const uint ENABLE_VIRTUAL_TERMINAL_INPUT_FLAG = 0x0200;
    private static uint _baseMode;
    private static bool _baseModeCaptured;

    private static readonly bool IsWindows = OperatingSystem.IsWindows();

    /// <summary>
    /// Запоминает исходный режим консольного ввода и лечит "грязную" консоль:
    /// если VT-ввод остался включённым от прошлого незавершённого запуска — выключает.
    /// На Linux/macOS Win32-режимов нет — ничего не делаем.
    /// </summary>
    public static void CaptureBaseMode()
    {
        if (!IsWindows)
            return;
        if (!Native.GetConsoleMode(out var mode))
            return;
        _baseModeCaptured = true;
        if ((mode & ENABLE_VIRTUAL_TERMINAL_INPUT_FLAG) != 0)
        {
            mode &= ~ENABLE_VIRTUAL_TERMINAL_INPUT_FLAG;
            Native.SetConsoleMode(mode);
        }
        _baseMode = mode;
    }

    /// <summary>Возвращает исходный режим консоли (при выходе из приложения, Ctrl+C).</summary>
    public static void RestoreBaseMode()
    {
        if (_baseModeCaptured)
            Native.SetConsoleMode(_baseMode);
    }

    public static uint EnableMouseMode()
    {
        if (!IsWindows)
        {
            // Linux/macOS: консольных режимов нет, SGR-мышь приходит через обычный
            // stdin — терминал шлёт её как VT-последовательности после ?1000h/?1006h.
            _modeSetOk = true;
            _vtInput = true;
            return 0;
        }

        Native.EnableMouseInput(out var saved, out var ok, out var vt);
        _modeSetOk = ok;
        _vtInput = ok && vt;
        if (!ok)
            _mouseOkay = false;
        return saved;
    }

    public static void RestoreConsoleMode(uint mode) => Native.RestoreConsoleMode(mode);

    /// <summary>
    /// Ожидание ввода с перерисовкой при изменении размера окна терминала.
    /// Если в течение timeoutMs ввода не было — возвращает Tick (для автообновления).
    /// </summary>
    public static InputEvent WaitInputOrResize(Action redraw, int timeoutMs = -1)
    {
        UiSize.Sync();
        var (lastWidth, lastHeight) = (UiSize.Width, UiSize.Height);
        var started = Environment.TickCount64;
        while (true)
        {
            if (Console.KeyAvailable)
            {
                var input = _vtInput ? ReadVtInput() : ReadLegacyInput();
                if (input.Kind == InputKind.Key)
                    _lastKeyEvent = $"{input.Key} '{ShowChar(input.Char)}'";
                if (input.Kind != InputKind.MouseIgnored)
                    return input;
            }

            var (width, height) = (Console.WindowWidth, Console.WindowHeight);
            if (width != lastWidth || height != lastHeight)
            {
                lastWidth = width;
                lastHeight = height;
                UiSize.Sync();
                redraw();
            }

            if (timeoutMs >= 0 && Environment.TickCount64 - started >= timeoutMs)
                return new InputEvent(InputKind.Tick, ConsoleKey.None, '\0', 0, 0);

            Thread.Sleep(30);
        }
    }

    // ---------- путь 1: VT-последовательности ----------

    private static InputEvent ReadVtInput()
    {
        var key = Console.ReadKey(intercept: true);

        if (key.KeyChar != '\x1b')
        {
            // В VT-режиме часть клавиш приходит без виртуального кода (VK=0,
            // ConsoleKey.None): Enter, буквы и т.п. — восстанавливаем по символу.
            var consoleKey = key.Key == ConsoleKey.None ? MapChar(key.KeyChar) : key.Key;
            return new InputEvent(InputKind.Key, consoleKey, key.KeyChar, 0, 0);
        }

        // одиночный ESC (без продолжения) — клавиша Escape
        if (!WaitAvailable() || !ReadChar(out var c2) || c2 != '[')
            return new InputEvent(InputKind.Key, ConsoleKey.Escape, '\x1b', 0, 0);

        if (!WaitAvailable() || !ReadChar(out var c3))
            return InputKind.MouseIgnored.Input();

        switch (c3)
        {
            case 'A': return KeyOf(ConsoleKey.UpArrow);
            case 'B': return KeyOf(ConsoleKey.DownArrow);
            case 'C': return KeyOf(ConsoleKey.RightArrow);
            case 'D': return KeyOf(ConsoleKey.LeftArrow);
            case 'H': return KeyOf(ConsoleKey.Home);
            case 'F': return KeyOf(ConsoleKey.End);
            case '<': return ReadSgrMouse();
            default:
                if (char.IsAsciiDigit(c3))
                    return ReadCsiNumber(c3);
                return InputKind.MouseIgnored.Input();
        }
    }

    /// <summary>CSI с номером и '~': 5~ PgUp, 6~ PgDn, 3~ Del, 1~/7~ Home, 4~/8~ End.</summary>
    private static InputEvent ReadCsiNumber(char firstDigit)
    {
        var value = firstDigit - '0';
        var c = '\0';
        while (WaitAvailable() && ReadChar(out c) && char.IsAsciiDigit(c))
            value = value * 10 + (c - '0');
        if (c != '~')
            return InputKind.MouseIgnored.Input();

        var key = value switch
        {
            1 or 7 => ConsoleKey.Home,
            4 or 8 => ConsoleKey.End,
            3 => ConsoleKey.Delete,
            5 => ConsoleKey.PageUp,
            6 => ConsoleKey.PageDown,
            _ => ConsoleKey.None,
        };
        return key == ConsoleKey.None ? InputKind.MouseIgnored.Input() : KeyOf(key);
    }

    /// <summary>SGR-мышь: '&lt;' уже прочитан; осталось "b;x;y" и 'M' (нажатие) или 'm' (отпускание).</summary>
    private static InputEvent ReadSgrMouse()
    {
        if (!ReadNumberUntil(';', out var button)) return InputKind.MouseIgnored.Input();
        if (!ReadNumberUntil(';', out var x)) return InputKind.MouseIgnored.Input();
        if (!ReadNumberUntil(out var last, out var y)) return InputKind.MouseIgnored.Input();

        _mouseEventsReceived++;
        if (last == 'm')
        {
            _lastMouseEvent = $"release b={button} x={x - 1} y={y - 1}";
            return InputKind.MouseIgnored.Input();
        }

        switch (button)
        {
            case 0:
                _lastMouseEvent = $"click x={x - 1} y={y - 1}";
                return new InputEvent(InputKind.MouseClick, ConsoleKey.None, '\0', x - 1, y - 1);
            case 64:
                _lastMouseEvent = "wheel up";
                return new InputEvent(InputKind.WheelUp, ConsoleKey.None, '\0', 0, 0);
            case 65:
                _lastMouseEvent = "wheel down";
                return new InputEvent(InputKind.WheelDown, ConsoleKey.None, '\0', 0, 0);
            default:
                _lastMouseEvent = $"ignored b={button}";
                return InputKind.MouseIgnored.Input();
        }
    }

    private static InputEvent KeyOf(ConsoleKey key) => new(InputKind.Key, key, '\0', 0, 0);

    private static string ShowChar(char ch) =>
        ch == '\0' ? "" : ch == '\r' ? "CR" : ch == '\n' ? "LF" : ch == '\x1b' ? "ESC" : $"\u2018{ch}\u2019 U+{((int)ch):X4}";

    /// <summary>Восстановление клавиши по символу для VT-ввода (коды ConsoleKey совпадают с ASCII).
    /// \b и \x7f — Backspace: многие терминалы шлют его как DEL (\x7f). Русская раскладка
    /// транслируется по физическому расположению (ЙЦУКЕН → QWERTY), чтобы хоткеи работали
    /// в обеих раскладках; сам символ при этом не меняется — текст вводится как набран.</summary>
    internal static ConsoleKey MapChar(char ch) => ch switch
    {
        '\r' or '\n' => ConsoleKey.Enter,
        '\b' or '\x7f' => ConsoleKey.Backspace,
        '\t' => ConsoleKey.Tab,
        ' ' => ConsoleKey.Spacebar,
        >= 'a' and <= 'z' => (ConsoleKey)('A' + (ch - 'a')),
        >= 'A' and <= 'Z' => (ConsoleKey)ch,
        >= '0' and <= '9' => (ConsoleKey)(48 + (ch - '0')), // ConsoleKey.D0 == 48
        >= 'а' and <= 'я' or >= 'А' and <= 'Я' => MapLayout(char.ToLowerInvariant(ch)),
        _ => ConsoleKey.None,
    };

    private static ConsoleKey MapLayout(char lower) => lower switch
    {
        'й' => ConsoleKey.Q, 'ц' => ConsoleKey.W, 'у' => ConsoleKey.E, 'к' => ConsoleKey.R,
        'е' => ConsoleKey.T, 'н' => ConsoleKey.Y, 'г' => ConsoleKey.U, 'ш' => ConsoleKey.I,
        'щ' => ConsoleKey.O, 'з' => ConsoleKey.P,
        'ф' => ConsoleKey.A, 'ы' => ConsoleKey.S, 'в' => ConsoleKey.D, 'а' => ConsoleKey.F,
        'п' => ConsoleKey.G, 'р' => ConsoleKey.H, 'о' => ConsoleKey.J, 'л' => ConsoleKey.K,
        'д' => ConsoleKey.L,
        'я' => ConsoleKey.Z, 'ч' => ConsoleKey.X, 'с' => ConsoleKey.C, 'м' => ConsoleKey.V,
        'и' => ConsoleKey.B, 'т' => ConsoleKey.N, 'ь' => ConsoleKey.M,
        _ => ConsoleKey.None,
    };

    private static bool WaitAvailable()
    {
        for (var attempt = 0; attempt < 10 && !Console.KeyAvailable; attempt++)
            Thread.Sleep(10);
        return Console.KeyAvailable;
    }

    private static bool ReadChar(out char ch)
    {
        ch = Console.ReadKey(intercept: true).KeyChar;
        return true;
    }

    private static bool ReadNumberUntil(char terminator, out int value)
    {
        if (!ReadNumberUntil(out var last, out value))
            return false;
        return last == terminator;
    }

    private static bool ReadNumberUntil(out char terminator, out int value)
    {
        value = 0;
        var any = false;
        var c = '\0';
        while (WaitAvailable() && ReadChar(out c) && char.IsAsciiDigit(c))
        {
            value = value * 10 + (c - '0');
            any = true;
        }
        terminator = c;
        return any;
    }

    // ---------- путь 2: Win32 MOUSE_EVENT (fallback) ----------

    private static InputEvent ReadLegacyInput()
    {
        while (TryReadMouseEvent(out var mouse))
        {
            if (mouse.Kind != InputKind.MouseIgnored)
                return mouse;
        }

        var key = Console.ReadKey(intercept: true);
        // русская раскладка: у букв не бывает виртуального кода — восстанавливаем хоткей по символу
        var consoleKey = key.Key == ConsoleKey.None ? MapChar(key.KeyChar) : key.Key;
        return new InputEvent(InputKind.Key, consoleKey, key.KeyChar, 0, 0);
    }

    private static bool TryReadMouseEvent(out InputEvent ev)
    {
        ev = default;
        if (!_mouseOkay)
            return false;

        if (!Native.PeekConsoleInput(out var record, out var hardFail))
        {
            if (hardFail)
                _mouseOkay = false;
            return false;
        }

        if (record.EventType != MOUSE_EVENT)
            return false;

        Native.ReadConsoleInputOne(out _);
        _mouseEventsReceived++;

        var flags = record.MouseEvent.EventFlags;
        if ((flags & MOUSE_WHEELED) != 0)
        {
            var delta = (short)(record.MouseEvent.ButtonState >> 16);
            _lastMouseEvent = $"wheel {(delta > 0 ? "up" : "down")} (Win32)";
            ev = new InputEvent(delta > 0 ? InputKind.WheelUp : InputKind.WheelDown,
                ConsoleKey.None, '\0',
                record.MouseEvent.Position.X, record.MouseEvent.Position.Y);
            return true;
        }

        if ((flags == 0 || flags == 2) && (record.MouseEvent.ButtonState & FROM_LEFT_1ST_BUTTON_PRESSED) != 0)
        {
            _lastMouseEvent = $"click x={record.MouseEvent.Position.X} y={record.MouseEvent.Position.Y} (Win32)";
            ev = new InputEvent(InputKind.MouseClick, ConsoleKey.None, '\0',
                record.MouseEvent.Position.X, record.MouseEvent.Position.Y);
            return true;
        }

        _lastMouseEvent = $"move/release (Win32) flags={flags}";
        ev = new InputEvent(InputKind.MouseIgnored, ConsoleKey.None, '\0', 0, 0);
        return true;
    }

    private static class Native
    {
        private const int STD_INPUT_HANDLE = -10;
        private const uint ENABLE_EXTENDED_FLAGS = 0x0080;
        private const uint ENABLE_MOUSE_INPUT = 0x0010;
        private const uint ENABLE_WINDOW_INPUT = 0x0008;
        private const uint ENABLE_QUICK_EDIT_MODE = 0x0040;
        private const uint ENABLE_VIRTUAL_TERMINAL_INPUT = 0x0200;

        [StructLayout(LayoutKind.Sequential)]
        public struct COORD
        {
            public short X;
            public short Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MouseEventRecord
        {
            public COORD Position;
            public uint ButtonState;
            public uint ControlKeyState;
            public uint EventFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT_RECORD
        {
            public ushort EventType;
            public ushort Pad;
            public MouseEventRecord MouseEvent;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool PeekConsoleInput(IntPtr consoleInput, INPUT_RECORD[] record, uint length, out uint read);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadConsoleInput(IntPtr consoleInput, INPUT_RECORD[] record, uint length, out uint read);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleMode(IntPtr handle, out uint mode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleMode(IntPtr handle, uint mode);

        public static bool GetConsoleMode(out uint mode) => GetConsoleMode(InputHandle, out mode);

        public static void SetConsoleMode(uint mode) => SetConsoleMode(InputHandle, mode);

        private static readonly IntPtr InputHandle = GetStdHandle(STD_INPUT_HANDLE);

        /// <summary>Включает мышь: VT-ввод (SGR-последовательности) + Win32-события, отключает QuickEdit.</summary>
        public static void EnableMouseInput(out uint savedMode, out bool ok, out bool vtEnabled)
        {
            savedMode = 0;
            vtEnabled = false;
            ok = GetConsoleMode(InputHandle, out var mode);
            if (!ok)
                return;
            savedMode = mode;
            vtEnabled = SetConsoleMode(InputHandle,
                (mode | ENABLE_EXTENDED_FLAGS | ENABLE_VIRTUAL_TERMINAL_INPUT | ENABLE_WINDOW_INPUT) & ~ENABLE_QUICK_EDIT_MODE);
            if (!vtEnabled)
                SetConsoleMode(InputHandle,
                    (mode | ENABLE_EXTENDED_FLAGS | ENABLE_MOUSE_INPUT | ENABLE_WINDOW_INPUT) & ~ENABLE_QUICK_EDIT_MODE);
        }

        public static void RestoreConsoleMode(uint mode)
        {
            if (mode != 0)
                SetConsoleMode(InputHandle, mode);
        }

        public static bool PeekConsoleInput(out INPUT_RECORD record, out bool hardFail)
        {
            record = default;
            var buffer = new INPUT_RECORD[1];
            if (!PeekConsoleInput(InputHandle, buffer, 1, out var read))
            {
                hardFail = Marshal.GetLastWin32Error() != 0;
                return false;
            }
            hardFail = false;
            if (read == 0)
                return false;
            record = buffer[0];
            return true;
        }

        public static void ReadConsoleInputOne(out INPUT_RECORD record)
        {
            record = default;
            var buffer = new INPUT_RECORD[1];
            ReadConsoleInput(InputHandle, buffer, 1, out _);
            record = buffer[0];
        }
    }
}

internal static class InputEventExtensions
{
    public static InputEvent Input(this InputKind kind) => new(kind, ConsoleKey.None, '\0', 0, 0);
}
