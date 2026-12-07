using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace SillyTavernTray;

internal enum TtsState { Stopped, Starting, Loading, Ready, Stopping, Failed, Occupied }

internal sealed record TtsHealthSnapshot(
    string Status,
    string Engine,
    bool Ready,
    string Device,
    bool Fp16,
    int VoicesCount,
    string? Error = null);

/// <summary>
/// Manages the local IndexTTS-2 Python bridge process independently from SillyTavern.
/// Uses NativeNodeProcess (hidden console + Windows Job Object KILL_ON_JOB_CLOSE) so
/// stopping the TTS service or exiting the tray always frees the Python tree and GPU VRAM.
/// </summary>
internal sealed class TtsController
{
    internal const string EmbeddedScriptResourceName = "SillyTavernTray.tts_bridge.indextts_server.py";
    internal const string EmbeddedPresetVoicePrefix = "SillyTavernTray.tts_bridge.preset_voices.";
    private static readonly string[] VoiceExtensions = [".wav", ".mp3", ".flac", ".ogg"];
    private const string LogSource = "TTS";

    private readonly AppSettings settings;
    private readonly AppLog log;
    private readonly object sync = new();
    private readonly SemaphoreSlim lifecycle = new(1, 1);
    private NativeNodeProcess? child;
    private bool expectedExit;
    private TtsState state = TtsState.Stopped;
    private string detail = "未运行";
    private TtsHealthSnapshot? lastHealth;
    private int activePort = 10080;
    private bool activeAllowLan = true;
    private int? lastExitCode;

    public event Action? Changed;

    public TtsController(AppSettings settings, AppLog log)
    {
        this.settings = settings;
        this.log = log;
    }

    public TtsState State { get { lock (sync) return state; } }
    public string Detail { get { lock (sync) return detail; } }
    public TtsHealthSnapshot? Health { get { lock (sync) return lastHealth; } }
    public bool HasOwnedProcess { get { lock (sync) return child is { HasExited: false }; } }
    public int ActivePort { get { lock (sync) return activePort; } }
    public bool ActiveAllowLan { get { lock (sync) return activeAllowLan; } }
    public int? LastExitCode { get { lock (sync) return lastExitCode; } }
    public string LocalDocsUrl => $"http://127.0.0.1:{ActivePort}/docs";
    public string EndpointUrl => ResolveEndpointUrl(ActiveAllowLan, ActivePort);

    private static readonly HttpClient HealthClient = new(new HttpClientHandler { UseProxy = false })
    {
        Timeout = TimeSpan.FromSeconds(2)
    };

    private void SetState(TtsState next, string message, TtsHealthSnapshot? health = null)
    {
        lock (sync)
        {
            state = next;
            detail = message;
            if (health is not null || next is TtsState.Stopped or TtsState.Failed or TtsState.Occupied)
                lastHealth = health;
        }
        Changed?.Invoke();
    }

    public static string? ValidateConfiguration(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.TtsProjectDirectory))
            return "尚未配置 IndexTTS-2 项目目录，请先在设置中填写。";
        var projectDir = settings.TtsProjectDirectory.Trim();
        if (!Directory.Exists(projectDir))
            return $"IndexTTS-2 项目目录不存在：{projectDir}";
        var cfgPath = Path.Combine(projectDir, "checkpoints", "config.yaml");
        if (!File.Exists(cfgPath))
            return $"目录中未找到 checkpoints\\config.yaml，请确认模型权重已放置到 {Path.Combine(projectDir, "checkpoints")}。";
        if (string.IsNullOrWhiteSpace(settings.TtsPythonPath))
            return "尚未配置 Python 可执行文件路径，请先在设置中填写。";
        var python = settings.TtsPythonPath.Trim();
        if (!File.Exists(python))
            return $"Python 可执行文件不存在：{python}";
        if (settings.TtsPort is < 1 or > 65535)
            return $"TTS 监听端口无效（{settings.TtsPort}），需在 1–65535 之间。";
        return null;
    }

    public static TtsHealthSnapshot? ParseHealthResponse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var status = root.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() ?? "" : "";
            var engine = root.TryGetProperty("engine", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? "indextts-2" : "indextts-2";
            var ready = root.TryGetProperty("ready", out var r) && r.ValueKind == JsonValueKind.True;
            var device = root.TryGetProperty("device", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? "cpu" : "cpu";
            var fp16 = root.TryGetProperty("fp16", out var f) && f.ValueKind == JsonValueKind.True;
            var voicesCount = root.TryGetProperty("voices_count", out var v) && v.TryGetInt32(out var count) ? count : 0;
            var error = root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String ? err.GetString() : null;
            return new TtsHealthSnapshot(status, engine, ready, device, fp16, voicesCount, error);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string ResolveEndpointUrl(bool allowLan, int port, IEnumerable<string>? lanIpv4Addresses = null)
    {
        if (!allowLan) return $"http://127.0.0.1:{port}";
        var ip = (lanIpv4Addresses ?? EnumerateLanIpv4Addresses()).FirstOrDefault();
        return ip is not null ? $"http://{ip}:{port}" : $"http://127.0.0.1:{port}";
    }

    public static IReadOnlyList<string> EnumerateLanIpv4Addresses()
    {
        var results = new List<string>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n =>
                         n.OperationalStatus == OperationalStatus.Up &&
                         n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                         n.NetworkInterfaceType != NetworkInterfaceType.Tunnel))
            {
                try
                {
                    foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(unicast.Address)) continue;
                        var text = unicast.Address.ToString();
                        if (text.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                        if (!results.Contains(text, StringComparer.Ordinal)) results.Add(text);
                    }
                }
                catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or InvalidOperationException) { }
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or InvalidOperationException) { }
        return results;
    }

    /// <summary>
    /// Locates tts_bridge/indextts_server.py beside the executable (dev/repo) or extracts
    /// the embedded copy into AppSettings.DataDirectory for single-file deployments.
    /// </summary>
    public static string EnsureBridgeScriptPath()
    {
        var directory = AppContext.BaseDirectory;
        for (var i = 0; i < 5 && !string.IsNullOrEmpty(directory); i++)
        {
            var local = Path.Combine(directory, "tts_bridge", "indextts_server.py");
            if (File.Exists(local)) return local;
            directory = Path.GetDirectoryName(directory.TrimEnd(Path.DirectorySeparatorChar));
        }

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedScriptResourceName)
            ?? throw new InvalidOperationException("找不到内置的 tts_bridge/indextts_server.py 脚本资源。");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var content = reader.ReadToEnd();

        var targetDir = Path.Combine(AppSettings.DataDirectory, "tts_bridge");
        Directory.CreateDirectory(targetDir);
        var targetPath = Path.Combine(targetDir, "indextts_server.py");
        if (!File.Exists(targetPath) || !string.Equals(File.ReadAllText(targetPath, Encoding.UTF8), content, StringComparison.Ordinal))
        {
            var tempPath = targetPath + ".tmp";
            File.WriteAllText(tempPath, content, new UTF8Encoding(false));
            File.Move(tempPath, targetPath, overwrite: true);
        }
        return targetPath;
    }

    /// <summary>
    /// Seeds built-in female preset reference voices into voicesDirectory when the directory
    /// contains no supported audio files yet, so first-time users can test immediately.
    /// </summary>
    public static int EnsurePresetVoices(string voicesDirectory)
    {
        Directory.CreateDirectory(voicesDirectory);
        var hasAny = Directory.EnumerateFiles(voicesDirectory)
            .Any(path => !Path.GetFileName(path).StartsWith('.') &&
                         VoiceExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase));
        if (hasAny) return 0;

        var assembly = Assembly.GetExecutingAssembly();
        var extracted = 0;
        foreach (var resourceName in assembly.GetManifestResourceNames())
        {
            if (!resourceName.StartsWith(EmbeddedPresetVoicePrefix, StringComparison.Ordinal)) continue;
            var fileName = resourceName[EmbeddedPresetVoicePrefix.Length..];
            if (string.IsNullOrWhiteSpace(fileName)) continue;
            var target = Path.Combine(voicesDirectory, fileName);
            if (File.Exists(target)) continue;
            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null) continue;
            using var output = File.Create(target);
            stream.CopyTo(output);
            extracted++;
        }
        return extracted;
    }

    public async Task StartAsync()
    {
        await lifecycle.WaitAsync();
        try
        {
            if (HasOwnedProcess) return;
            var error = ValidateConfiguration(settings);
            if (error is not null)
            {
                SetState(TtsState.Failed, error);
                log.Write(LogSource, error);
                return;
            }

            var port = settings.TtsPort;
            var allowLan = settings.TtsAllowLan;
            if (ServerController.PortIsOccupied(port))
            {
                SetState(TtsState.Occupied, $"端口 {port} 已被占用，请更换端口或关闭占用进程");
                log.Write(LogSource, $"端口 {port} 已被占用，未启动 TTS 服务。");
                return;
            }

            var scriptPath = EnsureBridgeScriptPath();
            var voicesDir = string.IsNullOrWhiteSpace(settings.TtsVoicesDirectory)
                ? AppSettings.DefaultTtsVoicesDirectory
                : settings.TtsVoicesDirectory.Trim();
            EnsurePresetVoices(voicesDir);

            var host = allowLan ? "0.0.0.0" : "127.0.0.1";
            var args = new List<string>
            {
                "-u",
                scriptPath,
                "--host", host,
                "--port", port.ToString(CultureInfo.InvariantCulture),
                "--project-dir", settings.TtsProjectDirectory.Trim(),
                "--voices-dir", voicesDir,
                settings.TtsUseFp16 ? "--fp16" : "--no-fp16"
            };
            var env = new Dictionary<string, string>
            {
                ["PYTHONUTF8"] = "1",
                ["PYTHONUNBUFFERED"] = "1",
                ["INDEXTTS_API_KEY"] = settings.TtsApiKey?.Trim() ?? ""
            };

            lock (sync)
            {
                expectedExit = false;
                activePort = port;
                activeAllowLan = allowLan;
                lastHealth = null;
            }
            SetState(TtsState.Starting, "正在启动 Python 桥接进程…");
            log.Write(LogSource, $"正在启动 IndexTTS-2 语音服务（{host}:{port}，FP16={(settings.TtsUseFp16 ? "开" : "关")}）。");

            NativeNodeProcess launched;
            try
            {
                launched = NativeNodeProcess.Start(
                    settings.TtsPythonPath.Trim(),
                    settings.TtsProjectDirectory.Trim(),
                    args,
                    text => log.Write(LogSource, text),
                    env);
            }
            catch (Exception ex)
            {
                SetState(TtsState.Failed, "启动失败：" + ex.Message);
                log.Write(LogSource, "启动失败：" + ex.Message);
                return;
            }

            lock (sync) child = launched;
            launched.BeginMonitoring(code => OnExit(launched, code));
            _ = ObserveReadinessAsync(launched, port);
        }
        finally { lifecycle.Release(); }
    }

    public async Task RestartAsync()
    {
        if (HasOwnedProcess) await StopAsync();
        await StartAsync();
    }

    private async Task ObserveReadinessAsync(NativeNodeProcess process, int port)
    {
        var healthUri = new Uri($"http://127.0.0.1:{port}/health");
        var started = DateTime.UtcNow;
        while (!process.HasExited)
        {
            if (!IsActiveProcess(process)) return;
            try
            {
                using var response = await HealthClient.GetAsync(healthUri);
                if (!IsActiveProcess(process)) return;
                if (response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync();
                    var snapshot = ParseHealthResponse(body);
                    if (snapshot is not null)
                    {
                        if (snapshot.Ready && string.Equals(snapshot.Status, "ok", StringComparison.OrdinalIgnoreCase))
                        {
                            SetState(TtsState.Ready, "已就绪", snapshot);
                            log.Write(LogSource, $"IndexTTS-2 已就绪（设备 {snapshot.Device}，FP16={(snapshot.Fp16 ? "开" : "关")}，音色 {snapshot.VoicesCount} 个）。");
                            return;
                        }
                        if (string.Equals(snapshot.Status, "error", StringComparison.OrdinalIgnoreCase))
                        {
                            var message = string.IsNullOrWhiteSpace(snapshot.Error) ? "模型加载失败，请查看日志" : "模型加载失败：" + snapshot.Error;
                            SetState(TtsState.Failed, message, snapshot);
                            log.Write(LogSource, message);
                            return;
                        }
                        if (State != TtsState.Loading)
                            SetState(TtsState.Loading, "正在加载 IndexTTS-2 模型权重…", snapshot);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            await Task.Delay(DateTime.UtcNow - started < TimeSpan.FromSeconds(15) ? 500 : 1000);
        }
    }

    private bool IsActiveProcess(NativeNodeProcess process)
    {
        lock (sync) return ReferenceEquals(child, process) && state is TtsState.Starting or TtsState.Loading;
    }

    private void OnExit(NativeNodeProcess exited, int code)
    {
        bool wasExpected;
        lock (sync)
        {
            if (!ReferenceEquals(child, exited)) return;
            child = null;
            wasExpected = expectedExit;
            expectedExit = false;
            if (!wasExpected) lastExitCode = code;
        }
        log.Write(LogSource, wasExpected ? $"语音服务已停止（退出码 {code}），显存已释放。" : $"语音服务异常退出（退出码 {code}）。");
        SetState(wasExpected ? TtsState.Stopped : TtsState.Failed, wasExpected ? "未运行" : $"服务异常退出（退出码 {code}）");
        _ = Task.Run(async () => { await Task.Delay(500); exited.Dispose(); });
    }

    public async Task<bool> StopAsync()
    {
        await lifecycle.WaitAsync();
        try
        {
            NativeNodeProcess? process;
            lock (sync) { process = child; if (process is not null) expectedExit = true; }
            if (process is null || process.HasExited)
            {
                if (State != TtsState.Stopped) SetState(TtsState.Stopped, "未运行");
                return true;
            }
            SetState(TtsState.Stopping, "正在停止语音服务并释放显存…");
            log.Write(LogSource, "正在停止 IndexTTS-2 语音服务…");
            try
            {
                if (!await process.SendInterruptAsync())
                    log.Write(LogSource, "无法发送 Ctrl+C 信号，将等待后强制清理进程树。");
            }
            catch (Exception ex) { log.Write(LogSource, "发送停止信号失败：" + ex.Message); }

            if (!await process.WaitForExitAsync(TimeSpan.FromSeconds(5)))
            {
                log.Write(LogSource, "优雅退出超时，正在强制清理 Python 子进程树以释放显存。");
                try { process.Kill(); }
                catch (Exception ex) { log.Write(LogSource, "强制清理进程树失败：" + ex.Message); return false; }
                if (!await process.WaitForExitAsync(TimeSpan.FromSeconds(5))) return false;
            }
            return true;
        }
        finally { lifecycle.Release(); }
    }

    /// <summary>
    /// Best-effort synchronous stop for Windows shutdown/logoff or task-manager close. Never throws.
    /// </summary>
    public void EmergencyStopSync()
    {
        NativeNodeProcess? process;
        lock (sync) { process = child; if (process is not null) expectedExit = true; }
        if (process is null || process.HasExited) return;
        log.Write(LogSource, "程序正在退出，正在清理 IndexTTS-2 进程树。");
        try { _ = process.SendInterruptAsync().GetAwaiter().GetResult(); } catch { }
        try
        {
            if (!process.WaitForExitSync(TimeSpan.FromSeconds(3))) process.Kill();
        }
        catch (Exception ex) { log.Write(LogSource, "退出时清理语音服务失败：" + ex.Message); }
        try { process.Dispose(); } catch { }
    }
}
