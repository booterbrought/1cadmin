using OneCAdmin.Core.Rac;
using Spectre.Console;

namespace OneCAdmin.Tui.Ui;

internal static class UiHelpers
{
    /// <summary>
    /// Диагностика клавиатуры/мыши в подсказке экранов — только при
    /// 1CADMIN_INPUT_DEBUG=1 (переменная окружения).
    /// </summary>
    public static string MouseDebug() =>
        Environment.GetEnvironmentVariable("1CADMIN_INPUT_DEBUG") == "1"
            ? " · " + Interactive.MouseDebugInfo
            : "";
    public static void ShowError(RacException ex)
    {
        ScreenBuffer.WithPrompts(() =>
        {
            var hint = ex.Message.Contains("Различаются версии", StringComparison.Ordinal)
                ? "\n\n[yellow]Подсказка: версия ras должна совпадать с версией сервера. Проверьте версию платформы в настройках кластера.[/]"
                : ex.Message.Contains("Недостаточно прав", StringComparison.Ordinal)
                    ? "\n\n[yellow]Подсказка: для свойств информационной базы нужны права администратора ИБ. Укажите их в настройках кластера («Изменить кластер»).[/]"
                    : "";
            AnsiConsole.Write(new Panel(new Markup($"[red]{Markup.Escape(ex.Message)}[/]{hint}"))
                .Header("[red]Ошибка[/]").Border(BoxBorder.Rounded));
            AnsiConsole.MarkupLine("[dim]Нажмите Enter…[/]");
            Console.ReadLine();
        });
    }

    public static void WaitEnter()
    {
        ScreenBuffer.WithPrompts(() =>
        {
            AnsiConsole.MarkupLine("[dim]Нажмите Enter…[/]");
            Console.ReadLine();
        });
    }

    public static string FormatTime(string iso)
    {
        if (DateTime.TryParse(iso, out var value))
            return value.ToString("dd.MM HH:mm");
        return string.IsNullOrEmpty(iso) ? "-" : iso;
    }

    /// <summary>Человекочитаемый размер: 1234 → «1,2 КБ», big → «МБ/ГБ».</summary>
    public static string FormatBytes(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / 1073741824.0:F2} ГБ",
        >= 1L << 20 => $"{bytes / 1048576.0:F1} МБ",
        >= 1L << 10 => $"{bytes / 1024.0:F0} КБ",
        > 0 => $"{bytes} Б",
        _ => "0",
    };

    /// <summary>Время в миллисекундах человекочитаемо: «850 мс», «12,4 с», «3 мин 05 с».</summary>
    public static string FormatDurationMs(long milliseconds) => milliseconds switch
    {
        <= 0 => "0",
        < 1000 => $"{milliseconds} мс",
        < 60_000 => $"{milliseconds / 1000.0:F1} с",
        _ => $"{milliseconds / 60000} мин {milliseconds % 60000 / 1000:00} с",
    };

    /// <summary>Тип сеанса по-русски из кода приложения (app-id) или поля session-type.</summary>
    public static string SessionTypeLabel(string code) => code switch
    {
        "1CV8" => "Толстый клиент",
        "1CV8C" => "Тонкий клиент",
        "1CV8S" => "Сервер",
        "Designer" or "CONFIGURATOR" => "Конфигуратор",
        "COMConnector" or "COMC" => "Внешнее соединение",
        "BackgroundJob" or "background" => "Фоновое задание",
        "SystemBackgroundJob" => "Системный фоновый",
        "WebServer" => "Веб-сервер",
        "Srvr" or "RAS" => "Сервер",
        "user" => "Пользовательский",
        "system" => "Системный",
        "" => "-",
        _ => code,
    };

    /// <summary>Обрезает строку до max символов с многоточием, чтобы строка таблицы не переносилась.</summary>
    public static string Trunc(string? text, int max)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        return text.Length <= max ? text : text[..(max - 1)] + "…";
    }

    /// <summary>Ячейка таблицы с подсветкой выбранной строки.</summary>
    public static string Cell(string text, bool selected)
    {
        var escaped = Markup.Escape(text);
        return selected ? $"[bold cyan]{escaped}[/]" : escaped;
    }
}
