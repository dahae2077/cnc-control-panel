/*
 * FirmwareCompatibilityEvaluator.cs - part of GrblPilot Core library
 *
 * 3-level compatibility evaluator (Compatible / Degraded / Incompatible) and OTA check status
 * rules from docs/firmware-update-design.md section 4.3 & agent/specs/ota_protocol_spec.md section 2.1.
 */

namespace GrblPilot.Core.Updates;

/// <summary>Evaluates controller firmware compatibility against the running app and a release manifest.</summary>
public static class FirmwareCompatibilityEvaluator
{
    public static readonly string[] DefaultOptionalCapabilities = ["OTA", "NVS_BKP"];

    /// <summary>
    /// Classifies a connected controller into <see cref="FirmwareCompatibilityLevel.Compatible"/>,
    /// <see cref="FirmwareCompatibilityLevel.Degraded"/>, or <see cref="FirmwareCompatibilityLevel.Incompatible"/>.
    /// </summary>
    public static FirmwareCompatibilityResult EvaluateController(
        FirmwareBoardIdentity identity,
        FirmwareUpdaterOptions options,
        IEnumerable<string>? requiredOptionalCapabilities = null)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(options);

        if (!string.Equals(identity.BoardId, options.ExpectedBoardId, StringComparison.Ordinal))
        {
            return new FirmwareCompatibilityResult(
                FirmwareCompatibilityLevel.Incompatible,
                $"보드 ID 불일치 (기대: {options.ExpectedBoardId}, 실제: {identity.BoardId})",
                [],
                "지원되지 않는 하드웨어입니다. 연결된 컨트롤러를 확인하세요.");
        }

        if (!string.Equals(identity.Mcu, options.ExpectedMcu, StringComparison.OrdinalIgnoreCase))
        {
            return new FirmwareCompatibilityResult(
                FirmwareCompatibilityLevel.Incompatible,
                $"MCU 불일치 (기대: {options.ExpectedMcu}, 실제: {identity.Mcu})",
                [],
                "지원되지 않는 MCU입니다. 연결된 컨트롤러를 확인하세요.");
        }

        if (identity.ControlProtocolVersion < options.MinSupportedProto)
        {
            return new FirmwareCompatibilityResult(
                FirmwareCompatibilityLevel.Incompatible,
                $"펌웨어 제어 프로토콜이 구형입니다 (PROTO:{identity.ControlProtocolVersion}, 최소 요구: {options.MinSupportedProto}).",
                [],
                "지금 펌웨어 업데이트",
                RequiresFirmwareUpdate: true);
        }

        if (identity.ControlProtocolVersion > options.MaxSupportedProto)
        {
            return new FirmwareCompatibilityResult(
                FirmwareCompatibilityLevel.Incompatible,
                $"펌웨어 제어 프로토콜이 현재 앱보다 신형입니다 (PROTO:{identity.ControlProtocolVersion}, 최대 지원: {options.MaxSupportedProto}).",
                [],
                "제어기 앱 업데이트",
                RequiresAppUpdate: true);
        }

        var missing = new List<string>();
        foreach (string cap in requiredOptionalCapabilities ?? DefaultOptionalCapabilities)
        {
            if (!identity.HasCapability(cap))
                missing.Add(cap);
        }

        if (identity.OtaProtocolVersion == 0 && !missing.Contains("OTA", StringComparer.OrdinalIgnoreCase))
            missing.Add("OTA");

        if (missing.Count > 0)
        {
            return new FirmwareCompatibilityResult(
                FirmwareCompatibilityLevel.Degraded,
                $"부분 호환: 일부 기능 미지원 ({string.Join(", ", missing)})",
                missing,
                "지금 펌웨어 업데이트",
                RequiresFirmwareUpdate: true);
        }

        return new FirmwareCompatibilityResult(
            FirmwareCompatibilityLevel.Compatible,
            "완전 호환",
            []);
    }

    /// <summary>Determines whether a remote firmware manifest can be applied to the connected controller.</summary>
    public static FirmwareCheckStatus EvaluateRelease(
        FirmwareBoardIdentity? device,
        FirmwareReleaseManifest manifest,
        string appVersion,
        IReadOnlyCollection<string> blockedVersions,
        FirmwareUpdaterOptions options,
        bool includeBlocked = false)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);

        if (!string.Equals(manifest.BoardId, options.ExpectedBoardId, StringComparison.Ordinal) ||
            !string.Equals(manifest.Mcu, options.ExpectedMcu, StringComparison.OrdinalIgnoreCase))
            return FirmwareCheckStatus.IncompatibleHardware;

        if (device is not null)
        {
            if (!string.Equals(device.BoardId, manifest.BoardId, StringComparison.Ordinal) ||
                !string.Equals(device.Mcu, manifest.Mcu, StringComparison.OrdinalIgnoreCase) ||
                device.HwRevision < manifest.MinHwRevision ||
                manifest.AppBin.SizeBytes <= 0 ||
                manifest.AppBin.SizeBytes > device.SlotSizeBytes)
                return FirmwareCheckStatus.IncompatibleHardware;

            if (device.OtaProtocolVersion == 0 || device.OtaProtocolVersion < manifest.MinOtaProtocolVersion)
                return FirmwareCheckStatus.OtaNotSupported;
        }

        if (SemanticVersion.TryParse(appVersion, out var localApp) &&
            SemanticVersion.TryParse(manifest.MinAppVersion, out var minApp) &&
            localApp < minApp)
            return FirmwareCheckStatus.RequiresAppUpdate;

        if (device is not null)
        {
            bool isNewer = SemanticVersion.TryParse(manifest.Version, out var remoteVer) &&
                           SemanticVersion.TryParse(device.FirmwareVersion, out var currentVer)
                ? remoteVer > currentVer
                : !string.Equals(manifest.Version, device.FirmwareVersion, StringComparison.OrdinalIgnoreCase);

            if (!isNewer)
                return FirmwareCheckStatus.UpToDate;
        }

        bool isBlocked = blockedVersions.Any(v =>
            string.Equals(v, manifest.Version, StringComparison.OrdinalIgnoreCase));
        if (isBlocked && !includeBlocked)
            return FirmwareCheckStatus.BlockedVersion;

        return FirmwareCheckStatus.UpdateAvailable;
    }
}
