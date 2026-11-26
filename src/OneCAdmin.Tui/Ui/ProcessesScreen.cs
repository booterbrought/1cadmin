using OneCAdmin.Core.Models;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>Рабочие процессы кластера: состояние, память, нагрузка (просмотр).</summary>
internal sealed class ProcessesScreen : ListScreen<ProcessInfo>
{
    private static readonly DataTable.Column[] ProcessColumns =
    [
        new("", 1),
        new("Хост", 6),
        new("Порт", 5),
        new("PID", 6),
        new("Состояние", 11),
        new("Запущен", 11),
        new("Нагрузка", 8),
        new("Соединений", 10),
        new("Память", 7),
        new("Ср. вызов", 9),
        new("Ср. СУБД", 8),
    ];

    private readonly ClusterContext _ctx;

    public ProcessesScreen(ClusterContext ctx) => _ctx = ctx;

    protected override int AutoRefreshMs => 5000;
    protected override DataTable.Column[] Columns => ProcessColumns;
    protected override string Hint => "Enter — подробности · R — обновить · Esc — назад";
    protected override string EmptyText => "— нет рабочих процессов —";
    protected override string LoadingText => "Загрузка процессов…";
    protected override string ItemKey(ProcessInfo item) => item.Id;

    protected override string MakeTitle(int count) =>
        Theme.Header(_ctx.ClusterName) + Theme.Faint($"  › Рабочие процессы  — {count}");

    protected override List<ProcessInfo> LoadItems() =>
        _ctx.Provider.ListProcessesAsync(_ctx.ClusterId).GetAwaiter().GetResult()
            .OrderBy(p => p.Host).ThenBy(p => p.Port).ToList();

    protected override string[] ToRow(ProcessInfo p, bool selected) =>
    [
        selected ? "❯" : " ",
        p.Host,
        p.Port.ToString(),
        p.Pid.ToString(),
        p.IsRunning ? "работает" : "остановлен",
        UiText.FormatTime(p.StartedAt),
        $"{p.AvailablePerformance}%",
        p.Connections.ToString(),
        UiText.FormatBytes(p.MemorySize),
        p.Raw.GetValueOrDefault("avg-call-time", "-"),
        p.Raw.GetValueOrDefault("avg-db-call-time", "-"),
    ];

    protected override object? SortKey(ProcessInfo p, int column) => column switch
    {
        1 => p.Host,
        2 => (long)p.Port,
        3 => (long)p.Pid,
        4 => p.IsRunning,
        5 => p.StartedAt,
        6 => (long)p.AvailablePerformance,
        7 => (long)p.Connections,
        8 => p.MemorySize,
        9 => p.AvgCallTime,
        10 => p.AvgDbCallTime,
        _ => p.Host,
    };

    protected override void OnEnter(ProcessInfo process)
    {
        try
        {
            var info = _ctx.Provider.GetProcessInfoAsync(_ctx.ClusterId, process.Id).GetAwaiter().GetResult();
            var rows = info.Raw.Select(kv => (ProcessLabels.TryGetValue(kv.Key, out var label) ? label : kv.Key, UiText.ValueOrDash(kv.Value))).ToList();
            Show(new PropertiesDialog($"Рабочий процесс {process.Host}:{process.Port} (pid {process.Pid})", rows));
        }
        catch (RacException ex)
        {
            ShowError(ex);
        }
    }

    private static readonly Dictionary<string, string> ProcessLabels = new()
    {
        ["process"] = "Идентификатор",
        ["host"] = "Хост",
        ["port"] = "Порт",
        ["pid"] = "PID",
        ["is-enable"] = "Включён",
        ["running"] = "Работает",
        ["started-at"] = "Запущен",
        ["use"] = "Использование",
        ["available-perfomance"] = "Доступная производительность, %",
        ["capacity"] = "Вместимость",
        ["connections"] = "Соединений",
        ["memory-size"] = "Память, байт",
        ["memory-excess-time"] = "Время превышения памяти",
        ["selection-size"] = "Размер выборки, байт",
        ["avg-call-time"] = "Среднее время вызова",
        ["avg-db-call-time"] = "Среднее время вызова СУБД",
    };
}
