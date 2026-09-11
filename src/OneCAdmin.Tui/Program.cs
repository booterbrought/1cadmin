using OneCAdmin.Core;
using OneCAdmin.Core.Configuration;
using OneCAdmin.Core.Models;
using OneCAdmin.Core.Platform;
using OneCAdmin.Core.Rac;
using OneCAdmin.Tui.Ui;
using Spectre.Console;
using static OneCAdmin.Tui.Ui.UiHelpers;

namespace OneCAdmin.Tui;

internal static class Program
{
    private static void Main()
    {
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Это интерактивное TUI-приложение — запустите его в терминале без перенаправления ввода (dotnet run --project src/OneCAdmin.Tui).");
            return;
        }

        // Кириллица: и вывод, и ввод консоли должны быть в UTF-8
        // (вывод rac.exe декодируется отдельно, см. RacClient).
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.InputEncoding = System.Text.Encoding.UTF8;
        Ui.ScreenBuffer.EnableVirtualTerminal();

        // Исходный режим консоли: лечим VT-ввод, оставшийся от незавершённого
        // прошлого запуска, и гарантируем восстановление при выходе.
        Ui.Interactive.CaptureBaseMode();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Ui.Interactive.RestoreBaseMode();
            Environment.Exit(0);
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Ui.Interactive.RestoreBaseMode();

        var platforms = PlatformInstallation.Discover();
        if (platforms.Count == 0)
        {
            AnsiConsole.MarkupLine("[red]Не найдено ни одной установленной платформы 1С (нужен rac.exe/ras.exe).[/]");
            return;
        }

        var config = ConfigStore.Load();
        while (config.Clusters.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]Список кластеров пуст — добавьте первый кластер.[/]");
            if (TryEditCluster(null, platforms, out var added))
            {
                config.Clusters.Add(added!);
                ConfigStore.Save(config);
            }
            else
            {
                return;
            }
        }

        while (true)
        {
            var choices = new List<string>();
            choices.AddRange(config.Clusters.Select(DescribeCluster));
            choices.Add("[green]+ Добавить кластер[/]");
            choices.Add("[yellow]Изменить кластер…[/]");
            choices.Add("[red]Удалить кластер…[/]");
            choices.Add("[red]Выход[/]");

            var selected = AnsiConsole.Prompt(
                new SelectionPrompt<string>().Title("Кластеры:").AddChoices(choices));

            if (selected == "[red]Выход[/]")
                return;

            if (selected == "[green]+ Добавить кластер[/]")
            {
                if (TryEditCluster(null, platforms, out var added))
                {
                    config.Clusters.Add(added!);
                    ConfigStore.Save(config);
                }
                continue;
            }

            if (selected == "[yellow]Изменить кластер…[/]")
            {
                var index = PickClusterIndex(config, "Какой кластер изменить?");
                if (index >= 0 && TryEditCluster(config.Clusters[index], platforms, out var updated))
                {
                    config.Clusters[index] = updated!;
                    ConfigStore.Save(config);
                    AnsiConsole.MarkupLine("[green]Кластер обновлён.[/]");
                }
                continue;
            }

            if (selected == "[red]Удалить кластер…[/]")
            {
                var index = PickClusterIndex(config, "Какой кластер удалить?");
                if (index >= 0 && AnsiConsole.Confirm(
                        $"Удалить «{config.Clusters[index].Name}» из списка (настройки кластера 1С не затрагиваются)?", false))
                {
                    config.Clusters.RemoveAt(index);
                    ConfigStore.Save(config);
                    AnsiConsole.MarkupLine("[green]Кластер удалён из списка.[/]");
                }
                continue;
            }

            var connection = config.Clusters.First(c => DescribeCluster(c) == selected);
            ShowClusterScreen(connection, platforms, config);
        }
    }

    private static string DescribeCluster(ClusterConnection c) =>
        $"{c.Name}  [dim]({c.AgentHost}:{c.AgentPort}, платформа {c.PlatformVersion})[/]";

    private static int PickClusterIndex(AppConfig config, string title)
    {
        if (config.Clusters.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]Список кластеров пуст.[/]");
            return -1;
        }

        var ordered = config.Clusters.ToList();
        var choice = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title(title)
                .AddChoices(ordered.Select(DescribeCluster).Concat(["[dim]← Отмена[/]"])));
        if (choice.StartsWith("[dim]"))
            return -1;
        return ordered.FindIndex(c => DescribeCluster(c) == choice);
    }

    /// <summary>Диалог создания/редактирования кластера. existing == null — создание.</summary>
    private static bool TryEditCluster(ClusterConnection? existing, IReadOnlyList<PlatformInstallation> platforms, out ClusterConnection? result)
    {
        result = null;

        var name = AnsiConsole.Prompt(new TextPrompt<string>("Название кластера:")
            .DefaultValue(existing?.Name ?? ""));

        var host = AnsiConsole.Prompt(new TextPrompt<string>("Агент кластера [dim](хост)[/] — Enter для [green]localhost[/]:")
            .AllowEmpty()
            .DefaultValue(existing?.AgentHost ?? "localhost"));

        var port = AnsiConsole.Prompt(new TextPrompt<int>("Порт агента — Enter для [green]1540[/]:")
            .DefaultValue(existing?.AgentPort ?? 1540));

        string version;
        if (existing is not null || !AnsiConsole.Confirm("Не знаете версию сервера — определить автоматически?", true))
        {
            version = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("Версия платформы сервера (ras должен совпадать с версией кластера):")
                    .AddChoices(platforms.Select(p => p.ToString())));
        }
        else
        {
            version = "";
        }

        var user = AnsiConsole.Prompt(new TextPrompt<string>("Пользователь кластера [dim](если требуется)[/]:")
            .AllowEmpty()
            .DefaultValue(existing?.ClusterUser ?? ""));

        string? password = null;
        if (!string.IsNullOrWhiteSpace(user))
            password = AnsiConsole.Prompt(new TextPrompt<string>("Пароль кластера:")
                .PromptStyle("red")
                .AllowEmpty()
                .DefaultValue(existing?.ClusterPassword ?? ""));

        var ibUser = AnsiConsole.Prompt(new TextPrompt<string>(
                "Администратор информационной базы [dim](для просмотра/изменения свойств баз)[/]:")
            .AllowEmpty()
            .DefaultValue(existing?.InfobaseUser ?? ""));

        string? ibPassword = null;
        if (!string.IsNullOrWhiteSpace(ibUser))
            ibPassword = AnsiConsole.Prompt(new TextPrompt<string>("Пароль администратора ИБ:")
                .PromptStyle("red")
                .AllowEmpty()
                .DefaultValue(existing?.InfobasePassword ?? ""));

        result = new ClusterConnection
        {
            Name = name.Trim(),
            AgentHost = string.IsNullOrWhiteSpace(host) ? "localhost" : host.Trim(),
            AgentPort = port,
            PlatformVersion = version,
            ClusterUser = string.IsNullOrWhiteSpace(user) ? null : user.Trim(),
            ClusterPassword = string.IsNullOrEmpty(password) ? null : password,
            InfobaseUser = string.IsNullOrWhiteSpace(ibUser) ? null : ibUser.Trim(),
            InfobasePassword = string.IsNullOrEmpty(ibPassword) ? null : ibPassword,
        };
        return true;
    }

    private static void ShowClusterScreen(ClusterConnection connection, IReadOnlyList<PlatformInstallation> platforms, AppConfig config)
    {
        var platform = platforms.FirstOrDefault(p => p.ToString() == connection.PlatformVersion);
        if (platform is null)
        {
            AnsiConsole.Status().Start("Подбираем версию платформы…", ctx =>
            {
                platform = RacVersionProbe.Probe(connection, platforms);
            });
            if (platform is null)
            {
                AnsiConsole.MarkupLine(
                    $"[red]Платформа {connection.PlatformVersion} не найдена, и ни один установленный ras не подошёл к {connection.AgentHost}:{connection.AgentPort}.[/]");
                return;
            }
            AnsiConsole.MarkupLine($"[green]Автоопределена версия сервера: {platform}.[/] [dim]Укажите её в настройках кластера («Изменить кластер»), чтобы не искать каждый раз.[/]");
        }

        using var provider = new RacClusterProvider(connection, platform);

        string clusterId;
        try
        {
            var clusters = provider.ListClustersAsync().GetAwaiter().GetResult();
            if (clusters.Count == 0)
            {
                AnsiConsole.MarkupLine("[yellow]Кластер не вернул ни одного кластера.[/]");
                return;
            }
            clusterId = clusters[0].Id;
        }
        catch (RacException ex)
        {
            ShowError(ex);
            return;
        }

        while (true)
        {
            var action = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title($"Кластер [bold]{Markup.Escape(connection.Name)}[/]:")
                    .AddChoices("Сеансы", "Информационные базы", "[dim]← К списку кластеров[/]"));

            switch (action)
            {
                case "Сеансы":
                    SessionsScreen.Show(provider, clusterId, connection);
                    break;
                case "Информационные базы":
                    InfobasesScreen.Show(platform, connection, updated => PersistCluster(config, connection, updated));
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>Сохраняет обновлённые настройки кластера (например, учётные данные ИБ) в конфиг.</summary>
    private static void PersistCluster(AppConfig config, ClusterConnection original, ClusterConnection updated)
    {
        var index = config.Clusters.FindIndex(c => ReferenceEquals(c, original));
        if (index < 0)
            index = config.Clusters.FindIndex(c => c.Name == original.Name && c.AgentHost == original.AgentHost);
        if (index >= 0)
            config.Clusters[index] = updated;
        ConfigStore.Save(config);
    }
}
