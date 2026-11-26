using OneCAdmin.Core.Models;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Блокировки кластера (просмотр) и «режим обслуживания» — установка/снятие блокировки
/// начала сеансов базы с сообщением и кодом разрешения.
/// </summary>
internal class LocksScreen : ListScreen<EntityInfo>
{
    private static readonly DataTable.Column[] LockColumns =
    [
        new("", 1),
        new("База / описание", 16, Flex: true),
        new("Соединение", 10),
        new("Сеанс", 10),
        new("Установлена", 11),
    ];

    private static readonly (string Key, string Label)[] LockLabels =
    [
        ("object", "Объект"),
        ("infobase", "Информационная база"),
        ("connection", "Соединение"),
        ("session", "Сеанс"),
        ("locked", "Установлена"),
        ("descr", "Описание"),
    ];

    private readonly ClusterContext _ctx;

    public LocksScreen(ClusterContext ctx) => _ctx = ctx;

    protected override int AutoRefreshMs => 5000;
    protected override DataTable.Column[] Columns => LockColumns;
    protected override string Hint => "Enter — подробности · M — режим обслуживания · R — обновить · Esc — назад";
    protected override string EmptyText => "— нет блокировок —";
    protected override string LoadingText => "Загрузка блокировок…";

    protected override string MakeTitle(int count) =>
        Theme.Header(_ctx.ClusterName) + Theme.Faint($"  › Блокировки  — {count}");

    protected override string ItemKey(EntityInfo item) => item.Get("object") + item.Get("session") + item.Get("connection");

    protected override List<EntityInfo> LoadItems()
    {
        var locks = _ctx.Provider.ListLocksAsync(_ctx.ClusterId).GetAwaiter().GetResult().ToList();
        _ctx.RefreshInfobaseNames();
        // блокировки баз вперёд, служебные блокировки менеджера — в конец
        return locks
            .OrderBy(l => UiText.ShortGuid(l.Get("object")) == "—" ? 1 : 0)
            .ThenByDescending(l => l.Get("locked"))
            .ToList();
    }

    protected override string[] ToRow(EntityInfo l, bool selected) =>
    [
        selected ? "❯" : " ",
        MainText(l),
        UiText.ShortGuid(l.Get("connection")),
        UiText.ShortGuid(l.Get("session")),
        UiText.FormatTime(l.Get("locked")),
    ];

    /// <summary>
    /// Главное в строке — описание блокировки: в 8.3.24+ rac в lock list не отдаёт
    /// объект и пишет описание вида «Соединение(retail23,db1,…)». Для старых версий —
    /// имя базы по object, иначе служебная блокировка.
    /// </summary>
    private string MainText(EntityInfo l)
    {
        var descr = RacOutputParser.Unquote(l.Get("descr"));
        if (descr.Length > 0)
            return descr;
        return UiText.ShortGuid(l.Get("object")) == "—" ? "(служебная)" : _ctx.InfobaseName(l.Get("object"));
    }

    /// <summary>object в подробностях: настоящий GUID или «—» (8.3.24+ отдаёт нулевой GUID).</summary>
    private static string ObjectValue(string key, EntityInfo item) =>
        key == "object" && UiText.ShortGuid(item.Get("object")) != "—"
            ? RacOutputParser.Unquote(item.Get("object"))
            : UiText.ValueOrDash(key == "object" ? "" : item.Get(key));

    protected override object? SortKey(EntityInfo l, int column) => column switch
    {
        1 => MainText(l),
        2 => l.Get("connection"),
        3 => l.Get("session"),
        4 => l.Get("locked"),
        _ => l.Get("locked"),
    };

    protected override void OnEnter(EntityInfo item)
    {
        var rows = LockLabels
            .Where(pair => item.Raw.ContainsKey(pair.Key))
            .Select(pair => (pair.Label, ObjectValue(pair.Key, item)))
            .ToList();
        foreach (var (key, value) in item.Raw.Where(kv => LockLabels.All(pair => pair.Key != kv.Key)))
            rows.Add((key, UiText.ValueOrDash(value)));
        Show(new PropertiesDialog("Блокировка", rows));
    }

    protected override void OnKey(InputEvent input, EntityInfo? current)
    {
        if (input.Key == ConsoleKey.M)
        {
            var infobaseId = current is not null && UiText.ShortGuid(current.Get("object")) != "—" ? current.Get("object") : null;
            MaintenanceWizard.Run(_ctx, RenderFrame, Painter.Paint, infobaseId);
            Painter.Invalidate();
            Reload(quiet: true);
        }
    }
}
