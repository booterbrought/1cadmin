using OneCAdmin.Core.Models;

namespace OneCAdmin.Tui.Ui;

/// <summary>Меню кластера: разделы администрирования в рамке с бирюзовым акцентом.</summary>
internal sealed class HubScreen
{
    private sealed record Item(string Title, string Description, Action? Action);

    private readonly ClusterContext _ctx;
    private readonly ScreenPainter _painter = new();
    private List<Item> _items = new();
    private int _selected;

    private const int BoxLeft = 0;
    private const int FirstItemLine = 3; // заголовок, пустая строка, верх рамки

    public HubScreen(ClusterContext ctx)
    {
        _ctx = ctx;
        _items =
        [
            new("Сеансы", "кто и в каких базах работает — снять сеанс", () => new SessionsScreen(_ctx).Run()),
            new("Соединения", "соединения рабочих процессов — разорвать", () => new ConnectionsScreen(_ctx).Run()),
            new("Блокировки", "активные блокировки и режим обслуживания", () => new LocksScreen(_ctx).Run()),
            new("Информационные базы", "свойства баз, сеансы, обслуживание", () => new InfobasesScreen(_ctx).Run()),
            new("Рабочие процессы", "состояние rphost, память, нагрузка", () => new ProcessesScreen(_ctx).Run()),
            new("Рабочие серверы", "параметры серверов кластера", () => new ServersScreen(_ctx).Run()),
            new("Параметры кластера", "настройки кластера", EditCluster),
            new("← Назад", "к списку кластеров", null),
        ];
    }

    public void Run()
    {
        while (true)
        {
            _painter.Paint(Render());
            var input = Interactive.WaitInputOrResize(() => { _painter.Invalidate(); _painter.Paint(Render()); });

            if (input.Kind == InputKind.MouseIgnored || input.Kind == InputKind.Tick)
                continue;
            if (input.Kind is InputKind.WheelUp or InputKind.WheelDown)
            {
                _selected = Math.Clamp(_selected + (input.Kind == InputKind.WheelUp ? -1 : 1), 0, _items.Count - 1);
                continue;
            }
            if (input.Kind == InputKind.MouseClick)
            {
                var index = input.MouseY - FirstItemLine;
                if (input.MouseX >= BoxLeft && index >= 0 && index < _items.Count)
                {
                    _selected = index;
                    if (!Activate(_items[index]))
                        return;
                }
                continue;
            }

            switch (input.Key)
            {
                case ConsoleKey.UpArrow:
                    _selected = (_selected - 1 + _items.Count) % _items.Count;
                    break;
                case ConsoleKey.DownArrow:
                    _selected = (_selected + 1) % _items.Count;
                    break;
                case ConsoleKey.Enter:
                    if (!Activate(_items[_selected]))
                        return;
                    break;
                case ConsoleKey.Escape:
                case ConsoleKey.Backspace:
                case ConsoleKey.LeftArrow:
                    return;
            }
        }
    }

    /// <summary>false — выход из меню.</summary>
    private bool Activate(Item item)
    {
        if (item.Action is null)
            return false;
        item.Action();
        _painter.Invalidate();
        return true;
    }

    internal string Render()
    {
        var lines = new List<string>();
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var text = $"{item.Title,-20}{item.Description}";
            lines.Add(i == _selected ? Theme.Selected("❯ " + text) : Theme.Fg(Theme.Text, "  " + item.Title.PadRight(20)) + Theme.Faint(item.Description));
        }
        lines.Add("");
        lines.Add(Theme.Faint("↑↓ — выбор · Enter — открыть · Esc — назад"));

        var header = Theme.Header("◆ " + _ctx.ClusterName) +
                     Theme.Faint($"   {_ctx.Connection.AgentHost}:{_ctx.Connection.AgentPort} · платформа {_ctx.Platform}");
        var width = Math.Min(68, UiSize.Width - 1);
        return header + "\n\n" + string.Join("\n", Box.Render("Кластер", lines, width, Theme.Accent));
    }

    private void EditCluster() =>
        new PropertiesScreen($"Кластер {_ctx.ClusterName}", Specs.Cluster,
            () => _ctx.Provider.GetClusterInfoAsync(_ctx.ClusterId).GetAwaiter().GetResult().Raw,
            (key, value) => _ctx.Provider.UpdateClusterAsync(_ctx.ClusterId,
                new Dictionary<string, string> { [key] = value }).GetAwaiter().GetResult())
            .Run();
}
