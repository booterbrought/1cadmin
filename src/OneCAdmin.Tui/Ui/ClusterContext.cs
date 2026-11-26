using OneCAdmin.Core.Models;
using OneCAdmin.Core.Platform;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Открытый кластер: подключение, версия платформы, идентификатор и провайдер.
/// При смене учётных данных администратора ИБ провайдер пересоздаётся.
/// </summary>
internal sealed class ClusterContext
{
    private readonly Action<ClusterConnection>? _persist;
    private Dictionary<string, string> _infobaseNames = new();

    public ClusterContext(ClusterConnection connection, PlatformInstallation platform, Action<ClusterConnection>? persist)
    {
        Connection = connection;
        Platform = platform;
        _persist = persist;
        Provider = new RacClusterProvider(connection, platform);
    }

    public ClusterConnection Connection { get; private set; }
    public PlatformInstallation Platform { get; }
    public RacClusterProvider Provider { get; private set; }
    public string ClusterId { get; set; } = "";
    public string ClusterName { get; set; } = "";

    /// <summary>Учётные данные ИБ вводились вручную и ещё не сохранены в конфиг.</summary>
    public bool CredentialsChanged { get; private set; }

    public void ApplyConnection(ClusterConnection updated)
    {
        Connection = updated;
        CredentialsChanged = true;
        Provider.Dispose();
        Provider = new RacClusterProvider(updated, Platform);
    }

    public void ResetCredentialsChanged() => CredentialsChanged = false;

    public void Persist()
    {
        _persist?.Invoke(Connection);
        CredentialsChanged = false;
    }

    public void RefreshInfobaseNames()
    {
        try
        {
            _infobaseNames = Provider.ListInfobasesAsync(ClusterId).GetAwaiter().GetResult()
                .ToDictionary(b => b.Id, b => b.Name);
        }
        catch (RacException)
        {
            // имена баз — вспомогательные, при ошибке остаёмся со старыми
        }
    }

    public string InfobaseName(string? id) =>
        !string.IsNullOrEmpty(id) && _infobaseNames.TryGetValue(id, out var name) && name.Length > 0
            ? name
            : UiText.ShortGuid(id);

    /// <summary>Задаёт соответствие баз (для тестов и предпросмотра без подключения к кластеру).</summary>
    internal void SetInfobaseNames(Dictionary<string, string> names) => _infobaseNames = names;
}

/// <summary>Доступ к свойствам информационной базы: при нехватке прав запрашивает администратора ИБ.</summary>
internal static class InfobaseAccess
{
    public static bool IsCredentialsError(RacException ex) =>
        ex.Message.Contains("Недостаточно прав", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("Аутентификац", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("парол", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("Пользователь не найден", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("Имя пользователя", StringComparison.OrdinalIgnoreCase);

    /// <summary>Выполняет действие с правами администратора ИБ, при необходимости запросив учётные данные.</summary>
    public static void WithRights(ClusterContext ctx, Action action, Func<string> frame, Action<string> paint)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                action();
                OfferSave(ctx, frame, paint);
                return;
            }
            catch (RacException ex) when (IsCredentialsError(ex) && attempt < 3)
            {
                DialogHost.Show(new MessageDialog("Нужны права администратора ИБ",
                    "Для этого действия нужны права администратора информационной базы.\n\n" + FirstLine(ex.Message),
                    DialogKind.Warning), frame, paint);
                PromptCredentials(ctx, frame, paint);
            }
        }
    }

    public static T Get<T>(ClusterContext ctx, Func<T> action, Func<string> frame, Action<string> paint)
    {
        T result = default!;
        WithRights(ctx, () => result = action(), frame, paint);
        return result;
    }

    public static void PromptCredentials(ClusterContext ctx, Func<string> frame, Action<string> paint)
    {
        var user = new TextInputDialog("Администратор информационной базы", "Пользователь ИБ", ctx.Connection.InfobaseUser ?? "");
        DialogHost.Show(user, frame, paint);
        if (user.Result is null)
            return;

        var password = new TextInputDialog("Администратор информационной базы", "Пароль", ctx.Connection.InfobasePassword ?? "") { Secret = true };
        DialogHost.Show(password, frame, paint);
        if (password.Result is null)
            return;

        ctx.ApplyConnection(ctx.Connection with
        {
            InfobaseUser = string.IsNullOrWhiteSpace(user.Result) ? null : user.Result.Trim(),
            InfobasePassword = password.Result.Length == 0 ? null : password.Result,
        });
    }

    private static void OfferSave(ClusterContext ctx, Func<string> frame, Action<string> paint)
    {
        if (!ctx.CredentialsChanged)
            return;
        var confirm = new ConfirmDialog("Сохранить учётные данные?",
            "Администратор информационной базы был указан вручную. Сохранить его в настройках кластера, чтобы не вводить снова?",
            DialogKind.Question, "Сохранить", "Не сохранять");
        DialogHost.Show(confirm, frame, paint);
        if (confirm.Result)
            ctx.Persist();
        else
            ctx.ResetCredentialsChanged();
    }

    private static string FirstLine(string text)
    {
        var index = text.IndexOf('\n');
        return index < 0 ? text : text[..index];
    }
}
