using OneCAdmin.Core.Models;

namespace OneCAdmin.Tui.Ui;

/// <summary>Описания полей сущностей для редактора свойств: подписи, редактируемость, варианты.</summary>
internal static class Specs
{
    private static readonly (string, string)[] OnOff = [("on", "включено"), ("off", "выключено")];

    public static readonly PropertiesScreen.Spec[] Infobase =
    [
        new("infobase", "Идентификатор"),
        new("name", "Имя базы"),
        new("descr", "Описание", Editable: true),
        new("dbms", "Тип СУБД", Editable: true, Choices:
        [
            ("MSSQLServer", "MS SQL Server"),
            ("PostgreSQL", "PostgreSQL"),
            ("IBMDB2", "IBM DB2"),
            ("OracleDatabase", "Oracle Database"),
        ]),
        new("db-server", "Сервер БД", Editable: true),
        new("db-name", "Имя базы данных", Editable: true),
        new("db-user", "Пользователь БД", Editable: true),
        new("db-pwd", "Пароль БД", Editable: true, Secret: true),
        new("locale", "Локаль (язык)"),
        new("security-level", "Защита соединений"),
        new("sessions-deny", "Блокировка начала сеансов", Editable: true, Choices: OnOff),
        new("scheduled-jobs-deny", "Блокировка регламентных заданий", Editable: true, Choices: OnOff),
        new("license-distribution", "Выдача лицензий сервером", Editable: true, Choices: [("allow", "разрешена"), ("deny", "запрещена")]),
        new("permission-code", "Код разрешения при блокировке", Editable: true),
        new("denied-message", "Сообщение при блокировке сеансов", Editable: true),
        new("denied-from", "Блокировка сеансов — с"),
        new("denied-to", "Блокировка сеансов — по"),
        new("denied-parameter", "Параметр блокировки сеансов"),
    ];

    public static readonly PropertiesScreen.Spec[] Server =
    [
        new("server", "Идентификатор"),
        new("name", "Имя сервера"),
        new("agent-host", "Хост агента"),
        new("agent-port", "Порт агента"),
        new("cluster-port", "Порт главного менеджера"),
        new("using", "Роль в кластере", Editable: true, Choices: [("main", "центральный сервер"), ("normal", "обычный сервер")]),
        new("port-range", "Диапазон портов", Editable: true),
        new("infobases-limit", "Лимит информационных баз на процесс", Editable: true, Numeric: true),
        new("connections-limit", "Лимит соединений на процесс", Editable: true, Numeric: true),
        new("memory-limit", "Предел памяти рабочих процессов, КБ", Editable: true, Numeric: true),
        new("dedicate-managers", "Размещение менеджеров сервисов", Editable: true, Choices: [("none", "в одном менеджере"), ("all", "в отдельных менеджерах")]),
        new("safe-working-processes-memory-limit", "Безопасный объём памяти рабочих процессов, байт", Editable: true, Numeric: true),
        new("safe-call-memory-limit", "Безопасный расход памяти за вызов, байт", Editable: true, Numeric: true),
        new("critical-total-memory", "Критический объём памяти процессов, байт", Editable: true, Numeric: true),
        new("temporary-allowed-total-memory", "Допустимый объём памяти процессов, байт", Editable: true, Numeric: true),
        new("temporary-allowed-total-memory-time-limit", "Предел превышения допустимой памяти, с", Editable: true, Numeric: true),
        new("restart-schedule", "Расписание перезапуска", Editable: true),
    ];

    public static readonly PropertiesScreen.Spec[] Cluster =
    [
        new("cluster", "Идентификатор"),
        new("host", "Хост главного менеджера"),
        new("port", "Порт главного менеджера"),
        new("name", "Имя кластера", Editable: true),
        new("expiration-timeout", "Интервал завершения бездействующих процессов, с", Editable: true, Numeric: true),
        new("lifetime-limit", "Максимальное время жизни рабочего процесса, с (0 — не ограничено)", Editable: true, Numeric: true),
        new("max-memory-size", "Максимальный объём памяти рабочего процесса, КБ (0 — не ограничено)", Editable: true, Numeric: true),
        new("max-memory-time-limit", "Время превышения максимального объёма памяти, с", Editable: true, Numeric: true),
        new("security-level", "Уровень безопасности соединений", Editable: true, Choices: [("0", "0 — не защищённые"), ("1", "1 — защищаемые при установке"), ("2", "2 — защищённые постоянно")]),
        new("session-fault-tolerance-level", "Уровень отказоустойчивости", Editable: true, Numeric: true),
        new("load-balancing-mode", "Режим распределения нагрузки", Editable: true, Choices: [("performance", "по производительности"), ("memory", "по памяти")]),
        new("errors-count-threshold", "Порог количества ошибок, %", Editable: true, Numeric: true),
        new("kill-problem-processes", "Принудительное завершение проблемных процессов", Editable: true, Choices: [("1", "да"), ("0", "нет")]),
        new("kill-by-memory-with-dump", "Снимать дамп при завершении по памяти", Editable: true, Choices: [("1", "да"), ("0", "нет")]),
        new("allow-access-right-audit-events-recording", "Запись событий аудита прав доступа", Editable: true, Choices: [("1", "да"), ("0", "нет")]),
        // параметры новых платформ: rac старших версий их просто не вернёт, и строки не появятся
        new("ping-period", "Период пинга серверов кластера, мс", Editable: true, Numeric: true),
        new("ping-timeout", "Таймаут пинга серверов кластера, мс", Editable: true, Numeric: true),
        new("restart-schedule", "Расписание перезапуска рабочих процессов", Editable: true),
    ];
}
