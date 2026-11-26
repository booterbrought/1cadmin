using System.Text;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Построчный дифф-рендер: сравнивает новый кадр с предыдущим и обновляет только
/// изменившиеся строки. Полная очистка — при первом кадре, ресайзе или
/// Invalidate() (после диалогов). Кадр дополняется до полной высоты окна,
/// таблица растягивается на всю ширину — окно занято целиком и не прокручивается.
/// </summary>
internal sealed class ScreenPainter
{
    // Paint вызывается и из потока-спиннера во время блокирующей загрузки
    private readonly object _lock = new();

    private string[] _lines = Array.Empty<string>();
    private int _lastWidth;
    private int _lastHeight;
    private bool _full = true;

    /// <summary>Принудительная полная перерисовка (после спиннеров, диалогов, промптов).</summary>
    public void Invalidate() => _full = true;

    public void Paint(string frame)
    {
        lock (_lock)
        {
            var width = UiSize.Width;
            var height = UiSize.Height;
            // последнюю строку окна не занимаем — иначе conhost прокрутит экран
            var targetLines = Math.Max(1, height - 1);

            var raw = frame.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            var lines = new string[targetLines];
            for (var i = 0; i < targetLines; i++)
            {
                // страховка: строка длиннее окна перенеслась бы и сломала всю раскладку
                var line = i < raw.Length ? raw[i] : "";
                lines[i] = AnsiText.VisibleLength(line) > width - 1 ? AnsiText.Trunc(line, width - 1) : line;
            }

            var full = _full || width != _lastWidth || height != _lastHeight;
            var builder = new StringBuilder("\x1b[?25l");
            if (full)
                builder.Append("\x1b[2J\x1b[H");

            for (var i = 0; i < lines.Length; i++)
            {
                if (!full && i < _lines.Length && _lines[i] == lines[i])
                    continue;
                builder.Append("\x1b[").Append(i + 1).Append(";1H")
                       .Append(lines[i])
                       .Append("\x1b[0m\x1b[K");
            }

            Console.Out.Write(builder.ToString());
            _lines = lines;
            _lastWidth = width;
            _lastHeight = height;
            _full = false;
        }
    }
}
