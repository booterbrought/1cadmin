using OneCAdmin.Core;
using OneCAdmin.Core.Configuration;
using OneCAdmin.Core.Models;
using OneCAdmin.Core.Platform;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>Главный экран: список кластеров, добавление/изменение/удаление, вход в кластер.</summary>
internal sealed class ClustersScreen : ListScreen<ClusterConnection>
{
    private static readonly DataTable.Column[] ClusterColumns =
    [
        new("", 1),
        new("Кластер", 10, Flex: true),
        new("Агент", 14),
        new("Платформа", 9),
        new("Администратор ИБ", 10),
    ];

    private readonly AppConfig _config;
    private readonly IReadOnlyList<PlatformInstallation> _platforms;

    public ClustersScreen(AppConfig config, IReadOnlyList<PlatformInstallation> platforms)
    {
        _config = config;
        _platforms = platforms;
    }

    public override void Run()
    {
        if (_config.Clusters.Count == 0)
            EditCluster(null);
        base.Run();
    }

    protected override DataTable.Column[] Columns => ClusterColumns;
    protected override string Hint => "[Enter] — открыть · [A] — добавить · [E] — изменить · [D] — удалить · [Q] — выход";
    protected override string EmptyText => "— нет кластеров: нажмите A —";
    protected override string LoadingText => "";
    protected override string ItemKey(ClusterConnection c) => c.Name + "|" + c.AgentHost + "|" + c.AgentPort;

    protected override string ScreenName => "Кластеры";

    protected override string MakeTitle(int count) =>
        Theme.Header("◆ 1cAdmin") + Theme.Faint($"   кластеры  — {count}");

    protected override List<ClusterConnection> LoadItems() => _config.Clusters.ToList();

    protected override string[] ToRow(ClusterConnection c, bool selected) =>
    [
        selected ? "❯" : " ",
        c.Name,
        $"{c.AgentHost}:{c.AgentPort}",
        c.PlatformVersion.Length == 0 ? "авто" : c.PlatformVersion,
        c.InfobaseUser ?? "—",
    ];

    protected override object? SortKey(ClusterConnection c, int column) => column switch
    {
        1 => c.Name,
        2 => c.AgentHost,
        3 => c.PlatformVersion,
        4 => c.InfobaseUser ?? "",
        _ => c.Name,
    };

    protected override void OnEnter(ClusterConnection item) => OpenCluster(item);

    protected override bool OnEscape() => false;

    protected override void OnKey(InputEvent input, ClusterConnection? current)
    {
        switch (input.Key)
        {
            case ConsoleKey.A:
            case ConsoleKey.Insert:
                EditCluster(null);
                break;
            case ConsoleKey.E:
            case ConsoleKey.F2:
                if (current is not null)
                    EditCluster(current);
                break;
            case ConsoleKey.D:
            case ConsoleKey.Delete:
                if (current is not null)
                    DeleteCluster(current);
                break;
            case ConsoleKey.Q:
                Quit();
                break;
        }
    }

    private void OpenCluster(ClusterConnection connection)
    {
        try
        {
            OpenClusterCore(connection);
        }
        finally
        {
            // выход из кластера или ошибка: не оставлять в статусе «Подключение к кластеру…»
            ClearStatus();
        }
    }

    private void OpenClusterCore(ClusterConnection connection)
    {
        var platform = _platforms.FirstOrDefault(p => p.ToString() == connection.PlatformVersion);
        if (platform is null)
        {
            ShowStatus("Определяем версию платформы сервера…");
            platform = RacVersionProbe.Probe(connection, _platforms);
            if (platform is null)
            {
                ShowMessage("Не удалось подключиться",
                    $"Ни одна установленная платформа не подошла к агенту {connection.AgentHost}:{connection.AgentPort}.\n\n" +
                    "Проверьте адрес и доступность порта, права администратора кластера (E — изменить).",
                    DialogKind.Danger);
                return;
            }
            // запоминаем найденную версию, чтобы не подбирать её при каждом входе
            connection = SavePlatformVersion(connection, platform);
        }

        ShowStatus("Подключение к кластеру…");
        var ctx = new ClusterContext(connection, platform, updated => Replace(connection, updated));
        try
        {
            var clusters = ctx.Provider.ListClustersAsync().GetAwaiter().GetResult();
            if (clusters.Count == 0)
            {
                ShowMessage("Нет кластеров", "Агент не вернул ни одного кластера.", DialogKind.Warning);
                ctx.Provider.Dispose();
                return;
            }
            ctx.ClusterId = clusters[0].Id;
            ctx.ClusterName = clusters[0].Name;
        }
        catch (RacException ex) when (UiText.IsVersionMismatch(ex.Message))
        {
            // сервер обновился — сохранённая версия ras больше не подходит: подбираем заново
            ctx.Provider.Dispose();
            ShowStatus("Версия сервера изменилась — подбираем платформу заново…");
            platform = RacVersionProbe.Probe(connection, _platforms);
            if (platform is null)
            {
                ShowError(ex);
                return;
            }
            connection = SavePlatformVersion(connection, platform);
            OpenClusterCore(connection);   // повторная попытка уже с новой версией
            return;
        }
        catch (RacException ex)
        {
            ShowError(ex);
            ctx.Provider.Dispose();
            return;
        }

        new HubScreen(ctx).Run();
        ctx.Provider.Dispose();
        Painter.Invalidate();
    }

    /// <summary>Запоминает подобранную версию в конфиге и возвращает соединение с ней.</summary>
    private ClusterConnection SavePlatformVersion(ClusterConnection connection, PlatformInstallation platform)
    {
        var updated = connection with { PlatformVersion = platform.ToString() };
        Replace(connection, updated);
        return updated;
    }

    private void Replace(ClusterConnection original, ClusterConnection updated)
    {
        var index = _config.Clusters.FindIndex(c => ReferenceEquals(c, original));
        if (index < 0)
            index = _config.Clusters.FindIndex(c => c.Name == original.Name && c.AgentHost == original.AgentHost && c.AgentPort == original.AgentPort);
        if (index >= 0)
            _config.Clusters[index] = updated;
        else
            _config.Clusters.Add(updated);
        ConfigStore.Save(_config);
    }

    private void EditCluster(ClusterConnection? existing)
    {
        string Ask(string title, string label, string value, bool secret = false, bool numeric = false, bool required = false)
        {
            var dialog = new TextInputDialog(title, label, value)
            {
                Secret = secret,
                Help = numeric ? "Должно быть целое число" : null,
                Validate = text => numeric && !int.TryParse(text, out _) ? "Должно быть целое число"
                    : required && text.Trim().Length == 0 ? "Не может быть пустым"
                    : null,
            };
            Show(dialog);
            return dialog.Result ?? "";
        }

        const string title = "Настройка кластера";

        var name = Ask(title, "Название кластера", existing?.Name ?? "", required: true);
        if (name.Length == 0) return;
        var host = Ask(title, "Адрес агента кластера (хост)", existing?.AgentHost ?? "", required: true);
        if (host.Length == 0) return;
        var port = Ask(title, "Порт агента кластера", (existing?.AgentPort ?? 1540).ToString(), numeric: true, required: true);
        if (port.Length == 0) return;

        var versions = _platforms.Select(p => p.ToString()).ToList();
        var platformItems = new List<SelectDialog<string>.Item> { new("", "определить автоматически") };
        platformItems.AddRange(versions.Select(v => new SelectDialog<string>.Item(v, v)));
        var preselect = existing is null || existing.PlatformVersion.Length == 0 ? 0 : Math.Clamp(versions.IndexOf(existing.PlatformVersion) + 1, 0, platformItems.Count - 1);
        var platformDialog = new SelectDialog<string>(title, "Версия платформы сервера (ras должен совпадать с версией кластера)", platformItems, 10, preselect);
        Show(platformDialog);
        if (platformDialog.Result is null)
            return;

        var user = Ask(title, "Пользователь кластера (пусто — не требуется)", existing?.ClusterUser ?? "");
        var password = user.Length == 0 ? "" : Ask(title, "Пароль кластера", existing?.ClusterPassword ?? "", secret: true);
        var ibUser = Ask(title, "Администратор информационной базы (пусто — не задан)", existing?.InfobaseUser ?? "");
        var ibPassword = ibUser.Length == 0 ? "" : Ask(title, "Пароль администратора ИБ", existing?.InfobasePassword ?? "", secret: true);

        var updated = new ClusterConnection
        {
            Name = name.Trim(),
            AgentHost = host.Trim(),
            AgentPort = int.Parse(port),
            PlatformVersion = platformDialog.Result,
            ClusterUser = user.Trim().Length == 0 ? null : user.Trim(),
            ClusterPassword = password.Length == 0 ? null : password,
            InfobaseUser = ibUser.Trim().Length == 0 ? null : ibUser.Trim(),
            InfobasePassword = ibPassword.Length == 0 ? null : ibPassword,
        };

        if (existing is not null)
            Replace(existing, updated);
        else
        {
            _config.Clusters.Add(updated);
            ConfigStore.Save(_config);
        }
        Selected = Math.Max(0, _config.Clusters.Count - 1);
        Reload(quiet: true);
    }

    private void DeleteCluster(ClusterConnection cluster)
    {
        var confirm = new ConfirmDialog("Удалить кластер?",
            $"Удалить «{cluster.Name}» ({cluster.AgentHost}:{cluster.AgentPort}) из списка?\nСам кластер 1С и его настройки не затрагиваются.",
            DialogKind.Danger, "Удалить", "Отмена");
        Show(confirm);
        if (!confirm.Result)
            return;
        _config.Clusters.Remove(cluster);
        ConfigStore.Save(_config);
        Status($"✓ кластер «{cluster.Name}» удалён из списка", 4000);
        Reload(quiet: true);
    }
}
