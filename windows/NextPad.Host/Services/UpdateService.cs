using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using NextPad.Core.Protocol;
using NextPad.Core.Services;
using NextPad.Core.Updates;

namespace NextPad.Host.Services;

public sealed class UpdateService : IDisposable
{
    private readonly HttpClient _http;
    private readonly JsonStore<List<ReleaseHistoryEntry>> _historyStore;
    private readonly Action<string> _log;

    public UpdateService(string appDataDir, Action<string> log)
    {
        _log = log;
        _historyStore = new JsonStore<List<ReleaseHistoryEntry>>(Path.Combine(appDataDir, "update-history.json"));
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"NextPad-Windows/{ProtocolConstants.AppVersion}");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public List<ReleaseHistoryEntry> LoadCachedHistory()
    {
        var cached = _historyStore.Load();
        return cached.Count > 0 ? cached : UpdateLogic.DefaultOfflineHistory();
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        var current = ProtocolConstants.AppVersion;
        try
        {
            using var resp = await _http.GetAsync(UpdateLogic.ReleasesApiUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var cached = LoadCachedHistory();
                return new UpdateCheckResult(
                    false,
                    false,
                    current,
                    cached.FirstOrDefault(),
                    cached,
                    $"GitHub check returned HTTP {(int)resp.StatusCode} (showing cached history)."
                );
            }

            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var releases = UpdateLogic.ParseGitHubReleasesJson(json);
            if (releases.Count == 0)
            {
                var cached = LoadCachedHistory();
                return new UpdateCheckResult(true, false, current, cached.FirstOrDefault(), cached, "Up to date (no GitHub releases found).");
            }

            _historyStore.Save(releases);

            var latest = releases[0];
            var isNewer = UpdateLogic.IsNewerVersion(latest.Version, current) &&
                          UpdateLogic.IsTrustedDownloadUrl(latest.WindowsAssetUrl);

            var msg = isNewer
                ? $"Update available: {latest.TagName} (installed: v{current})"
                : $"NEXTPAD v{current} is up to date.";

            _log($"[Updates] {msg}");
            return new UpdateCheckResult(true, isNewer, current, latest, releases, msg);
        }
        catch (Exception ex)
        {
            var cached = LoadCachedHistory();
            _log($"[Updates] Offline or unreachable ({ex.Message}) — using local update history.");
            return new UpdateCheckResult(
                false,
                false,
                current,
                cached.FirstOrDefault(),
                cached,
                "Offline mode: unable to reach GitHub. Showing local update history."
            );
        }
    }

    public async Task<string> DownloadAndStageUpdateAsync(
        ReleaseHistoryEntry release,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (!UpdateLogic.IsTrustedDownloadUrl(release.WindowsAssetUrl))
            throw new InvalidOperationException("Update asset URL is missing or not from the official GitHub repository.");

        var stageDir = Path.Combine(Path.GetTempPath(), "NextPadUpdate");
        Directory.CreateDirectory(stageDir);
        var targetFile = Path.Combine(stageDir, $"NextPad-{release.Version}.exe");
        var tempFile = targetFile + ".downloading";

        using var downloadClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        downloadClient.DefaultRequestHeaders.UserAgent.ParseAdd($"NextPad-Windows/{ProtocolConstants.AppVersion}");

        using var response = await downloadClient.GetAsync(release.WindowsAssetUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? release.WindowsAssetSizeBytes;
        await using (var src = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var dst = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
        {
            var buffer = new byte[65536];
            long received = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                received += read;
                if (totalBytes > 0)
                {
                    progress?.Report(Math.Clamp((double)received / totalBytes * 100.0, 0, 100));
                }
            }
        }

        // Verify Windows PE header ("MZ") before staging
        await using (var verify = File.OpenRead(tempFile))
        {
            var magic = new byte[2];
            if (await verify.ReadAsync(magic, ct).ConfigureAwait(false) < 2 || magic[0] != (byte)'M' || magic[1] != (byte)'Z')
            {
                File.Delete(tempFile);
                throw new InvalidDataException("Downloaded update file is not a valid Windows executable.");
            }
        }

        File.Move(tempFile, targetFile, overwrite: true);
        progress?.Report(100.0);
        _log($"[Updates] Verified & staged {release.TagName} at {targetFile}");
        return targetFile;
    }

    public void LaunchSelfUpdaterAndPrepareExit(string stagedExePath)
    {
        var currentExePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExePath) || !File.Exists(stagedExePath))
            throw new InvalidOperationException("Cannot locate running NextPad.exe or staged update.");

        var pid = Environment.ProcessId;
        var updateDir = Path.Combine(Path.GetTempPath(), "NextPadUpdate");
        Directory.CreateDirectory(updateDir);
        var scriptPath = Path.Combine(updateDir, "apply-update.ps1");
        var logPath = Path.Combine(updateDir, "update.log");
        var workDir = Path.GetDirectoryName(currentExePath) ?? AppContext.BaseDirectory;

        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Continue'");
        sb.AppendLine($"$targetPid = {pid}");
        sb.AppendLine($"$currentExe = '{currentExePath.Replace("'", "''")}'");
        sb.AppendLine($"$stagedExe = '{stagedExePath.Replace("'", "''")}'");
        sb.AppendLine($"$workDir = '{workDir.Replace("'", "''")}'");
        sb.AppendLine($"$logFile = '{logPath.Replace("'", "''")}'");
        sb.AppendLine("function Log($m) { Add-Content -Path $logFile -Value \"$(Get-Date -Format 's') $m\" -ErrorAction SilentlyContinue }");
        sb.AppendLine("Log \"Starting update replacement for PID $targetPid -> $currentExe\"");
        sb.AppendLine("# Wait up to 20 seconds for the running NextPad.exe process to exit completely");
        sb.AppendLine("for ($i = 0; $i -lt 80; $i++) {");
        sb.AppendLine("  if (-not (Get-Process -Id $targetPid -ErrorAction SilentlyContinue)) { break }");
        sb.AppendLine("  Start-Sleep -Milliseconds 250");
        sb.AppendLine("}");
        sb.AppendLine("Start-Sleep -Milliseconds 400");
        sb.AppendLine("# Retry file replacement up to 24 times (handles Windows Defender / single-file extraction lock)");
        sb.AppendLine("$replaced = $false");
        sb.AppendLine("for ($attempt = 1; $attempt -le 24; $attempt++) {");
        sb.AppendLine("  try {");
        sb.AppendLine("    Copy-Item -Path $stagedExe -Destination $currentExe -Force -ErrorAction Stop");
        sb.AppendLine("    $replaced = $true");
        sb.AppendLine("    Log \"Replaced NextPad.exe on attempt $attempt\"");
        sb.AppendLine("    break");
        sb.AppendLine("  } catch {");
        sb.AppendLine("    Log \"Attempt $attempt locked: $($_.Exception.Message)\"");
        sb.AppendLine("    Start-Sleep -Milliseconds 500");
        sb.AppendLine("  }");
        sb.AppendLine("}");
        sb.AppendLine("if ($replaced) {");
        sb.AppendLine("  Remove-Item -Path ($currentExe + '.bak') -Force -ErrorAction SilentlyContinue");
        sb.AppendLine("  Remove-Item -Path $stagedExe -Force -ErrorAction SilentlyContinue");
        sb.AppendLine("} else {");
        sb.AppendLine("  Log 'Failed to replace NextPad.exe after 24 attempts.'");
        sb.AppendLine("}");
        sb.AppendLine("Start-Process -FilePath $currentExe -WorkingDirectory $workDir");
        File.WriteAllText(scriptPath, sb.ToString(), Encoding.UTF8);

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        Process.Start(psi);
    }

    public void CleanupStaleBackup()
    {
        try
        {
            var currentExePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(currentExePath)) return;
            var bakPath = currentExePath + ".bak";
            if (File.Exists(bakPath))
            {
                File.Delete(bakPath);
                _log($"[Updates] Removed old update backup: {Path.GetFileName(bakPath)}");
            }
        }
        catch
        {
            // Ignore if locked or permissions prevent deletion
        }
    }

    public void Dispose() => _http.Dispose();
}
