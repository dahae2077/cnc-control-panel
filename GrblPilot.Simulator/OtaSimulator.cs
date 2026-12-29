using System.Globalization;
using System.Security.Cryptography;

namespace GrblPilot.Simulator;

/// <summary>
/// Simulates the STM32H743 3-slot OTA bootloader protocol (<c>agent/specs/ota_protocol_spec.md</c> v1.1.0):
/// Active / Backup / Staging slots, NVS backup flag, CRC32 chunk checks, <c>seq</c> idempotency,
/// SHA-256 verification, <c>TRIAL_BOOT</c> confirm, rollback, and fault injection.
/// </summary>
public sealed class OtaSimulator
{
    public const int SlotSizeBytes = 512 * 1024;
    public const int MaxChunkBytes = 512;

    private static readonly uint[] CrcTable = BuildCrcTable();

    private readonly SimulatorConfig _config;
    private readonly VirtualMachine _machine;
    private readonly Action<string> _sendLine;

    // Persistent simulated flash slot metadata
    private string _state = "IDLE";
    private string _activeVersion;
    private string? _backupVersion;
    private bool _backupValid;
    private bool _nvsBackupValid;
    private int _rollbackReason;
    private int _attempts;

    // Active staging session
    private bool _sessionOpen;
    private int _expectedSize;
    private string _expectedSha256 = string.Empty;
    private string _stagedVersion = string.Empty;
    private int _lastWrittenSeq = -1;
    private MemoryStream? _stagingBuffer;

    // Fault injection toggles (used by tests & manual debugging)
    public bool InjectCrcErrorOnce { get; set; }
    public bool InjectHashMismatch { get; set; }
    public bool InjectTrialBootAlarm { get; set; }
    public bool FailApply { get; set; }

    public string State => _state;
    public string ActiveVersion => _activeVersion;
    public string? BackupVersion => _backupVersion;
    public bool HasValidBackup => _backupValid;
    public bool HasValidNvsBackup => _nvsBackupValid;
    public int RollbackReason => _rollbackReason;
    public int Attempts => _attempts;

    public OtaSimulator(SimulatorConfig config, VirtualMachine machine, Action<string> sendLine)
    {
        _config = config;
        _machine = machine;
        _sendLine = sendLine;
        _activeVersion = NormalizeSemVer(config.OtaFirmwareVersion);
        _backupVersion = string.IsNullOrWhiteSpace(config.OtaBackupVersion) ? null : NormalizeSemVer(config.OtaBackupVersion);
        _backupValid = _backupVersion is not null;
        _nvsBackupValid = _backupValid;
    }

    /// <summary>Builds the <c>[FW:...]</c> line appended to <c>$I+</c> per spec section 2.1.</summary>
    public string BuildIdentityLine() =>
        $"[FW:{_activeVersion}|BOARD:{_config.OtaBoardId}|MCU:{_config.OtaMcu}|HW:{_config.OtaHwRevision}|PROTO:{_config.OtaControlProtocolVersion}|OTA:{_config.OtaProtocolVersion}|SLOT:{SlotSizeBytes}|CAPS:OTA,NVS_BKP]";

    /// <summary>Builds the <c>[OTA:...]</c> line for <c>$OTA:STATUS</c> per spec section 2.2.</summary>
    public string BuildStatusLine()
    {
        string bkp = _backupValid && !string.IsNullOrWhiteSpace(_backupVersion) ? _backupVersion : "NONE";
        return $"[OTA:STATE={_state}|ACT={_activeVersion}|BKP={bkp}|BKP_OK={(_backupValid ? 1 : 0)}|NVS_BKP_OK={(_nvsBackupValid ? 1 : 0)}|RB_REASON={_rollbackReason}|ATTEMPTS={_attempts}|SLOT={SlotSizeBytes}]";
    }

    /// <summary>Handles any command starting with <c>$OTA:</c>.</summary>
    public void Handle(string cmd)
    {
        string[] parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string verb = parts[0].ToUpperInvariant();

        switch (verb)
        {
            case "$OTA:STATUS":
                _sendLine(BuildStatusLine());
                _sendLine("ok");
                break;

            case "$OTA:BEGIN":
                HandleBegin(parts);
                break;

            case "$OTA:DATA":
                HandleData(parts);
                break;

            case "$OTA:END":
                HandleEnd();
                break;

            case "$OTA:APPLY":
                HandleApply();
                break;

            case "$OTA:CONFIRM":
                HandleConfirm();
                break;

            case "$OTA:ROLLBACK":
                HandleRollback();
                break;

            case "$OTA:ABORT":
                ResetSession();
                if (_state == "STAGED")
                    _state = "IDLE";
                _sendLine("ok ABORT");
                break;

            default:
                _sendLine("[MSG:OTA:UNSUPPORTED]");
                _sendLine("error:20");
                break;
        }
    }

    private void HandleBegin(string[] parts)
    {
        if (!IsMachineSafe())
        {
            _sendLine("[MSG:OTA:NOT_IDLE]");
            _sendLine("error:8");
            return;
        }

        if (_state is not ("IDLE" or "ROLLED_BACK"))
        {
            _sendLine("[MSG:OTA:NOT_IDLE]");
            _sendLine("error:8");
            return;
        }

        if (parts.Length < 4 ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int size) ||
            size <= 0 || size > SlotSizeBytes)
        {
            _sendLine("[MSG:OTA:SIZE_INVALID]");
            _sendLine("error:2");
            return;
        }

        string sha = parts[2].Trim().ToLowerInvariant();
        if (sha.Length != 64 || !sha.All(Uri.IsHexDigit))
        {
            _sendLine("[MSG:OTA:HASH_MISMATCH]");
            _sendLine("error:2");
            return;
        }

        _expectedSize = size;
        _expectedSha256 = sha;
        _stagedVersion = parts[3].Trim();
        _lastWrittenSeq = -1;
        _stagingBuffer?.Dispose();
        _stagingBuffer = new MemoryStream(size);
        _sessionOpen = true;

        _sendLine($"ok OTA {MaxChunkBytes} {SlotSizeBytes}");
    }

    private void HandleData(string[] parts)
    {
        if (!_sessionOpen || _stagingBuffer is null)
        {
            _sendLine("[MSG:OTA:SESSION_MISSING]");
            _sendLine("error:3");
            return;
        }

        if (parts.Length < 4 ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int seq) ||
            seq < 0)
        {
            _sendLine("[MSG:OTA:SEQ_MISMATCH]");
            _sendLine("error:2");
            return;
        }

        // Idempotent retry of the last written sequence number (spec section 3 rule 7).
        if (seq == _lastWrittenSeq)
        {
            _sendLine($"ok {seq}");
            return;
        }

        if (seq != _lastWrittenSeq + 1)
        {
            _sendLine("[MSG:OTA:SEQ_MISMATCH]");
            _sendLine("error:3");
            return;
        }

        if (InjectCrcErrorOnce)
        {
            InjectCrcErrorOnce = false;
            _sendLine("[MSG:OTA:CRC_MISMATCH]");
            _sendLine("error:3");
            return;
        }

        byte[] chunk;
        try
        {
            chunk = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            _sendLine("[MSG:OTA:BASE64_INVALID]");
            _sendLine("error:2");
            return;
        }

        string actualCrc = ComputeCrc32Hex(chunk);
        string expectedCrc = parts[2].Trim().ToLowerInvariant();
        if (!string.Equals(actualCrc, expectedCrc, StringComparison.Ordinal))
        {
            _sendLine("[MSG:OTA:CRC_MISMATCH]");
            _sendLine("error:3");
            return;
        }

        if (_stagingBuffer.Length + chunk.Length > _expectedSize)
        {
            _sendLine("[MSG:OTA:SIZE_INVALID]");
            _sendLine("error:11");
            return;
        }

        _stagingBuffer.Write(chunk, 0, chunk.Length);
        _lastWrittenSeq = seq;
        _sendLine($"ok {seq}");
    }

    private void HandleEnd()
    {
        if (!_sessionOpen || _stagingBuffer is null)
        {
            _sendLine("[MSG:OTA:SESSION_MISSING]");
            _sendLine("error:3");
            return;
        }

        byte[] payload = _stagingBuffer.ToArray();
        string actualSha = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();

        if (InjectHashMismatch || payload.Length != _expectedSize || !string.Equals(actualSha, _expectedSha256, StringComparison.Ordinal))
        {
            ResetSession();
            _rollbackReason = 4; // STAGING_CORRUPT
            _sendLine("[MSG:OTA:HASH_MISMATCH]");
            _sendLine("error:3");
            return;
        }

        _state = "STAGED";
        _sendLine("ok VERIFIED");
    }

    private void HandleApply()
    {
        if (_state != "STAGED" || FailApply)
        {
            _sendLine("[MSG:OTA:SESSION_MISSING]");
            _sendLine("error:3");
            return;
        }

        // Simulate bootloader: Active → Backup, NVS → NVS Backup, Staging → Active, state = TRIAL_BOOT
        _backupVersion = _activeVersion;
        _backupValid = true;
        _nvsBackupValid = true;
        _activeVersion = _stagedVersion;
        _state = "TRIAL_BOOT";
        _attempts = 1;
        ResetSession();

        if (InjectTrialBootAlarm)
            _machine.SetState(GrblState.Alarm, 1);

        _sendLine("ok REBOOTING");
    }

    private void HandleConfirm()
    {
        if (_state != "TRIAL_BOOT")
        {
            _sendLine("[MSG:OTA:NOT_TRIAL_BOOT]");
            _sendLine("error:3");
            return;
        }

        _state = "IDLE";
        _attempts = 0;
        _rollbackReason = 0;
        _sendLine("ok CONFIRMED");
    }

    private void HandleRollback()
    {
        if (!IsMachineSafe() && _state != "TRIAL_BOOT")
        {
            _sendLine("[MSG:OTA:NOT_IDLE]");
            _sendLine("error:8");
            return;
        }

        if (!_backupValid || string.IsNullOrWhiteSpace(_backupVersion))
        {
            _sendLine("[MSG:OTA:NO_BACKUP]");
            _sendLine("error:3");
            return;
        }

        // Restore Backup → Active and clear alarm
        _activeVersion = _backupVersion;
        _state = "ROLLED_BACK";
        _rollbackReason = 1; // MANUAL
        _attempts = 0;
        _machine.SetState(GrblState.Idle);
        ResetSession();

        _sendLine("ok REBOOTING");
    }

    private bool IsMachineSafe() =>
        _machine.State == GrblState.Idle && !_machine.SpindleCW && !_machine.SpindleCCW;

    private void ResetSession()
    {
        _sessionOpen = false;
        _expectedSize = 0;
        _expectedSha256 = string.Empty;
        _stagedVersion = string.Empty;
        _lastWrittenSeq = -1;
        _stagingBuffer?.Dispose();
        _stagingBuffer = null;
    }

    private static string NormalizeSemVer(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "1.0.0";
        string s = raw.Trim().TrimStart('v', 'V');
        return string.IsNullOrWhiteSpace(s) ? "1.0.0" : s;
    }

    public static string ComputeCrc32Hex(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data)
            crc = (crc >> 8) ^ CrcTable[(crc ^ b) & 0xFF];
        return (crc ^ 0xFFFFFFFFu).ToString("x8");
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint crc = i;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            table[i] = crc;
        }
        return table;
    }
}
