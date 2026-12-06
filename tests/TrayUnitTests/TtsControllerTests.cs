using System.Text.Json;
using SillyTavernTray;
using Xunit;

namespace TrayUnitTests;

public class TtsControllerTests
{
    [Fact]
    public void AppSettings_DefaultTtsValues_AreSafeForVramAndLan()
    {
        var settings = new AppSettings();
        Assert.Equal(8090, settings.TtsPort);
        Assert.True(settings.TtsAllowLan);
        Assert.True(settings.TtsUseFp16);
        Assert.False(settings.StartTtsOnLaunch);
        Assert.Equal("", settings.TtsApiKey);
        Assert.False(string.IsNullOrWhiteSpace(settings.TtsVoicesDirectory));
    }

    [Fact]
    public void EnsurePresetVoices_ExtractsFiveFemalePresetsWhenEmptyAndSkipsWhenPopulated()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "st-tray-presets-" + Guid.NewGuid().ToString("N"));
        try
        {
            var extracted = TtsController.EnsurePresetVoices(tempDir);
            Assert.Equal(5, extracted);
            var files = Directory.GetFiles(tempDir, "*.mp3");
            Assert.Equal(5, files.Length);

            // Second call must not overwrite or duplicate once voices exist.
            Assert.Equal(0, TtsController.EnsurePresetVoices(tempDir));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void FindDefaultTtsPaths_DetectsLocalModelsLayout()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "st-tray-localmodels-" + Guid.NewGuid().ToString("N"));
        try
        {
            var projectDir = Path.Combine(tempRoot, "local_models", "index-tts");
            Directory.CreateDirectory(Path.Combine(projectDir, "checkpoints"));
            File.WriteAllText(Path.Combine(projectDir, "checkpoints", "config.yaml"), "version: 2");
            var venvScripts = Path.Combine(projectDir, ".venv", "Scripts");
            Directory.CreateDirectory(venvScripts);
            var pythonExe = Path.Combine(venvScripts, "python.exe");
            File.WriteAllText(pythonExe, "");
            var nestedDir = Path.Combine(tempRoot, "bin", "Release");
            Directory.CreateDirectory(nestedDir);

            Assert.Equal(Path.GetFullPath(projectDir), AppSettings.FindDefaultTtsProjectDirectory(nestedDir));
            Assert.Equal(pythonExe, AppSettings.FindDefaultTtsPythonPath(projectDir));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public void AppSettings_LegacyJsonWithoutTtsFields_DeserializesWithDefaults()
    {
        const string legacyJson = """
        {
          "InstallDirectory": "C:\\SillyTavern",
          "StartServerOnLaunch": true,
          "Appearance": 2
        }
        """;

        var loaded = JsonSerializer.Deserialize<AppSettings>(legacyJson);
        Assert.NotNull(loaded);
        Assert.Equal(@"C:\SillyTavern", loaded!.InstallDirectory);
        Assert.Equal(2, loaded.Appearance);
        Assert.Equal(8090, loaded.TtsPort);
        Assert.True(loaded.TtsAllowLan);
        Assert.True(loaded.TtsUseFp16);
        Assert.False(loaded.StartTtsOnLaunch);
        Assert.Equal("", loaded.TtsApiKey);
    }

    [Fact]
    public void AppSettings_SaveAndLoad_PreservesAllTtsSettings()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "st-tray-tts-test-" + Guid.NewGuid().ToString("N"));
        var previous = Environment.GetEnvironmentVariable("ST_TRAY_DATA_DIR");
        try
        {
            Environment.SetEnvironmentVariable("ST_TRAY_DATA_DIR", tempDir);
            var settings = new AppSettings
            {
                InstallDirectory = @"C:\ST",
                TtsProjectDirectory = @"D:\AI\index-tts",
                TtsPythonPath = @"D:\AI\index-tts\.venv\Scripts\python.exe",
                TtsVoicesDirectory = @"D:\AI\voices",
                TtsPort = 8095,
                TtsAllowLan = false,
                TtsApiKey = "secret-key-123",
                TtsUseFp16 = false,
                StartTtsOnLaunch = true
            };

            settings.Save();
            var loaded = AppSettings.Load();

            Assert.Equal(settings.TtsProjectDirectory, loaded.TtsProjectDirectory);
            Assert.Equal(settings.TtsPythonPath, loaded.TtsPythonPath);
            Assert.Equal(settings.TtsVoicesDirectory, loaded.TtsVoicesDirectory);
            Assert.Equal(8095, loaded.TtsPort);
            Assert.False(loaded.TtsAllowLan);
            Assert.Equal("secret-key-123", loaded.TtsApiKey);
            Assert.False(loaded.TtsUseFp16);
            Assert.True(loaded.StartTtsOnLaunch);

            var cloned = loaded.Clone();
            Assert.Equal(loaded.TtsProjectDirectory, cloned.TtsProjectDirectory);
            Assert.Equal(loaded.TtsPythonPath, cloned.TtsPythonPath);
            Assert.Equal(loaded.TtsPort, cloned.TtsPort);
            Assert.Equal(loaded.TtsApiKey, cloned.TtsApiKey);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ST_TRAY_DATA_DIR", previous);
            if (Directory.Exists(tempDir))
                try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ValidateConfiguration_RejectsMissingPathsAndInvalidPorts()
    {
        var empty = new AppSettings { TtsProjectDirectory = "", TtsPythonPath = "" };
        Assert.NotNull(TtsController.ValidateConfiguration(empty));

        var tempDir = Path.Combine(Path.GetTempPath(), "st-tray-tts-cfg-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            var fakePython = Path.Combine(tempDir, "python.exe");
            File.WriteAllText(fakePython, "");

            var missingCheckpoints = new AppSettings
            {
                TtsProjectDirectory = tempDir,
                TtsPythonPath = fakePython,
                TtsPort = 8090
            };
            Assert.Contains("config.yaml", TtsController.ValidateConfiguration(missingCheckpoints));

            Directory.CreateDirectory(Path.Combine(tempDir, "checkpoints"));
            File.WriteAllText(Path.Combine(tempDir, "checkpoints", "config.yaml"), "version: 2");

            var badPort = new AppSettings
            {
                TtsProjectDirectory = tempDir,
                TtsPythonPath = fakePython,
                TtsPort = 70000
            };
            Assert.Contains("端口", TtsController.ValidateConfiguration(badPort));

            var valid = new AppSettings
            {
                TtsProjectDirectory = tempDir,
                TtsPythonPath = fakePython,
                TtsPort = 8090
            };
            Assert.Null(TtsController.ValidateConfiguration(valid));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ParseHealthResponse_DistinguishesLoadingReadyErrorAndInvalidJson()
    {
        var loading = TtsController.ParseHealthResponse("""
            {"status":"loading","engine":"indextts-2","ready":false,"device":"cuda","fp16":true,"voices_count":2}
            """);
        Assert.NotNull(loading);
        Assert.Equal("loading", loading!.Status);
        Assert.False(loading.Ready);
        Assert.Equal("cuda", loading.Device);
        Assert.True(loading.Fp16);
        Assert.Equal(2, loading.VoicesCount);

        var ready = TtsController.ParseHealthResponse("""
            {"status":"ok","engine":"indextts-2","ready":true,"device":"cuda","fp16":true,"voices_count":5}
            """);
        Assert.NotNull(ready);
        Assert.Equal("ok", ready!.Status);
        Assert.True(ready.Ready);
        Assert.Equal(5, ready.VoicesCount);

        var errored = TtsController.ParseHealthResponse("""
            {"status":"error","engine":"indextts-2","ready":false,"device":"cpu","fp16":false,"voices_count":0,"error":"CUDA OOM"}
            """);
        Assert.NotNull(errored);
        Assert.Equal("error", errored!.Status);
        Assert.Equal("CUDA OOM", errored.Error);

        Assert.Null(TtsController.ParseHealthResponse("not json"));
    }

    [Fact]
    public void ResolveEndpointUrl_RespectsLanToggleAndFallback()
    {
        Assert.Equal("http://192.168.1.42:8090",
            TtsController.ResolveEndpointUrl(allowLan: true, port: 8090, lanIpv4Addresses: ["192.168.1.42", "10.0.0.5"]));
        Assert.Equal("http://127.0.0.1:8090",
            TtsController.ResolveEndpointUrl(allowLan: false, port: 8090, lanIpv4Addresses: ["192.168.1.42"]));
        Assert.Equal("http://127.0.0.1:8091",
            TtsController.ResolveEndpointUrl(allowLan: true, port: 8091, lanIpv4Addresses: Array.Empty<string>()));
    }

    [Fact]
    public void EnsureBridgeScriptPath_ReturnsValidPythonBridgeScript()
    {
        var scriptPath = TtsController.EnsureBridgeScriptPath();
        Assert.True(File.Exists(scriptPath));
        var content = File.ReadAllText(scriptPath);
        Assert.Contains("/health", content);
        Assert.Contains("/v1/voices", content);
        Assert.Contains("/v1/audio/speech", content);
    }

    [Fact]
    public async Task NativeNodeProcess_PassesEnvironmentAndCleansUpTreeOnKill()
    {
        var powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var lines = new List<string>();
        using (var proc = NativeNodeProcess.Start(
            powershell,
            Environment.SystemDirectory,
            ["-NoProfile", "-Command", "[Console]::WriteLine($env:INDEXTTS_API_KEY)"],
            line => { lock (lines) lines.Add(line.Trim()); },
            new Dictionary<string, string> { ["INDEXTTS_API_KEY"] = "token-xyz-999" }))
        {
            var exitTcs = new TaskCompletionSource<int>();
            proc.BeginMonitoring(code => exitTcs.TrySetResult(code));
            var exitCode = await exitTcs.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(0, exitCode);
            await Task.Delay(100);
        }
        Assert.Contains("token-xyz-999", lines);

        using var sleeper = NativeNodeProcess.Start(
            powershell,
            Environment.SystemDirectory,
            ["-NoProfile", "-Command", "Start-Sleep -Seconds 30"],
            _ => { });
        sleeper.BeginMonitoring(_ => { });
        Assert.False(sleeper.HasExited);
        sleeper.Kill();
        var exited = await sleeper.WaitForExitAsync(TimeSpan.FromSeconds(5));
        Assert.True(exited);
        Assert.True(sleeper.HasExited);
    }
}
