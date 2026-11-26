using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>Форматирование значений и тексты интерфейса.</summary>
internal static class UiText
{
    public static string FormatTime(string iso)
    {
        if (DateTime.TryParse(iso, out var value))
            return value.ToString("dd.MM HH:mm");
        return string.IsNullOrEmpty(iso) ? "-" : iso;
    }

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
        "Srvr" or "RAS" or "AgentStandardCall" => "Сервер",
        "user" => "Пользовательский",
        "system" => "Системный",
        "" => "-",
        _ => code,
    };

    public static string YesNo(string value, string yes = "да", string no = "-") =>
        string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase) ? yes : no;

    public static string OnOff(string value) =>
        string.Equals(value, "on", StringComparison.OrdinalIgnoreCase) ? "вкл" : "выкл";

    /// <summary>Килобайты → «123 МБ»; 0 → «—» (лимит не задан).</summary>
    public static string KbToSize(string kilobytes) =>
        long.TryParse(kilobytes, out var kb) && kb > 0 ? FormatBytes(kb * 1024) : "—";

    /// <summary>Нулевой или пустой GUID → «—», иначе первые 8 символов.</summary>
    public static string ShortGuid(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.All(c => c == '0' || c == '-'))
            return "—";
        return id.Length > 8 ? id[..8] : id;
    }

    public static string ValueOrDash(string value) => string.IsNullOrEmpty(value) ? "—" : value;

    /// <summary>Текст ошибки rac с подсказкой, если известна причина.</summary>
    public static string Explain(RacException ex)
    {
        if (ex.Message.Contains("Различаются версии", StringComparison.Ordinal))
            return ex.Message + "\n\nПодсказка: версия ras должна совпадать с версией сервера. Проверьте версию платформы в настройках кластера.";
        if (ex.Message.Contains("Недостаточно прав", StringComparison.OrdinalIgnoreCase))
            return ex.Message + "\n\nПодсказка: нужны права администратора информационной базы.";
        return ex.Message;
    }
}
