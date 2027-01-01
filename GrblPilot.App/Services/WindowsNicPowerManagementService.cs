using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Text;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;

namespace GrblPilot.App.Services;

/// <summary>
/// Windows implementation of <see cref="INicPowerManagementService"/> using built-in
/// <c>NetAdapter</c> PowerShell cmdlets. The app itself stays non-elevated and portable;
/// elevation (UAC) is requested only when the operator clicks the disable button.
/// </summary>
public sealed class WindowsNicPowerManagementService : INicPowerManagementService
{
    private const int ErrorCancelled = 1223;

    private static readonly string[] EeeKeywords =
    [
        "*EEE",
        "EEELinkAdvertisement",
        "EnableGreenEthernet",
        "PowerSavingMode",
        "AutoDisableGigabit",
        "ReduceSpeedOnPowerDown",
    ];

    private readonly IDiagnosticsService? _diagnostics;

    public WindowsNicPowerManagementService(IDiagnosticsService? diagnostics = null)
    {
        _diagnostics = diagnostics;
    }

    /// <inheritdoc />
    public async Task<NicPowerStatus> InspectAsync(string? targetHost, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new NicPowerStatus
            {
                IsSupported = false,
                Summary = "Windows 전용 기능입니다.",
            };
        }

        string safeHost = SanitizeHost(targetHost);
        string keywordsLiteral = string.Join(",", EeeKeywords.Select(k => $"'{k}'"));
        string script = $$"""
            $ErrorActionPreference = 'SilentlyContinue'
            $adapter = $null
            if ('{{safeHost}}' -ne '') {
                $route = Find-NetRoute -RemoteIPAddress '{{safeHost}}' | Select-Object -First 1
                if ($route -and $route.InterfaceAlias) {
                    $adapter = Get-NetAdapter -Name $route.InterfaceAlias -Physical
                }
            }
            if (-not $adapter) {
                $adapter = Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' -and $_.MediaType -match '802\.3' } | Select-Object -First 1
            }
            if (-not $adapter) {
                Write-Output 'NONE'
                exit 0
            }
            $pm = Get-NetAdapterPowerManagement -Name $adapter.Name
            $pmOn = $null
            if ($pm) {
                $pmOn = ($pm.AllowComputerToTurnOffDevice -eq 'Enabled') -or ($pm.SelectiveSuspend -eq 'Enabled') -or ($pm.DeviceSleepOnDisconnect -eq 'Enabled')
            }
            $adv = Get-NetAdapterAdvancedProperty -Name $adapter.Name | Where-Object { @({{keywordsLiteral}}) -contains $_.RegistryKeyword }
            $eeeOn = $false
            $hasEee = $false
            foreach ($p in $adv) {
                $hasEee = $true
                if ($p.RegistryValue -contains '1' -or $p.DisplayValue -match 'Enabled|활성|사용') {
                    $eeeOn = $true
                }
            }
            $eeeText = if ($hasEee) { $eeeOn.ToString() } else { 'UNKNOWN' }
            $pmText = if ($null -ne $pmOn) { $pmOn.ToString() } else { 'UNKNOWN' }
            Write-Output "OK|$($adapter.Name)|$pmText|$eeeText"
            """;

        try
        {
            var (exitCode, stdout) = await RunPowerShellAsync(script, elevated: false, ct).ConfigureAwait(false);
            if (exitCode != 0)
                return new NicPowerStatus { IsSupported = false, Summary = "어댑터 상태 조회에 실패했습니다." };

            string line = stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .LastOrDefault(l => l.StartsWith("OK|", StringComparison.Ordinal) || l == "NONE")
                ?? string.Empty;

            if (line == "NONE" || string.IsNullOrEmpty(line))
                return new NicPowerStatus { IsSupported = false, Summary = "활성 유선 이더넷 어댑터를 찾지 못했습니다." };

            string[] parts = line.Split('|');
            if (parts.Length < 4)
                return new NicPowerStatus { IsSupported = false, Summary = "어댑터 상태 응답 형식을 해석하지 못했습니다." };

            string name = parts[1];
            bool? pm = ParseNullableBool(parts[2]);
            bool? eee = ParseNullableBool(parts[3]);

            string summary = (pm, eee) switch
            {
                (true, true) => $"{name}: 전원 관리·EEE 절전 활성",
                (true, _) => $"{name}: 전원 관리 활성",
                (_, true) => $"{name}: EEE 절전 활성",
                (false, false) => $"{name}: 전원 관리·EEE 해제됨",
                _ => $"{name}: 상태 확인됨",
            };

            return new NicPowerStatus
            {
                IsSupported = true,
                AdapterName = name,
                PowerSavingEnabled = pm,
                EeeEnabled = eee,
                Summary = summary,
            };
        }
        catch (Exception ex)
        {
            _diagnostics?.LogWarning($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [NIC] Inspect failed: {ex.Message}");
            return new NicPowerStatus { IsSupported = false, Summary = $"조회 오류: {ex.Message}" };
        }
    }

    /// <inheritdoc />
    public async Task<NicPowerDisableResult> DisablePowerSavingAsync(string? targetHost, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new NicPowerDisableResult
            {
                Success = false,
                Message = "Windows 전용 기능입니다.",
            };
        }

        NicPowerStatus before = await InspectAsync(targetHost, ct).ConfigureAwait(false);
        if (!before.IsSupported || string.IsNullOrWhiteSpace(before.AdapterName))
        {
            return new NicPowerDisableResult
            {
                Success = false,
                Message = before.Summary.Length > 0 ? before.Summary : "대상 유선 이더넷 어댑터를 찾지 못했습니다.",
            };
        }

        string safeName = before.AdapterName.Replace("'", "''");
        string keywordsLiteral = string.Join(",", EeeKeywords.Select(k => $"'{k}'"));
        string script = $$"""
            $ErrorActionPreference = 'SilentlyContinue'
            $name = '{{safeName}}'
            Disable-NetAdapterPowerManagement -Name $name -NoRestart -DeviceSleepOnDisconnect -SelectiveSuspend -WakeOnMagicPacket -WakeOnPattern
            $adv = Get-NetAdapterAdvancedProperty -Name $name | Where-Object { @({{keywordsLiteral}}) -contains $_.RegistryKeyword }
            $changed = $false
            foreach ($p in $adv) {
                if ($p.RegistryValue -notcontains '0') {
                    Set-NetAdapterAdvancedProperty -Name $name -RegistryKeyword $p.RegistryKeyword -RegistryValue 0 -NoRestart
                    $changed = $true
                }
            }
            if ($changed) {
                Restart-NetAdapter -Name $name
            }
            """;

        try
        {
            _diagnostics?.LogTrace(
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [NIC] Requesting UAC elevation to disable power saving/EEE on '{before.AdapterName}'.");

            var (exitCode, _) = await RunPowerShellAsync(script, elevated: true, ct).ConfigureAwait(false);
            if (exitCode != 0)
            {
                return new NicPowerDisableResult
                {
                    Success = false,
                    AdapterName = before.AdapterName,
                    Message = $"절전 해제 스크립트 종료 코드: {exitCode}",
                };
            }

            await Task.Delay(1500, ct).ConfigureAwait(false);
            NicPowerStatus after = await InspectAsync(targetHost, ct).ConfigureAwait(false);
            bool stillEnabled = after.PowerSavingEnabled == true || after.EeeEnabled == true;

            string msg = stillEnabled
                ? $"{before.AdapterName}: 일부 항목이 남아 있습니다 ({after.Summary}). 장치 관리자에서 확인하세요."
                : $"{before.AdapterName}: 랜 카드 전원 관리 / EEE 절전 해제 완료";

            _diagnostics?.LogTrace($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [NIC] {msg}");

            return new NicPowerDisableResult
            {
                Success = !stillEnabled,
                AdapterName = before.AdapterName,
                Message = msg,
            };
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            _diagnostics?.LogTrace($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [NIC] UAC elevation canceled by user.");
            return new NicPowerDisableResult
            {
                Success = false,
                CanceledByUser = true,
                AdapterName = before.AdapterName,
                Message = "관리자 권한(UAC) 승인이 취소되었습니다.",
            };
        }
        catch (Exception ex)
        {
            _diagnostics?.LogWarning($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [NIC] Disable failed: {ex.Message}");
            return new NicPowerDisableResult
            {
                Success = false,
                AdapterName = before.AdapterName,
                Message = $"절전 해제 실패: {ex.Message}",
            };
        }
    }

    private static string SanitizeHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return string.Empty;

        return IPAddress.TryParse(host.Trim(), out IPAddress? ip) ? ip.ToString() : string.Empty;
    }

    private static bool? ParseNullableBool(string text) => text switch
    {
        "True" => true,
        "False" => false,
        _ => null,
    };

    private static async Task<(int ExitCode, string StdOut)> RunPowerShellAsync(
        string script,
        bool elevated,
        CancellationToken ct)
    {
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        if (elevated)
        {
            psi.UseShellExecute = true;
            psi.Verb = "runas";
        }
        else
        {
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
        }

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start powershell.exe.");

        string stdout = string.Empty;
        if (!elevated)
        {
            Task<string> outTask = process.StandardOutput.ReadToEndAsync(ct);
            Task<string> errTask = process.StandardError.ReadToEndAsync(ct);
            await Task.WhenAll(outTask, errTask).ConfigureAwait(false);
            stdout = await outTask.ConfigureAwait(false);
        }

        await process.WaitForExitAsync(ct).ConfigureAwait(false);
        return (process.ExitCode, stdout);
    }
}
