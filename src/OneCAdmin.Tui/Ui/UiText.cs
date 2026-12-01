using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>Форматирование значений и тексты интерфейса.</summary>
internal static class UiText
{
    /// <summary>Ошибка несовпадения версии ras с версией кластера — повод подобрать
    /// платформу заново (сервер мог обновиться; сохранённая версия больше не годится).
    /// Текст из ras («Различаются версии клиента и сервера (8.3.27 - 8.3.17)»).</summary>
    public static bool IsVersionMismatch(string message) =>
        message.Contains("Различаются версии", StringComparison.Ordinal);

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

    // ---------- человеческие имена и форматы полей rac для диалогов-свойств ----------

    private static readonly Dictionary<string, string> FieldLabels = new()
    {
        ["session"] = "Идентификатор сеанса",
        ["session-id"] = "Номер сеанса",
        ["user-name"] = "Пользователь",
        ["infobase"] = "Информационная база",
        ["host"] = "Хост",
        ["app-id"] = "Приложение",
        ["application"] = "Приложение",
        ["session-type"] = "Тип сеанса",
        ["started-at"] = "Начат",
        ["last-active-at"] = "Последняя активность",
        ["connected-at"] = "Подключено",
        ["hibernate"] = "Спящий режим",
        ["blocked-by-dbms"] = "Ожидание СУБД",
        ["blocked-by-ls"] = "Ожидание менеджера (LS)",
        ["memory-total"] = "Память",
        ["dbms-bytes-all"] = "Передано из СУБД",
        ["duration-all-dbms"] = "Время захвата СУБД (всего)",
        ["duration-current-dbms"] = "Время захвата СУБД (вызов)",
        ["locale"] = "Локаль",
        ["client-host"] = "Клиент",
        ["process"] = "Идентификатор процесса",
        ["conn-id"] = "Номер соединения",
        ["connection"] = "Идентификатор соединения",
        ["object"] = "Объект",
        ["locked"] = "Установлена",
        ["descr"] = "Описание",
        ["port"] = "Порт",
        ["pid"] = "PID",
        ["is-enable"] = "Включён",
        ["running"] = "Работает",
        ["use"] = "Использование",
        ["available-perfomance"] = "Доступная производительность, %",
        ["capacity"] = "Вместимость",
        ["connections"] = "Соединений",
        ["memory-size"] = "Память",
        ["memory-excess-time"] = "Время превышения памяти",
        ["selection-size"] = "Размер выборки",
        ["avg-call-time"] = "Среднее время вызова, с",
        ["avg-db-call-time"] = "Среднее время вызова СУБД, с",
    };

    /// <summary>Человеческое имя поля rac (или сам ключ, если поле незнакомое).</summary>
    public static string KnownLabel(string key) => FieldLabels.TryGetValue(key, out var label) ? label : key;

    /// <summary>Человекочитаемое значение поля rac (даты, байты, длительности).</summary>
    public static string FormatField(string key, string value) => key switch
    {
        "started-at" or "last-active-at" or "connected-at" or "locked" => FormatTime(value),
        "memory-total" or "dbms-bytes-all" or "memory-size" or "selection-size" =>
            long.TryParse(value, out var bytes) ? FormatBytes(bytes) : value,
        "duration-all-dbms" or "duration-current-dbms" or "blocked-by-dbms" or "blocked-by-ls" or "memory-excess-time" =>
            long.TryParse(value, out var ms) ? FormatDurationMs(ms) : value,
        "hibernate" => YesNo(value, "да", "нет"),
        _ => value,
    };

    /// <summary>Добавляет секцию «Прочее» с полями rac, не покрытыми экраном.</summary>
    public static void AppendExtraFields(List<PropertiesDialog.Row> rows,
        IReadOnlyDictionary<string, string> raw, IReadOnlySet<string> covered)
    {
        var extra = raw.Where(kv => !covered.Contains(kv.Key) && !string.IsNullOrEmpty(kv.Value)).ToList();
        if (extra.Count == 0)
            return;
        rows.Add(PropertiesDialog.Row.Section("Прочее"));
        foreach (var kv in extra)
            rows.Add(PropertiesDialog.Row.Field(KnownLabel(kv.Key), FormatField(kv.Key, kv.Value)));
    }

    /// <summary>Глиф вертикального скроллбара для строки rail: бегунок (█) акцентом на тусклой дорожке (│).</summary>
    public static string ScrollRailGlyph(int total, int top, int visible, int railLines, int row)
    {
        if (total <= visible)
            return Theme.Faint("│");
        var thumb = Math.Clamp((int)Math.Round((double)railLines * visible / total), 1, railLines);
        var maxPos = railLines - thumb;
        var pos = (int)Math.Round((double)top / Math.Max(1, total - visible) * maxPos);
        pos = Math.Clamp(pos, 0, maxPos);
        return row >= pos && row < pos + thumb ? Theme.Header("█") : Theme.Faint("│");
    }
}
