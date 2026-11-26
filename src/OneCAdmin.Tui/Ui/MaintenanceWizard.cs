using OneCAdmin.Core.Models;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// «Режим обслуживания»: блокировка начала сеансов базы на интервал с сообщением
/// и кодом разрешения (и снятие блокировки) — цепочка попапов-диалогов.
/// </summary>
internal static class MaintenanceWizard
{
    private const string DefaultMessage = "Идёт обслуживание информационной базы. Вход временно запрещён.";

    public static void Run(ClusterContext ctx, Func<string> frame, Action<string> paint, string? infobaseId = null)
    {
        List<InfobaseInfo> infobases;
        try
        {
            infobases = ctx.Provider.ListInfobasesAsync(ctx.ClusterId).GetAwaiter().GetResult()
                .OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (RacException ex)
        {
            DialogHost.Show(new MessageDialog("Ошибка", UiText.Explain(ex), DialogKind.Danger), frame, paint);
            return;
        }
        if (infobases.Count == 0)
        {
            DialogHost.Show(new MessageDialog("Режим обслуживания", "В кластере нет информационных баз.", DialogKind.Warning), frame, paint);
            return;
        }

        var selected = infobases.FirstOrDefault(b => b.Id == infobaseId) ?? infobases[0];
        if (infobaseId is null || selected.Id != infobaseId)
        {
            var pick = new SelectDialog<InfobaseInfo>("Режим обслуживания", "Информационная база",
                infobases.Select(b => new SelectDialog<InfobaseInfo>.Item(b, b.Name)), 12);
            DialogHost.Show(pick, frame, paint);
            if (pick.Result is null)
                return;
            selected = pick.Result;
        }

        var mode = new SelectDialog<string>($"Режим обслуживания — {selected.Name}", "Действие",
        [
            new("on", "Заблокировать сеансы — обслуживание"),
            new("off", "Снять блокировку сеансов"),
        ]);
        DialogHost.Show(mode, frame, paint);
        if (mode.Result is null)
            return;

        if (mode.Result == "off")
        {
            var confirm = new ConfirmDialog("Снять блокировку?",
                $"Снять блокировку начала сеансов базы «{selected.Name}»?\nПользователи снова смогут входить.",
                DialogKind.Question, "Снять", "Отмена");
            DialogHost.Show(confirm, frame, paint);
            if (confirm.Result)
                Apply(ctx, new MaintenanceSettings { InfobaseId = selected.Id, DenySessions = false }, frame, paint);
            return;
        }

        var hours = new TextInputDialog($"Блокировка сеансов — {selected.Name}", "Длительность, часов (0 — бессрочно)", "1",
            validate: value => int.TryParse(value, out var h) && h >= 0 ? null : "Должно быть целое число от 0");
        DialogHost.Show(hours, frame, paint);
        if (hours.Result is null)
            return;

        var jobs = new SelectDialog<string>("Регламентные задания", "На время блокировки",
        [
            new("off", "Разрешить"),
            new("on", "Запретить"),
        ]);
        DialogHost.Show(jobs, frame, paint);
        if (jobs.Result is null)
            return;

        var message = new TextInputDialog("Сообщение блокировки", "Текст, который увидят пользователи при входе", DefaultMessage);
        DialogHost.Show(message, frame, paint);
        if (message.Result is null)
            return;

        var code = new TextInputDialog("Код разрешения", "Код (пусто — без кода)", "",
            help: "Кто знает код, сможет войти вопреки блокировке — например, вы сами в конфигураторе.");
        DialogHost.Show(code, frame, paint);
        if (code.Result is null)
            return;

        var duration = int.Parse(hours.Result);
        var from = DateTime.Now;
        DateTime? to = duration == 0 ? null : from.AddHours(duration);

        var summary = new ConfirmDialog("Установить блокировку?",
            $"База:                  {selected.Name}\n" +
            $"Начало:                {from:dd.MM.yyyy HH:mm}\n" +
            $"Окончание:             {(to is null ? "бессрочно" : to.Value.ToString("dd.MM.yyyy HH:mm"))}\n" +
            $"Регламентные задания:  {(jobs.Result == "on" ? "запрещены" : "разрешены")}\n" +
            $"Код разрешения:        {(code.Result.Length == 0 ? "—" : code.Result)}\n\n" +
            $"Сообщение: {message.Result}",
            DialogKind.Question, "Установить", "Отмена");
        DialogHost.Show(summary, frame, paint);
        if (!summary.Result)
            return;

        Apply(ctx, new MaintenanceSettings
        {
            InfobaseId = selected.Id,
            DenySessions = true,
            DenyScheduledJobs = jobs.Result == "on",
            From = from,
            To = to,
            Message = message.Result,
            PermissionCode = code.Result,
        }, frame, paint);
    }

    private static void Apply(ClusterContext ctx, MaintenanceSettings settings, Func<string> frame, Action<string> paint)
    {
        try
        {
            InfobaseAccess.WithRights(ctx,
                () => ctx.Provider.SetMaintenanceAsync(ctx.ClusterId, settings).GetAwaiter().GetResult(),
                frame, paint);
            DialogHost.Show(new MessageDialog("Готово",
                settings.DenySessions ? "Блокировка начала сеансов установлена." : "Блокировка начала сеансов снята.",
                DialogKind.Success), frame, paint);
        }
        catch (RacException ex)
        {
            DialogHost.Show(new MessageDialog("Не удалось изменить блокировку", UiText.Explain(ex), DialogKind.Danger), frame, paint);
        }
    }
}
