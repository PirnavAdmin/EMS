using System;
using System.Collections.Generic;

namespace EmployeeManagementSystem.Configuration
{
    public static class AttendanceSecurityModes
    {
        public const string Disabled = "DISABLED";
        public const string AuditOnly = "AUDIT_ONLY";
        public const string Enforced = "ENFORCED";

        public static string Normalize(string? value, string fallback = AuditOnly)
        {
            if (string.IsNullOrWhiteSpace(value))
                return fallback;

            return value.Trim().ToUpperInvariant() switch
            {
                Disabled => Disabled,
                AuditOnly => AuditOnly,
                "AUDIT" => AuditOnly,
                Enforced => Enforced,
                _ => fallback
            };
        }
    }

    public sealed class AttendanceSecurityOptions
    {
        public const string SectionName = "AttendanceSecurity";

        public string Mode { get; set; } = AttendanceSecurityModes.AuditOnly;

        public Dictionary<string, string> TenantModeOverrides { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> PlatformModeOverrides { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);

        public List<int> AllowedOrganizationIds { get; set; } = new();

        public int ChallengeExpirySeconds { get; set; } = 180;

        public int AuthorizationExpirySeconds { get; set; } = 300;

        public int ContinuationGraceMinutes { get; set; } = 5;

        public double MaxGpsAccuracyMeters { get; set; } = 200.0;

        public int MaxLocationAgeSeconds { get; set; } = 120;

        public int DefaultGeofenceRadiusMeters { get; set; } = 150;

        /// <summary>
        /// Optional strict office geofence enforcement. Defaults to false so employees can Check In/Out
        /// from any policy-permitted location while all anti-spoofing, integrity, VPN, and anomaly checks run.
        /// Organizations or employee policies requiring office-only attendance can opt in.
        /// </summary>
        public bool RequireOfficeGeofenceInEnforcedMode { get; set; } = false;

        /// <summary>
        /// Per-organization opt-in overrides (OrganizationId or OrganizationCode -> true/false)
        /// for requiring office geofence matching on default punches.
        /// </summary>
        public Dictionary<string, bool> TenantGeofenceRequiredOverrides { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Minimum distance (meters) before evaluating implied travel speed for impossible-travel anomalies.
        /// </summary>
        public double ImpossibleTravelMinDistanceMeters { get; set; } = 10000.0;

        /// <summary>
        /// Implied travel speed threshold (km/h) above which a punch is audited as an impossible-travel anomaly.
        /// </summary>
        public double ImpossibleTravelSpeedKmhThreshold { get; set; } = 250.0;

        /// <summary>
        /// Lookback window (hours) for location jump and device switching/sharing anomaly detection.
        /// </summary>
        public int AnomalyLookbackHours { get; set; } = 24;

        /// <summary>
        /// Distance (in meters) between check-in and check-out beyond which LocationChangeReason is required.
        /// Explicitly set to 500 meters per approved mobile/backend contract.
        /// </summary>
        public double CheckoutLocationChangeThresholdMeters { get; set; } = 500.0;

        public AndroidIntegrityOptions Android { get; set; } = new();

        public WebAttendanceSecurityOptions Web { get; set; } = new();

        public IosAttestOptions Ios { get; set; } = new();

        public AttendanceSecurityRateLimitOptions RateLimit { get; set; } = new();

        public int RetentionDays { get; set; } = 180;

        public bool IsOfficeGeofenceRequired(int organizationId, string? organizationCode)
        {
            if (organizationId > 0 &&
                TenantGeofenceRequiredOverrides.TryGetValue(organizationId.ToString(), out var byId))
            {
                return byId;
            }

            if (!string.IsNullOrWhiteSpace(organizationCode) &&
                TenantGeofenceRequiredOverrides.TryGetValue(organizationCode.Trim(), out var byCode))
            {
                return byCode;
            }

            return RequireOfficeGeofenceInEnforcedMode;
        }

        public string ResolveEffectiveMode(int organizationId, string? organizationCode, string? platform)
        {
            var baseMode = AttendanceSecurityModes.Normalize(Mode, AttendanceSecurityModes.AuditOnly);

            if (!string.IsNullOrWhiteSpace(platform) &&
                PlatformModeOverrides.TryGetValue(platform.Trim(), out var platformMode) &&
                !string.IsNullOrWhiteSpace(platformMode))
            {
                baseMode = AttendanceSecurityModes.Normalize(platformMode, baseMode);
            }

            if (organizationId > 0 &&
                TenantModeOverrides.TryGetValue(organizationId.ToString(), out var byIdMode) &&
                !string.IsNullOrWhiteSpace(byIdMode))
            {
                return AttendanceSecurityModes.Normalize(byIdMode, baseMode);
            }

            if (!string.IsNullOrWhiteSpace(organizationCode) &&
                TenantModeOverrides.TryGetValue(organizationCode.Trim(), out var byCodeMode) &&
                !string.IsNullOrWhiteSpace(byCodeMode))
            {
                return AttendanceSecurityModes.Normalize(byCodeMode, baseMode);
            }

            if (AllowedOrganizationIds.Count > 0 &&
                organizationId > 0 &&
                !AllowedOrganizationIds.Contains(organizationId))
            {
                return AttendanceSecurityModes.Disabled;
            }

            return baseMode;
        }
    }

    public sealed class AndroidIntegrityOptions
    {
        public string PackageName { get; set; } = "com.pirnav.hrms";

        public bool RequireIntegrityInEnforcedMode { get; set; } = true;

        /// <summary>
        /// Staging opt-in flag to request Play Integrity tokens from Android clients even when
        /// EffectiveMode is AUDIT_ONLY. Defaults to false so dev/sideloaded builds are unaffected.
        /// </summary>
        public bool RequestIntegrityInAuditOnly { get; set; } = false;

        public List<string> AllowedAppVerdicts { get; set; } = new()
        {
            "PLAY_RECOGNIZED"
        };

        public List<string> AllowedDeviceVerdicts { get; set; } = new()
        {
            "MEETS_DEVICE_INTEGRITY",
            "MEETS_STRONG_INTEGRITY"
        };

        public bool AllowBasicIntegrityInAuditOnly { get; set; } = true;

        public int MaxTokenAgeSeconds { get; set; } = 300;

        public string GoogleCredentialsPath { get; set; } = string.Empty;
    }

    public sealed class WebAttendanceSecurityOptions
    {
        public bool AllowBrowserAttendance { get; set; } = true;

        public bool RequireGeolocation { get; set; } = true;

        public bool AllowVpnWithRiskAudit { get; set; } = true;
    }

    public sealed class IosAttestOptions
    {
        public bool Enabled { get; set; }

        public bool RequireAppAttestInEnforcedMode { get; set; }

        public string TeamId { get; set; } = string.Empty;

        public string BundleId { get; set; } = string.Empty;
    }

    public sealed class AttendanceSecurityRateLimitOptions
    {
        public int MaxChallengeRequests { get; set; } = 30;

        public int WindowSeconds { get; set; } = 60;
    }
}
