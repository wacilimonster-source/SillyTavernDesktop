using System.Globalization;
using System.Text.Json;
using Microsoft.Win32;

namespace SillyTavernTray;

internal sealed class AppSettings
{
    public string InstallDirectory { get; set; } = FindDefaultInstallDirectory();
    public bool StartServerOnLaunch { get; set; } = true;
    public bool OpenBrowserOnAutostart { get; set; }
    public bool AutoUpdateManager { get; set; } = true;
    public bool AutoRestartServer { get; set; } = true;

    /// <summary>0 = follow the system, 1 = always light, 2 = always dark.</summary>
    public int Appearance { get; set; }

    // Local IndexTTS-2 sidecar settings (decoupled from SillyTavern; off on launch by default).
    public string TtsProjectDirectory { get; set; } = FindDefaultTtsProjectDirectory();
    public string TtsPythonPath { get; set; } = "";
    public string TtsVoicesDirectory { get; set; } = DefaultTtsVoicesDirectory;
    public int TtsPort { get; set; } = 8090;
    public bool TtsAllowLan { get; set; } = true;
    public string TtsApiKey { get; set; } = "";
    public bool TtsUseFp16 { get; set; } = true;
    public bool StartTtsOnLaunch { get; set; }

    public AppSettings()
    {
        ApplyTtsDefaults();
    }

    public static string DefaultTtsVoicesDirectory => Path.Combine(DataDirectory, "voices");

    internal void ApplyTtsDefaults()
    {
        if (string.IsNullOrWhiteSpace(TtsProjectDirectory))
            TtsProjectDirectory = FindDefaultTtsProjectDirectory();
        if (string.IsNullOrWhiteSpace(TtsPythonPath) && !string.IsNullOrWhiteSpace(TtsProjectDirectory))
            TtsPythonPath = FindDefaultTtsPythonPath(TtsProjectDirectory);
        if (string.IsNullOrWhiteSpace(TtsVoicesDirectory))
            TtsVoicesDirectory = FindDefaultTtsVoicesDirectory(TtsProjectDirectory);
    }

    internal static string FindDefaultTtsProjectDirectory(string? startDirectory = null)
    {
        var roots = new List<string>();
        if (!string.IsNullOrWhiteSpace(startDirectory)) roots.Add(startDirectory);
        else
        {
            roots.Add(AppContext.BaseDirectory);
            roots.Add(Environment.CurrentDirectory);
        }
        foreach (var root in roots)
        {
            var dir = root;
            for (var i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                var candidate = Path.Combine(dir, "local_models", "index-tts");
                if (File.Exists(Path.Combine(candidate, "checkpoints", "config.yaml")))
                    return Path.GetFullPath(candidate);
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            }
        }
        var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "index-tts");
        return File.Exists(Path.Combine(home, "checkpoints", "config.yaml")) ? home : "";
    }

    internal static string FindDefaultTtsPythonPath(string? projectDirectory)
    {
        if (string.IsNullOrWhiteSpace(projectDirectory)) return "";
        var candidates = new[]
        {
            Path.Combine(projectDirectory, ".venv", "Scripts", "python.exe"),
            Path.Combine(projectDirectory, "venv", "Scripts", "python.exe")
        };
        return candidates.FirstOrDefault(File.Exists) ?? "";
    }

    internal static string FindDefaultTtsVoicesDirectory(string? projectDirectory)
    {
        if (!string.IsNullOrWhiteSpace(projectDirectory))
        {
            var sibling = Path.GetFullPath(Path.Combine(projectDirectory, "..", "voices"));
            if (Directory.Exists(sibling)) return sibling;
        }
        return DefaultTtsVoicesDirectory;
    }

    public AppSettings Clone() => new()
    {
        InstallDirectory = InstallDirectory,
        StartServerOnLaunch = StartServerOnLaunch,
        OpenBrowserOnAutostart = OpenBrowserOnAutostart,
        AutoUpdateManager = AutoUpdateManager,
        AutoRestartServer = AutoRestartServer,
        Appearance = Appearance,
        TtsProjectDirectory = TtsProjectDirectory,
        TtsPythonPath = TtsPythonPath,
        TtsVoicesDirectory = TtsVoicesDirectory,
        TtsPort = TtsPort,
        TtsAllowLan = TtsAllowLan,
        TtsApiKey = TtsApiKey,
        TtsUseFp16 = TtsUseFp16,
        StartTtsOnLaunch = StartTtsOnLaunch
    };

    /// <summary>Set when a corrupt settings file was moved aside during the last Load.</summary>
    public static string? RecoveryNotice { get; private set; }

    // Standard install locations only; the personal candidate list is intentionally short —
    // anything unusual is entered once in settings and persisted.
    private static string FindDefaultInstallDirectory()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "SillyTavern"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "SillyTavern")),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "SillyTavern"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "SillyTavern"),
            @"C:\SillyTavern"
        };
        return candidates.FirstOrDefault(path => File.Exists(Path.Combine(path, "server.js"))) ?? "";
    }

    public static string DataDirectory => Environment.GetEnvironmentVariable("ST_TRAY_DATA_DIR") is { Length: > 0 } overridden
        ? Path.GetFullPath(overridden)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SillyTavernTray");
    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");

    public static AppSettings Load()
    {
        RecoveryNotice = null;
        try
        {
            var loaded = File.Exists(SettingsPath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings()
                : new AppSettings();
            loaded.ApplyTtsDefaults();
            return loaded;
        }
        catch (JsonException ex)
        {
            // A malformed settings file must not prevent the manager from starting.
            var backup = SettingsPath + ".bad-" + DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            var moved = false;
            try { File.Move(SettingsPath, backup, overwrite: true); moved = true; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            RecoveryNotice = moved
                ? $"设置文件无法解析，已备份为 {backup}，本次使用默认设置。"
                : $"设置文件无法解析，且无法备份，本次使用默认设置：{ex.Message}";
            return new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"无法读取管理器设置：{ex.Message}", ex);
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(DataDirectory);
        var temporary = SettingsPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, SettingsPath, overwrite: true);
    }
}

internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SillyTavernTray";

    private static string Command
    {
        get
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("无法确定管理器位置。");
            var entryName = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name;
            var entry = Path.Combine(AppContext.BaseDirectory, entryName + ".dll");
            return Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
                ? $"\"{exe}\" \"{entry}\" --autostart"
                : $"\"{exe}\" --autostart";
        }
    }

    public static bool IsEnabled(string? keyPath = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath ?? RunKey, false);
        return string.Equals(key?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
    }

    public static void SetEnabled(bool enabled, string? keyPath = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath ?? RunKey, writable: true)
            ?? throw new InvalidOperationException("无法打开 Windows 登录启动项。");
        if (enabled) key.SetValue(ValueName, Command, RegistryValueKind.String);
        else if (key.GetValue(ValueName) is string existing &&
                 (string.Equals(existing, Command, StringComparison.OrdinalIgnoreCase) || existing.Contains("SillyTavernTray", StringComparison.OrdinalIgnoreCase)))
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
