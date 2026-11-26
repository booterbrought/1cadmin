namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Размер терминала для всех функций отрисовки. В интерактивном режиме
/// синхронизируется с консолью; в тестах и предпросмотре задаётся вручную —
/// поэтому рендер не обращается к Console и его можно проверять без терминала.
/// </summary>
internal static class UiSize
{
    public static int Width { get; private set; } = 120;
    public static int Height { get; private set; } = 30;

    /// <summary>Берёт текущий размер консоли (интерактивный режим).</summary>
    public static void Sync()
    {
        Width = Console.WindowWidth;
        Height = Console.WindowHeight;
    }

    public static void Set(int width, int height)
    {
        Width = Math.Max(20, width);
        Height = Math.Max(8, height);
    }
}
