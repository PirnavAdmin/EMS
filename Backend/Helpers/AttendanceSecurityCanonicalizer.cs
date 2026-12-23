using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace EmployeeManagementSystem.Helpers
{
    public static class AttendanceSecurityCanonicalizer
    {
        public const string CanonicalTemplate =
            "ATTENDANCE_V1|{attemptId}|{challengeNonce}|{attendanceType}|{platform}|{latitude:F6}|{longitude:F6}|{accuracyMeters:F2}|{locationTimestampMs}|{deviceIdHash}";

        public static string GenerateSecureTokenBase64Url(int byteLength = 32)
        {
            var bytes = RandomNumberGenerator.GetBytes(byteLength);
            return Base64UrlEncode(bytes);
        }

        public static string BuildCanonicalPayload(
            Guid attemptId,
            string challengeNonce,
            string attendanceType,
            string platform,
            decimal latitude,
            decimal longitude,
            decimal accuracyMeters,
            long locationTimestampMs,
            string? deviceIdHash)
        {
            var latText = latitude.ToString("F6", CultureInfo.InvariantCulture);
            var lonText = longitude.ToString("F6", CultureInfo.InvariantCulture);
            var accText = accuracyMeters.ToString("F2", CultureInfo.InvariantCulture);
            var normalizedDevice = (deviceIdHash ?? string.Empty).Trim().ToLowerInvariant();

            return string.Join(
                "|",
                "ATTENDANCE_V1",
                attemptId.ToString("D"),
                challengeNonce,
                attendanceType,
                platform,
                latText,
                lonText,
                accText,
                locationTimestampMs.ToString(CultureInfo.InvariantCulture),
                normalizedDevice);
        }

        public static string ComputeRequestHashBase64Url(
            Guid attemptId,
            string challengeNonce,
            string attendanceType,
            string platform,
            decimal latitude,
            decimal longitude,
            decimal accuracyMeters,
            long locationTimestampMs,
            string? deviceIdHash)
        {
            var canonical = BuildCanonicalPayload(
                attemptId,
                challengeNonce,
                attendanceType,
                platform,
                latitude,
                longitude,
                accuracyMeters,
                locationTimestampMs,
                deviceIdHash);

            return ComputeSha256Base64Url(canonical);
        }

        public static string ComputeSha256Base64Url(string input)
        {
            var bytes = Encoding.UTF8.GetBytes(input ?? string.Empty);
            var hash = SHA256.HashData(bytes);
            return Base64UrlEncode(hash);
        }

        public static bool FixedTimeEquals(string? a, string? b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
                return false;

            var bytesA = Encoding.UTF8.GetBytes(a.Trim());
            var bytesB = Encoding.UTF8.GetBytes(b.Trim());
            return bytesA.Length == bytesB.Length &&
                   CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }
    }
}
