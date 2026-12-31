using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Configuration;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.AttendanceSecurity;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Xunit;

namespace EmployeeManagementSystem.Tests.AttendanceSecurity
{
    public class AttendanceSecurityTests : IDisposable
    {
        private readonly SqliteConnection _conn;
        private readonly AppDbContext _db;

        public AttendanceSecurityTests()
        {
            _conn = new SqliteConnection("DataSource=:memory:");
            _conn.Open();

            var opts = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_conn)
                .Options;
            _db = new AppDbContext(opts);
            _db.Database.EnsureCreated();

            _db.Employees.Add(new Employee
            {
                Id = 1,
                OrganizationId = 1,
                Employee_Id = "EMP-100",
                Name = "Test Employee",
                Email = "emp100@pirnav.com",
                Status = "Active",
                JoiningDate = new DateTime(2025, 1, 1)
            });
            _db.SaveChanges();
        }

        public void Dispose()
        {
            _db.Dispose();
            _conn.Dispose();
        }

        private sealed class StaticOptionsMonitor<T> : IOptionsMonitor<T>
        {
            public StaticOptionsMonitor(T value) => CurrentValue = value;
            public T CurrentValue { get; }
            public T Get(string? name) => CurrentValue;
            public IDisposable? OnChange(Action<T, string?> listener) => null;
        }

        private sealed class NoOpSchemaInitializer : IAttendanceSecuritySchemaInitializer
        {
            public Task EnsureSchemaAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
            public Task EnsureAllTenantsSchemaAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        }

        private sealed class StubTenantProvider : ITenantProvider
        {
            public string? GetCurrentTenant() => "pirnav";
            public string? GetCurrentOrganizationCode() => "pirnav";
            public string GetTenantConnectionString() => string.Empty;
            public void SetCurrentTenant(string organizationCode) { }
            public bool HasConflictingTenantHeader(out string? headerOrgCode, out string? claimOrgCode)
            {
                headerOrgCode = null;
                claimOrgCode = null;
                return false;
            }
        }

        private sealed class StubPlayIntegrityVerifier : IPlayIntegrityVerifier
        {
            public Func<string, string, PlayIntegrityVerificationResult>? Handler { get; set; }
            public Task<PlayIntegrityVerificationResult> VerifyStandardTokenAsync(
                string integrityToken,
                string expectedRequestHash,
                CancellationToken cancellationToken = default)
            {
                if (Handler != null)
                    return Task.FromResult(Handler(integrityToken, expectedRequestHash));

                return Task.FromResult(new PlayIntegrityVerificationResult
                {
                    IsValid = true,
                    Status = "Passed",
                    PackageName = "com.pirnav.hrms",
                    RequestHash = expectedRequestHash,
                    AppRecognitionVerdict = "PLAY_RECOGNIZED",
                    DeviceRecognitionVerdicts = new[] { "MEETS_DEVICE_INTEGRITY" },
                    RequestTimestampMillis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                });
            }
        }

        private static ClaimsPrincipal MakeEmployeePrincipal() =>
            new(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, "Employee"),
                new Claim("EmployeeId", "EMP-100"),
                new Claim("OrganizationId", "1"),
                new Claim("OrganizationCode", "pirnav"),
                new Claim(ClaimTypes.Email, "emp100@pirnav.com")
            }, "TestAuth"));

        private AttendanceSecurityService CreateService(
            AttendanceSecurityOptions options,
            IPlayIntegrityVerifier? verifier = null)
        {
            var httpCtx = new DefaultHttpContext();
            var accessor = new HttpContextAccessor { HttpContext = httpCtx };
            return new AttendanceSecurityService(
                _db,
                new StubTenantProvider(),
                verifier ?? new StubPlayIntegrityVerifier(),
                new NoOpSchemaInitializer(),
                new StaticOptionsMonitor<AttendanceSecurityOptions>(options),
                new MemoryCache(new MemoryCacheOptions()),
                accessor);
        }

        private static VerifyAttendanceSecurityRequestDto BuildVerifyRequest(
            Guid attemptId,
            string platform = "Android",
            string? integrityToken = null,
            bool? isVpn = false,
            Guid? faceSessionId = null) =>
            new()
            {
                AttemptId = attemptId,
                Platform = platform,
                Latitude = 17.440081m,
                Longitude = 78.348915m,
                AccuracyMeters = 12m,
                LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                IsMockLocationReported = false,
                IntegrityToken = integrityToken,
                DeviceIdHash = "device-hash-001",
                AppVersion = "1.0.3",
                IsVpnOrProxyDetected = isVpn,
                NetworkTransport = isVpn == true ? "vpn" : "wifi",
                FaceVerificationSessionId = faceSessionId
            };

        private static string BuildGooglePayload(
            string requestPackage = "com.pirnav.hrms",
            string appPackage = "com.pirnav.hrms",
            string requestHash = "",
            long? timestampMillis = null,
            string appVerdict = "PLAY_RECOGNIZED",
            params string[] deviceVerdicts)
        {
            var ts = timestampMillis ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return JsonSerializer.Serialize(new
            {
                tokenPayloadExternal = new
                {
                    requestDetails = new
                    {
                        requestPackageName = requestPackage,
                        requestHash,
                        timestampMillis = ts
                    },
                    appIntegrity = new
                    {
                        appRecognitionVerdict = appVerdict,
                        packageName = appPackage
                    },
                    deviceIntegrity = new
                    {
                        deviceRecognitionVerdict = deviceVerdicts
                    }
                }
            });
        }

        // 1. AUDIT_ONLY Android challenge requesting evidence
        [Fact]
        public async Task Challenge_AuditOnly_Android_WithStagingOptIn_SetsRequireIntegrityTokenTrue()
        {
            var opts = new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.AuditOnly,
                Android = new AndroidIntegrityOptions { RequestIntegrityInAuditOnly = true }
            };
            var svc = CreateService(opts);

            var challenge = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto
            {
                AttendanceType = "CheckIn",
                Platform = "Android"
            });

            Assert.Equal("AUDIT_ONLY", challenge.EffectiveMode);
            Assert.True(challenge.RequireIntegrityToken);
        }

        // 2. Staging configuration disabled
        [Fact]
        public async Task Challenge_AuditOnly_Android_WithOptInDisabled_SetsRequireIntegrityTokenFalse()
        {
            var opts = new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.AuditOnly,
                Android = new AndroidIntegrityOptions { RequestIntegrityInAuditOnly = false }
            };
            var svc = CreateService(opts);

            var challenge = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto
            {
                AttendanceType = "CheckIn",
                Platform = "Android"
            });

            Assert.Equal("AUDIT_ONLY", challenge.EffectiveMode);
            Assert.False(challenge.RequireIntegrityToken);
        }

        // 3. ENFORCED behavior unchanged
        [Fact]
        public async Task Enforced_MissingOrInvalidToken_RejectsVerify_And_ChallengeRequestsToken()
        {
            var opts = new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.Enforced,
                Android = new AndroidIntegrityOptions { RequireIntegrityInEnforcedMode = true, RequestIntegrityInAuditOnly = false }
            };
            var svc = CreateService(opts);

            var challenge = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto
            {
                AttendanceType = "CheckIn",
                Platform = "Android"
            });
            Assert.True(challenge.RequireIntegrityToken);

            var res = await svc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(challenge.AttemptId, "Android", integrityToken: null));
            Assert.False(res.Authorized);
            Assert.Equal("INTEGRITY_TOKEN_MISSING", res.ErrorCode);
            Assert.Equal("Missing", res.IntegrityStatus);
        }

        // 4. Missing token in AUDIT_ONLY
        [Fact]
        public async Task AuditOnly_MissingToken_AuthorizesAndRecordsMissing()
        {
            var opts = new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.AuditOnly,
                Android = new AndroidIntegrityOptions { RequestIntegrityInAuditOnly = true }
            };
            var svc = CreateService(opts);

            var challenge = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto
            {
                AttendanceType = "CheckIn",
                Platform = "Android"
            });

            var res = await svc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(challenge.AttemptId, "Android", integrityToken: null));
            Assert.True(res.Authorized);
            Assert.False(string.IsNullOrWhiteSpace(res.SecurityAuthorizationToken));
            Assert.Equal("Missing", res.IntegrityStatus);
            Assert.Equal("INTEGRITY_TOKEN_MISSING", res.ErrorCode);
        }

        // 5. Valid decoded Google response
        [Fact]
        public async Task Verify_ValidPlayIntegrityToken_RecordsPassedAndVerdicts()
        {
            var opts = new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.AuditOnly,
                Android = new AndroidIntegrityOptions { RequestIntegrityInAuditOnly = true }
            };
            var verifier = new StubPlayIntegrityVerifier
            {
                Handler = (tok, expectedHash) =>
                {
                    var json = BuildGooglePayload("com.pirnav.hrms", "com.pirnav.hrms", expectedHash, null, "PLAY_RECOGNIZED", "MEETS_DEVICE_INTEGRITY");
                    return GooglePlayIntegrityVerifier.EvaluateDecodedPayload(json, "com.pirnav.hrms", expectedHash, opts.Android);
                }
            };
            var svc = CreateService(opts, verifier);

            var challenge = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto
            {
                AttendanceType = "CheckIn",
                Platform = "Android"
            });
            var res = await svc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(challenge.AttemptId, "Android", integrityToken: "valid-token"));

            Assert.True(res.Authorized);
            Assert.Equal("Passed", res.IntegrityStatus);
            Assert.Null(res.ErrorCode);

            var attempt = await _db.AttendanceSecurityAttempts.AsNoTracking().SingleAsync(a => a.Id == challenge.AttemptId);
            Assert.Equal("Passed", attempt.IntegrityStatus);
            Assert.Equal("com.pirnav.hrms", attempt.AppPackageName);
            Assert.Equal("PLAY_RECOGNIZED", attempt.AppRecognitionVerdict);
            Assert.Equal("MEETS_DEVICE_INTEGRITY", attempt.DeviceRecognitionVerdicts);
        }

        // 6. Invalid or mismatched requestHash
        [Fact]
        public void EvaluatePayload_MismatchedRequestHash_Fails()
        {
            var opts = new AndroidIntegrityOptions();
            var json = BuildGooglePayload("com.pirnav.hrms", "com.pirnav.hrms", "wrong-hash", null, "PLAY_RECOGNIZED", "MEETS_DEVICE_INTEGRITY");
            var res = GooglePlayIntegrityVerifier.EvaluateDecodedPayload(json, "com.pirnav.hrms", "expected-hash", opts);

            Assert.False(res.IsValid);
            Assert.Equal("INTEGRITY_REQUEST_HASH_MISMATCH", res.ErrorCode);
        }

        // 7. Incorrect Android package name
        [Fact]
        public void EvaluatePayload_PackageMismatch_Fails()
        {
            var opts = new AndroidIntegrityOptions();
            var json = BuildGooglePayload("com.other.app", "com.other.app", "expected-hash", null, "PLAY_RECOGNIZED", "MEETS_DEVICE_INTEGRITY");
            var res = GooglePlayIntegrityVerifier.EvaluateDecodedPayload(json, "com.pirnav.hrms", "expected-hash", opts);

            Assert.False(res.IsValid);
            Assert.Equal("INTEGRITY_PACKAGE_MISMATCH", res.ErrorCode);
        }

        // 8. Expired or stale integrity evidence
        [Fact]
        public void EvaluatePayload_ExpiredTimestamp_Fails()
        {
            var opts = new AndroidIntegrityOptions { MaxTokenAgeSeconds = 300 };
            var staleMs = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeMilliseconds();
            var json = BuildGooglePayload("com.pirnav.hrms", "com.pirnav.hrms", "expected-hash", staleMs, "PLAY_RECOGNIZED", "MEETS_DEVICE_INTEGRITY");
            var res = GooglePlayIntegrityVerifier.EvaluateDecodedPayload(json, "com.pirnav.hrms", "expected-hash", opts);

            Assert.False(res.IsValid);
            Assert.Equal("INTEGRITY_TOKEN_EXPIRED", res.ErrorCode);
        }

        // 9. Unrecognized app verdict
        [Fact]
        public void EvaluatePayload_UnrecognizedAppVerdict_Fails()
        {
            var opts = new AndroidIntegrityOptions();
            var json = BuildGooglePayload("com.pirnav.hrms", "com.pirnav.hrms", "expected-hash", null, "UNRECOGNIZED_VERSION", "MEETS_DEVICE_INTEGRITY");
            var res = GooglePlayIntegrityVerifier.EvaluateDecodedPayload(json, "com.pirnav.hrms", "expected-hash", opts);

            Assert.False(res.IsValid);
            Assert.Equal("INTEGRITY_APP_UNRECOGNIZED", res.ErrorCode);
        }

        // 10. Device verdict failures
        [Fact]
        public void EvaluatePayload_DeviceVerdictFailure_Fails()
        {
            var opts = new AndroidIntegrityOptions();
            var json = BuildGooglePayload("com.pirnav.hrms", "com.pirnav.hrms", "expected-hash", null, "PLAY_RECOGNIZED", "MEETS_BASIC_INTEGRITY");
            var res = GooglePlayIntegrityVerifier.EvaluateDecodedPayload(json, "com.pirnav.hrms", "expected-hash", opts);

            Assert.False(res.IsValid);
            Assert.Equal("INTEGRITY_DEVICE_UNTRUSTED", res.ErrorCode);
        }

        // 11. Google API timeout/unavailability
        [Fact]
        public async Task Verify_GoogleApiUnavailable_AuditsInAuditOnly_RejectsInEnforced()
        {
            var unavailableVerifier = new StubPlayIntegrityVerifier
            {
                Handler = (_, _) => new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    ServiceUnavailable = true,
                    Status = "Unavailable",
                    ErrorCode = "INTEGRITY_UNAVAILABLE",
                    FailureReason = "Play Integrity timed out."
                }
            };

            var auditSvc = CreateService(new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.AuditOnly,
                Android = new AndroidIntegrityOptions { RequestIntegrityInAuditOnly = true }
            }, unavailableVerifier);

            var c1 = await auditSvc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto { AttendanceType = "CheckIn", Platform = "Android" });
            var r1 = await auditSvc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(c1.AttemptId, "Android", integrityToken: "tok"));
            Assert.True(r1.Authorized);
            Assert.Equal("Unavailable", r1.IntegrityStatus);
            Assert.Equal("INTEGRITY_UNAVAILABLE", r1.ErrorCode);

            var enforcedSvc = CreateService(new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.Enforced,
                Android = new AndroidIntegrityOptions { RequireIntegrityInEnforcedMode = true }
            }, unavailableVerifier);

            var c2 = await enforcedSvc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto { AttendanceType = "CheckIn", Platform = "Android" });
            var r2 = await enforcedSvc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(c2.AttemptId, "Android", integrityToken: "tok"));
            Assert.False(r2.Authorized);
            Assert.Equal("INTEGRITY_UNAVAILABLE", r2.ErrorCode);
        }

        // 12. VPN-on and VPN-off behavior unchanged
        [Fact]
        public async Task Verify_VpnOnAndOff_PreservedInAuditOnly()
        {
            var opts = new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.AuditOnly,
                Android = new AndroidIntegrityOptions { RequestIntegrityInAuditOnly = true }
            };
            var svc = CreateService(opts);

            var cOff = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto { AttendanceType = "CheckIn", Platform = "Android" });
            var rOff = await svc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(cOff.AttemptId, "Android", integrityToken: "tok", isVpn: false));
            Assert.True(rOff.Authorized);
            Assert.DoesNotContain("VPN_OR_PROXY_SIGNAL", rOff.RiskSignals);

            var cOn = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto { AttendanceType = "CheckOut", Platform = "Android" });
            var rOn = await svc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(cOn.AttemptId, "Android", integrityToken: "tok", isVpn: true));
            Assert.True(rOn.Authorized);
            Assert.Contains("VPN_OR_PROXY_SIGNAL", rOn.RiskSignals);
        }

        // 13. Web and iOS behavior unchanged
        [Fact]
        public async Task ChallengeAndVerify_WebAndIos_Unchanged()
        {
            var opts = new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.AuditOnly,
                Android = new AndroidIntegrityOptions { RequestIntegrityInAuditOnly = true }
            };
            var svc = CreateService(opts);

            var webChallenge = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto { AttendanceType = "CheckIn", Platform = "Web" });
            Assert.False(webChallenge.RequireIntegrityToken);
            var webVerify = await svc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(webChallenge.AttemptId, "Web"));
            Assert.True(webVerify.Authorized);
            Assert.Equal("WebPolicyChecked", webVerify.IntegrityStatus);

            var iosChallenge = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto { AttendanceType = "CheckIn", Platform = "iOS" });
            Assert.False(iosChallenge.RequireIntegrityToken);
            var iosVerify = await svc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(iosChallenge.AttemptId, "iOS"));
            Assert.True(iosVerify.Authorized);
            Assert.Equal("NotApplicable", iosVerify.IntegrityStatus);
        }

        // 14. Face Verification and attendance authorization consumption unchanged
        [Fact]
        public async Task AttendanceAuthorization_PreservesFaceSession_And_SingleUseToken()
        {
            var opts = new AttendanceSecurityOptions
            {
                Mode = AttendanceSecurityModes.AuditOnly,
                Android = new AndroidIntegrityOptions { RequestIntegrityInAuditOnly = true }
            };
            var svc = CreateService(opts);
            var faceSessionId = Guid.NewGuid();

            var challenge = await svc.CreateChallengeAsync(MakeEmployeePrincipal(), new CreateAttendanceChallengeRequestDto { AttendanceType = "CheckIn", Platform = "Android" });
            var verify = await svc.VerifySecurityAsync(MakeEmployeePrincipal(), BuildVerifyRequest(challenge.AttemptId, "Android", integrityToken: "tok", faceSessionId: faceSessionId));
            Assert.True(verify.Authorized);

            var employee = await _db.Employees.SingleAsync(e => e.Employee_Id == "EMP-100");
            var val1 = await svc.ValidateAuthorizationForAttendanceAsync(
                employee, 1, "CheckIn", challenge.AttemptId, verify.SecurityAuthorizationToken,
                17.440081m, 78.348915m, MakeEmployeePrincipal());
            Assert.True(val1.IsAllowed);
            Assert.True(val1.ShouldConsumeAuthorization);

            var preConsumeAttempt = await _db.AttendanceSecurityAttempts.AsNoTracking().SingleAsync(a => a.Id == challenge.AttemptId);
            var consumed = await svc.ConsumeAuthorizationAtomicallyAsync(
                challenge.AttemptId, preConsumeAttempt.AuthorizationTokenHash!, "EMP-100", 1, "CheckIn");
            Assert.True(consumed);

            _db.ChangeTracker.Clear();

            var val2 = await svc.ValidateAuthorizationForAttendanceAsync(
                employee, 1, "CheckIn", challenge.AttemptId, verify.SecurityAuthorizationToken,
                17.440081m, 78.348915m, MakeEmployeePrincipal());
            Assert.False(val2.IsAllowed);
            Assert.Equal("SECURITY_AUTHORIZATION_REUSED", val2.ErrorCode);

            var attempt = await _db.AttendanceSecurityAttempts.AsNoTracking().SingleAsync(a => a.Id == challenge.AttemptId);
            Assert.Equal(faceSessionId, attempt.FaceVerificationSessionId);
            Assert.Equal("Consumed", attempt.Status);
        }
    }
}
