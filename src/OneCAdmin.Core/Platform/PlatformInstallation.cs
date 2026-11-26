using System.Text.RegularExpressions;

namespace OneCAdmin.Core.Platform;

/// <summary>Установленная версия платформы 1С:Предприятие с утилитами rac/ras.</summary>
public sealed record PlatformInstallation
{
    private static readonly Regex VersionDirRegex = new(@"^\d+\.\d+\.\d+\.\d+$", RegexOptions.Compiled);

    public Version Version { get; }
    public string BinPath { get; }

    public PlatformInstallation(Version version, string binPath)
    {
        Version = version;
        BinPath = binPath;
    }

    // Windows: ...\8.3.x.yyyy\bin\rac.exe; Linux: /opt/1cv8/x86_64/<версия>/rac —
    // утилиты лежат прямо в каталоге версии, без bin и расширения.
    public string RacPath => Path.Combine(BinPath, OperatingSystem.IsWindows() ? "rac.exe" : "rac");
    public string RasPath => Path.Combine(BinPath, OperatingSystem.IsWindows() ? "ras.exe" : "ras");
    public bool HasRac => File.Exists(RacPath);
    public bool HasRas => File.Exists(RasPath);

    public override string ToString() => Version.ToString();

    /// <summary>Ищет установленные платформы в стандартных каталогах ОС.</summary>
    public static IReadOnlyList<PlatformInstallation> Discover()
    {
        if (OperatingSystem.IsWindows())
            return DiscoverWindows();

        return DiscoverLinux();
    }

    private static IReadOnlyList<PlatformInstallation> DiscoverWindows()
    {
        var roots = new[]
            {
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetEnvironmentVariable("ProgramFiles(x86)")
            }
            .Where(root => !string.IsNullOrEmpty(root))
            .Select(root => Path.Combine(root!, "1cv8"))
            .Where(Directory.Exists)
            .ToList();

        var found = new Dictionary<Version, PlatformInstallation>();
        foreach (var root in roots)
        {
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var name = Path.GetFileName(dir);
                if (!VersionDirRegex.IsMatch(name) || !Version.TryParse(name, out var version))
                    continue;

                var binPath = Path.Combine(dir, "bin");
                var installation = new PlatformInstallation(version, binPath);
                if (!installation.HasRac && !installation.HasRas)
                    continue;

                // При дубликатах версий предпочитаем 64-битный каталог (Program Files).
                if (!found.TryGetValue(version, out _) || !binPath.Contains("(x86)", StringComparison.OrdinalIgnoreCase))
                    found[version] = installation;
            }
        }

        return found.Values.OrderByDescending(p => p.Version).ToList();
    }

    /// <summary>Linux: платформы живут в /opt/1cv8/&lt;архитектура&gt;/&lt;версия&gt;/.</summary>
    private static IReadOnlyList<PlatformInstallation> DiscoverLinux()
    {
        var roots = new[] { "/opt/1cv8/x86_64", "/opt/1cv8/i386" }
            .Where(Directory.Exists)
            .ToList();

        var found = new Dictionary<Version, PlatformInstallation>();
        foreach (var root in roots)
        {
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var name = Path.GetFileName(dir);
                if (!VersionDirRegex.IsMatch(name) || !Version.TryParse(name, out var version))
                    continue;

                var installation = new PlatformInstallation(version, dir);
                if (!installation.HasRac && !installation.HasRas)
                    continue;

                // При дубликатах версий предпочитаем 64-битный каталог (перечислен первым).
                if (!found.TryGetValue(version, out _) || dir.Contains("i386"))
                    found[version] = installation;
            }
        }

        return found.Values.OrderByDescending(p => p.Version).ToList();
    }
}
