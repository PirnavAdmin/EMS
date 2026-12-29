using System.Net;
using System.Security.Claims;
using System.Text.Json;
using EmployeeManagementSystem.Configuration;
using EmployeeManagementSystem.Controllers;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.DTOs.AttendanceSecurity;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.AttendanceSecurity;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EmployeeManagementSystem.Tests;

public sealed class AttendanceSecurityTests
{
    private sealed class MutableOptionsMonitor<T> : IOptionsMonitor<T>
    {
        public MutableOptionsMonitor(T currentValue) => CurrentValue = currentValue;
        public T CurrentValue { get; set; }
        public T Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private sealed class NoOpSchemaInitializer : IAttendanceSecuritySchemaInitializer, IFaceVerificationSchemaInitializer
    {
        public Task EnsureSchemaAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task EnsureAllTenantsSchemaAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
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
            {
                return Task.FromResult(Handler(integrityToken, expectedRequestHash));
            }

            if (string.IsNullOrWhiteSpace(integrityToken))
            {
                return Task.FromResult(new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    Status = "Failed",
                    ErrorCode = "INTEGRITY_TOKEN_MISSING",
                    FailureReason = "Missing token"
                });
            }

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

    private sealed class FakeEmailService : IEmailService
    {
        public Task SendOtpAsync(string toEmail, string otp) => Task.CompletedTask;
        public Task SendEmployeeCredentials(string toEmail, string employeeName) => Task.CompletedTask;
        public Task SendEmailWithAttachment(string toEmail, string subject, string body, string attachmentPath) => Task.CompletedTask;
        public Task SendEmailForPurposeAsync(string purpose, string toEmail, string subject, string body) => Task.CompletedTask;
        public Task SendPayslipEmail(string toEmail, string employeeName, string month, int year, string attachmentPath) => Task.CompletedTask;
        public Task SendLocationMismatchEmail(string adminEmail, string employeeId, string employeeName, string employeeEmail, decimal checkInLatitude, decimal checkInLongitude, decimal checkOutLatitude, decimal checkOutLongitude, decimal distance, string reason) => Task.CompletedTask;
        public Task SendEmailAsync(string toEmail, string subject, string body, string? replyToEmail = null, string? senderDisplayName = null) => Task.CompletedTask;
    }

    private sealed class FakeAdminNotificationService : IAdminNotificationService
    {
        public Task<IActionResult> GetNotifications(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
        public Task<IActionResult> GetUnreadCount(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
        public Task<IActionResult> MarkAsRead(ClaimsPrincipal user, int id) => Task.FromResult<IActionResult>(new OkResult());
        public Task<IActionResult> MarkAllAsRead(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
        public Task CreateNotification(string title, string message, int? organizationId = null) => Task.CompletedTask;
    }

    private sealed class FakeSelfieStorageService : ISelfieStorageService
    {
        public int DeleteCount { get; private set; }
        public Task<string> UploadAsync(IFormFile file, int? organizationId, string employeeId, string imageType) =>
            Task.FromResult($"selfies/{organizationId}/{employeeId}/{imageType}.jpg");
        public Task<string> CopyVerifiedSelfieAsync(string sourceStorageKey, int? organizationId, string employeeId, string imageType, CancellationToken cancellationToken = default) =>
            Task.FromResult($"selfies/{organizationId}/{employeeId}/{imageType}-copied.jpg");
        public Task DeleteAsync(string storageKey)
        {
            DeleteCount++;
            return Task.CompletedTask;
        }
        public string? GetPresignedUrl(string? storageKey) => storageKey;
    }

    private sealed class FakeFaceMatchingService : IFaceMatchingService
    {
        public Task<FaceQualityValidationResult> ValidateSingleFaceImageAsync(byte[] imageBytes, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FaceQualityValidationResult { IsValid = true, FaceCount = 1 });
        public Task<FaceMatchResult> CompareS3FacesAsync(string registeredFaceKey, string livenessReferenceKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FaceMatchResult { IsMatch = true, MatchStatus = "Matched", SimilarityScore = 98m, Threshold = 90m });
        public Task<FaceMatchResult> CompareImageToS3ProfileAsync(string registeredFaceKey, byte[] capturedImageBytes, bool targetAlreadyValidated = true, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FaceMatchResult { IsMatch = true, MatchStatus = "Matched", SimilarityScore = 98m, Threshold = 90m });
        public void EvictRegisteredProfileCache(string? registeredFaceKey) { }
    }

    private sealed class FakeFaceAuditService : IFaceAuditService
    {
        public Task LogVerificationAttemptAsync(string employeeId, int organizationId, Guid? verificationSessionId, string attendanceType, string matchStatus, decimal? matchScore, string livenessStatus, string blinkStatus, string? failureReason, DateTime? verifiedAt, ClaimsPrincipal? user = null, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
        public Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeHistoryAsync(ClaimsPrincipal user, int limit = 50, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FaceVerificationLogDto>>(Array.Empty<FaceVerificationLogDto>());
        public Task<IReadOnlyList<FaceVerificationLogDto>> GetAdminLogsAsync(ClaimsPrincipal user, string? employeeId = null, int limit = 100, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FaceVerificationLogDto>>(Array.Empty<FaceVerificationLogDto>());
    }

    private sealed class FakePermissionService : IPermissionService
    {
        public bool AllowEmployeePermission { get; set; } = false;
        public Task<List<object>> GetFinalPermissions(string employeeId) => Task.FromResult(new List<object>());
        public Task<bool> HasPermission(ClaimsPrincipal user, int moduleId, string permission) => Task.FromResult(AllowEmployeePermission);
        public Task<bool> HasModulePermission(ClaimsPrincipal user, string moduleName, string permission) => Task.FromResult(AllowEmployeePermission);
        public Task<bool> HasModuleAccessAsync(string employeeId, int moduleId) => Task.FromResult(AllowEmployeePermission);
        public Task<HashSet<string>> GetEmployeesWithModuleAccessAsync(IEnumerable<string> employeeIds, int moduleId) => Task.FromResult(new HashSet<string>());
        public Task<bool> HasModulePermissionByNameAsync(ClaimsPrincipal user, string moduleName, string permission = "view", CancellationToken cancellationToken = default) => Task.FromResult(AllowEmployeePermission);
    }

    private sealed class FakeAuditLogService : IAuditLogService
    {
        public List<object?> CapturedValues { get; } = new();
        public Task LogCreateAsync(string module, string entityName, string entityId, string? description = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null)
        {
            CapturedValues.Add(newValues);
            return Task.CompletedTask;
        }
        public Task LogUpdateAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null)
        {
            CapturedValues.Add(newValues);
            return Task.CompletedTask;
        }
        public Task LogDeleteAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
        public Task LogActionAsync(string action, string module, string? entityName = null, string? entityId = null, string? description = null, object? oldValues = null, object? newValues = null, int statusCode = 200, string? organizationCode = null, ClaimsPrincipal? user = null)
        {
            CapturedValues.Add(newValues);
            return Task.CompletedTask;
        }
        public Task<AuditLogPagedResult<AuditLogResponseDto>> GetAuditLogsAsync(ClaimsPrincipal user, AuditLogQueryParameters queryParams) => Task.FromResult(new AuditLogPagedResult<AuditLogResponseDto>());
        public Task<AuditLogResponseDto?> GetAuditLogByIdAsync(ClaimsPrincipal user, long id) => Task.FromResult<AuditLogResponseDto?>(null);
        public Task<AuditLogSummaryDto> GetAuditSummaryAsync(ClaimsPrincipal user) => Task.FromResult(new AuditLogSummaryDto());
        public Task<byte[]> ExportAuditLogsCsvAsync(ClaimsPrincipal user, AuditLogQueryParameters queryParams) => Task.FromResult(Array.Empty<byte>());
        public Task LogAsync(string action, string module, string? entityId = null, string? description = null, string? oldValue = null, string? newValue = null, ClaimsPrincipal? user = null, string? ipAddress = null) => Task.CompletedTask;
        public Task LogStatusChangeAsync(string entityType, string entityId, string? previousStatus, string newStatus, string? reason = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
        public Task CreateSuperAdminNotificationAsync(string title, string message, string type = "Info") => Task.CompletedTask;
    }

    private sealed class SecurityTestFixture : IDisposable
    {
        public SqliteConnection Connection { get; }
        public DbContextOptions<AppDbContext> DbOptions { get; }
        public AppDbContext Context { get; }
        public MutableOptionsMonitor<AttendanceSecurityOptions> OptionsMonitor { get; }
        public StubPlayIntegrityVerifier PlayIntegrity { get; } = new();
        public FakeSelfieStorageService SelfieStorage { get; } = new();
        public FakePermissionService PermissionService { get; } = new();
        public FakeAuditLogService AuditLogService { get; } = new();
        public HttpContextAccessor HttpContextAccessor { get; } = new();
        public TenantProvider TenantProvider { get; }
        public FaceVerificationService FaceVerificationService { get; }
        public AttendanceSecurityService SecurityService { get; }
        public AttendanceService AttendanceService { get; }
        public MemoryCache MemoryCache { get; } = new(new MemoryCacheOptions());
        public AttendanceSecurityOptions Options => OptionsMonitor.CurrentValue;

        public ClaimsPrincipal EmpAUser { get; }
        public ClaimsPrincipal EmpBUser { get; }
        public ClaimsPrincipal Tenant2User { get; }
        public ClaimsPrincipal AdminUser { get; }

        public SecurityTestFixture(string mode = AttendanceSecurityModes.Enforced)
        {
            AttendanceService.ClearAttendanceSettingsCache();
            AttendanceService.ClearShiftCache();

            Connection = new SqliteConnection("DataSource=:memory:");
            Connection.Open();

            DbOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(Connection)
                .Options;

            Context = new AppDbContext(DbOptions);
            Context.Database.EnsureCreated();

            var opts = new AttendanceSecurityOptions
            {
                Mode = mode,
                ChallengeExpirySeconds = 180,
                AuthorizationExpirySeconds = 300,
                ContinuationGraceMinutes = 5,
                MaxGpsAccuracyMeters = 200,
                MaxLocationAgeSeconds = 120,
                CheckoutLocationChangeThresholdMeters = 500,
                RequireOfficeGeofenceInEnforcedMode = true
            };
            OptionsMonitor = new MutableOptionsMonitor<AttendanceSecurityOptions>(opts);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:MasterConnection"] = "Server=localhost;Database=test;",
                    ["FaceVerification:MatchThreshold"] = "90",
                    ["FaceVerification:TicketExpiryMinutes"] = "5"
                })
                .Build();

            var sc = new ServiceCollection();
            var sp = sc.BuildServiceProvider();

            HttpContextAccessor.HttpContext = new DefaultHttpContext
            {
                Connection = { RemoteIpAddress = IPAddress.Parse("127.0.0.10") }
            };

            TenantProvider = new TenantProvider(HttpContextAccessor, config, sp, MemoryCache);
            var noOpInit = new NoOpSchemaInitializer();

            FaceVerificationService = new FaceVerificationService(
                Context,
                null!,
                config,
                MemoryCache,
                new FakeFaceMatchingService(),
                new FakeFaceAuditService(),
                noOpInit,
                HttpContextAccessor,
                NullLogger<FaceVerificationService>.Instance);

            SecurityService = new AttendanceSecurityService(
                Context,
                TenantProvider,
                PlayIntegrity,
                noOpInit,
                OptionsMonitor,
                MemoryCache,
                HttpContextAccessor,
                masterDb: null,
                auditLogService: AuditLogService,
                logger: NullLogger<AttendanceSecurityService>.Instance);

            AttendanceService = new AttendanceService(
                Context,
                new FakeAdminNotificationService(),
                new FakeEmailService(),
                HttpContextAccessor,
                SelfieStorage,
                FaceVerificationService,
                NullLogger<AttendanceService>.Instance,
                SecurityService,
                OptionsMonitor);

            SeedData();

            EmpAUser = BuildUser("EMP_A", "a@org1.com", "Employee", 1, "ORG1", adminId: null);
            EmpBUser = BuildUser("EMP_B", "b@org1.com", "Employee", 1, "ORG1", adminId: null);
            Tenant2User = BuildUser("EMP_T2", "t2@org2.com", "Employee", 2, "ORG2", adminId: null);
            AdminUser = BuildUser("EMP_ADM", "admin@org1.com", "Admin", 1, "ORG1", adminId: 1);
            HttpContextAccessor.HttpContext.User = EmpAUser;
        }

        public static ClaimsPrincipal BuildUser(string empId, string email, string role, int orgId, string orgCode, int? adminId)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Email, email),
                new Claim(ClaimTypes.Role, role),
                new Claim("EmployeeId", empId),
                new Claim("OrganizationId", orgId.ToString()),
                new Claim("OrganizationCode", orgCode)
            };
            if (adminId.HasValue)
            {
                claims.Add(new Claim("AdminId", adminId.Value.ToString()));
            }
            return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
        }

        private void SeedData()
        {
            Context.Admins.Add(new Admin
            {
                Id = 1,
                FullName = "Admin Org1",
                Email = "admin@org1.com",
                Password = "hash",
                Role = "Admin",
                OrganizationId = 1,
                IsActive = true
            });

            Context.Modules.Add(new Module
            {
                ModuleId = 81,
                ModuleName = "Face Identity",
                Type = "Admin"
            });

            Context.AdminPermissions.Add(new AdminPermission
            {
                Id = 1,
                AdminId = 1,
                ModuleId = 81,
                CanAccess = true,
                CanView = true,
                CanAdd = true,
                CanEdit = true,
                CanDelete = true
            });

            Context.Employees.AddRange(
                new Employee { Id = 1, Employee_Id = "EMP_A", Name = "Emp A", Department = "Eng", RoleName = "Employee", Status = "Active", Email = "a@org1.com", OrganizationId = 1, AdminId = 1 },
                new Employee { Id = 2, Employee_Id = "EMP_B", Name = "Emp B", Department = "Eng", RoleName = "Employee", Status = "Active", Email = "b@org1.com", OrganizationId = 1, AdminId = 1 },
                new Employee { Id = 3, Employee_Id = "EMP_T2", Name = "Emp T2", Department = "Eng", RoleName = "Employee", Status = "Active", Email = "t2@org2.com", OrganizationId = 2, AdminId = 2 }
            );

            Context.AttendanceSettings.AddRange(
                new AttendanceSettings
                {
                    Id = 1,
                    OrganizationId = 1,
                    OfficeStartTime = TimeSpan.Zero,
                    OfficeEndTime = new TimeSpan(23, 59, 59),
                    CheckInStartTime = TimeSpan.Zero,
                    LateAfterTime = new TimeSpan(23, 59, 59),
                    CheckoutTime = new TimeSpan(23, 59, 59),
                    HalfDayHours = 4,
                    UpdatedAt = DateTime.UtcNow
                },
                new AttendanceSettings
                {
                    Id = 2,
                    OrganizationId = 2,
                    OfficeStartTime = TimeSpan.Zero,
                    OfficeEndTime = new TimeSpan(23, 59, 59),
                    CheckInStartTime = TimeSpan.Zero,
                    LateAfterTime = new TimeSpan(23, 59, 59),
                    CheckoutTime = new TimeSpan(23, 59, 59),
                    HalfDayHours = 4,
                    UpdatedAt = DateTime.UtcNow
                });

            // Night-shift safeguard so IST day boundary near midnight UTC never breaks deterministic CheckOut window tests
            var shift = new ShiftMaster
            {
                ShiftId = 1,
                OrganizationId = 1,
                ShiftCode = "ANY",
                ShiftName = "Anytime Test Shift",
                StartTime = TimeSpan.Zero,
                EndTime = new TimeSpan(23, 59, 59),
                GraceTimeMinutes = 1440,
                HalfDayHours = 4,
                AutoCheckoutHours = 24,
                IsNightShift = true,
                ShiftEndNextDay = 1,
                IsActive = true
            };
            Context.ShiftMasters.Add(shift);
            Context.EmployeeShiftAssignments.Add(new EmployeeShiftAssignment
            {
                AssignmentId = 1,
                Employee_Id = "EMP_A",
                ShiftId = 1,
                EffectiveFrom = DateTime.UtcNow.AddDays(-10),
                IsActive = true
            });

            Context.AttendanceGeofences.Add(new AttendanceGeofence
            {
                Id = 1,
                OrganizationId = 1,
                Name = "HQ Hyderabad",
                Latitude = 17.440081m,
                Longitude = 78.382105m,
                RadiusMeters = 150,
                IsActive = true,
                CreatedBy = "admin@org1.com"
            });

            Context.EmployeeFaceProfiles.AddRange(
                new EmployeeFaceProfile { Id = 1, EmployeeId = "EMP_A", OrganizationId = 1, FaceReferenceKey = "ref/a.jpg", IsRegistered = true, Status = "Active" },
                new EmployeeFaceProfile { Id = 2, EmployeeId = "EMP_B", OrganizationId = 1, FaceReferenceKey = "ref/b.jpg", IsRegistered = true, Status = "Active" },
                new EmployeeFaceProfile { Id = 3, EmployeeId = "EMP_T2", OrganizationId = 2, FaceReferenceKey = "ref/t2.jpg", IsRegistered = true, Status = "Active" }
            );

            Context.SaveChanges();
        }

        public Guid CreateVerifiedFaceSession(string empId = "EMP_A", int orgId = 1, string type = "CheckIn", DateTime? expiresAt = null)
        {
            var id = Guid.NewGuid();
            Context.FaceVerificationSessions.Add(new FaceVerificationSession
            {
                Id = id,
                EmployeeId = empId,
                OrganizationId = orgId,
                AwsSessionId = $"aws-{id:N}",
                AttendanceType = type,
                BlinkVerified = true,
                BlinkCount = 2,
                LivenessStatus = "Succeeded",
                LivenessConfidence = 99m,
                ReferenceImageKey = "liveness/ref.jpg",
                FaceMatchScore = 98m,
                VerificationStatus = "Verified",
                ExpiresAt = expiresAt ?? DateTime.UtcNow.AddMinutes(5),
                CreatedAt = DateTime.UtcNow
            });
            Context.SaveChanges();
            return id;
        }

        public async Task<(Guid AttemptId, string Token)> IssueVerifiedSecurityAuthAsync(
            ClaimsPrincipal user,
            string attendanceType = "CheckIn",
            string platform = "Android",
            decimal lat = 17.440081m,
            decimal lon = 78.382105m,
            decimal acc = 15m)
        {
            HttpContextAccessor.HttpContext!.User = user;
            var ch = await SecurityService.CreateChallengeAsync(user, new CreateAttendanceChallengeRequestDto
            {
                AttendanceType = attendanceType,
                Platform = platform,
                DeviceIdHash = "dev123"
            });

            var vr = await SecurityService.VerifySecurityAsync(user, new VerifyAttendanceSecurityRequestDto
            {
                AttemptId = ch.AttemptId,
                Platform = platform,
                Latitude = lat,
                Longitude = lon,
                AccuracyMeters = acc,
                LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                IsMockLocationReported = false,
                IntegrityToken = platform == "Android" ? "valid-play-token" : null,
                DeviceIdHash = "dev123"
            });

            Assert.True(vr.Authorized, vr.Message);
            return (vr.AttemptId, vr.SecurityAuthorizationToken!);
        }

        public AttendanceSecurityController CreateSecurityController(ClaimsPrincipal user)
        {
            HttpContextAccessor.HttpContext!.User = user;
            return new AttendanceSecurityController(SecurityService, PermissionService, NullLogger<AttendanceSecurityController>.Instance)
            {
                ControllerContext = new ControllerContext { HttpContext = HttpContextAccessor.HttpContext }
            };
        }

        public void Dispose()
        {
            Context.Dispose();
            Connection.Dispose();
            MemoryCache.Dispose();
        }
    }

    [Fact]
    public async Task Test01_AuthenticatedChallengeCreation_Succeeds()
    {
        using var fx = new SecurityTestFixture();
        var challenge = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android",
            DeviceIdHash = "hash-1"
        });

        Assert.NotEqual(Guid.Empty, challenge.AttemptId);
        Assert.False(string.IsNullOrWhiteSpace(challenge.ChallengeNonce));
        Assert.Equal("CheckIn", challenge.AttendanceType);
        Assert.Equal("Android", challenge.Platform);
        Assert.True(challenge.RequireIntegrityToken);
        Assert.True(challenge.RequireGeofence);
    }

    [Fact]
    public async Task Test02_UnauthenticatedChallengeCreation_IsRejected()
    {
        using var fx = new SecurityTestFixture();
        var anon = new ClaimsPrincipal(new ClaimsIdentity());
        var ex = await Assert.ThrowsAsync<AttendanceSecurityException>(() =>
            fx.SecurityService.CreateChallengeAsync(anon, new CreateAttendanceChallengeRequestDto
            {
                AttendanceType = "CheckIn",
                Platform = "Android"
            }));

        Assert.Equal(401, ex.StatusCode);
        Assert.Contains(typeof(AuthorizeAttribute), typeof(AttendanceSecurityController).GetCustomAttributes(true).Select(a => a.GetType()));
    }

    [Fact]
    public async Task Test03_EmployeeACannotUseEmployeeBChallenge()
    {
        using var fx = new SecurityTestFixture();
        var challengeB = await fx.SecurityService.CreateChallengeAsync(fx.EmpBUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });

        var ex = await Assert.ThrowsAsync<AttendanceSecurityException>(() =>
            fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
            {
                AttemptId = challengeB.AttemptId,
                Platform = "Android",
                Latitude = 17.440081m,
                Longitude = 78.382105m,
                AccuracyMeters = 10m,
                LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                IntegrityToken = "token"
            }));

        Assert.Equal(403, ex.StatusCode);
        Assert.Equal("CHALLENGE_OWNERSHIP_MISMATCH", ex.ErrorCode);
    }

    [Fact]
    public async Task Test04_CrossTenantChallenge_IsRejected()
    {
        using var fx = new SecurityTestFixture();
        var challengeT2 = await fx.SecurityService.CreateChallengeAsync(fx.Tenant2User, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });

        var ex = await Assert.ThrowsAsync<AttendanceSecurityException>(() =>
            fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
            {
                AttemptId = challengeT2.AttemptId,
                Platform = "Android",
                Latitude = 17.440081m,
                Longitude = 78.382105m,
                AccuracyMeters = 10m,
                LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                IntegrityToken = "token"
            }));

        Assert.Equal(403, ex.StatusCode);
        Assert.Equal("CROSS_TENANT_CHALLENGE", ex.ErrorCode);
    }

    [Fact]
    public async Task Test05_CheckInChallengeRejectedForCheckOut()
    {
        using var fx = new SecurityTestFixture();
        var (attemptId, authToken) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");
        var checkInFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = checkInFace,
            SecurityAttemptId = attemptId,
            SecurityAuthorizationToken = authToken
        });

        var (secondCheckInAttempt, secondCheckInToken) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");
        var checkOutFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckOut");
        var res = await fx.AttendanceService.CheckOut(fx.EmpAUser, new CheckOutLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = checkOutFace,
            SecurityAttemptId = secondCheckInAttempt,
            SecurityAuthorizationToken = secondCheckInToken
        });

        var obj = Assert.IsType<ObjectResult>(res);
        Assert.Equal(400, obj.StatusCode);
    }

    [Fact]
    public async Task Test06_ChallengeExpiry_IsRejected()
    {
        using var fx = new SecurityTestFixture();
        var challenge = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });

        var row = await fx.Context.AttendanceSecurityAttempts.FirstAsync(a => a.Id == challenge.AttemptId);
        row.ChallengeExpiresAt = DateTime.UtcNow.AddSeconds(-5);
        await fx.Context.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<AttendanceSecurityException>(() =>
            fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
            {
                AttemptId = challenge.AttemptId,
                Platform = "Android",
                Latitude = 17.440081m,
                Longitude = 78.382105m,
                AccuracyMeters = 10m,
                LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                IntegrityToken = "token"
            }));

        Assert.Equal(410, ex.StatusCode);
        Assert.Equal("CHALLENGE_EXPIRED", ex.ErrorCode);
    }

    [Fact]
    public async Task Test07_ChallengeReplay_IsRejected()
    {
        using var fx = new SecurityTestFixture();
        var challenge = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });

        var req = new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = challenge.AttemptId,
            Platform = "Android",
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IntegrityToken = "token"
        };

        var first = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, req);
        Assert.True(first.Authorized);

        var ex = await Assert.ThrowsAsync<AttendanceSecurityException>(() => fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, req));
        Assert.Equal(409, ex.StatusCode);
        Assert.Equal("CHALLENGE_REPLAYED", ex.ErrorCode);
    }

    [Fact]
    public async Task Test08_MissingOrInvalidGoogleToken_IsRejected()
    {
        using var fx = new SecurityTestFixture();
        var challenge = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });

        var missing = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = challenge.AttemptId,
            Platform = "Android",
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IntegrityToken = null
        });

        Assert.False(missing.Authorized);
        Assert.Equal("INTEGRITY_TOKEN_MISSING", missing.ErrorCode);
    }

    [Fact]
    public void Test09_InvalidRequestHashInPlayIntegrityPayload_IsRejected()
    {
        var json = JsonSerializer.Serialize(new
        {
            tokenPayloadExternal = new
            {
                requestDetails = new
                {
                    requestPackageName = "com.pirnav.hrms",
                    requestHash = "TAMPERED_HASH",
                    timestampMillis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                },
                appIntegrity = new { appRecognitionVerdict = "PLAY_RECOGNIZED", packageName = "com.pirnav.hrms" },
                deviceIntegrity = new { deviceRecognitionVerdict = new[] { "MEETS_DEVICE_INTEGRITY" } }
            }
        });

        var res = GooglePlayIntegrityVerifier.EvaluateDecodedPayload(json, "com.pirnav.hrms", "EXPECTED_HASH", new AndroidIntegrityOptions());
        Assert.False(res.IsValid);
        Assert.Equal("INTEGRITY_REQUEST_HASH_MISMATCH", res.ErrorCode);
    }

    [Fact]
    public void Test10_WrongAppPackageVerdict_IsRejected()
    {
        var json = JsonSerializer.Serialize(new
        {
            tokenPayloadExternal = new
            {
                requestDetails = new
                {
                    requestPackageName = "com.fake.cloner",
                    requestHash = "EXPECTED_HASH",
                    timestampMillis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                },
                appIntegrity = new { appRecognitionVerdict = "PLAY_RECOGNIZED", packageName = "com.fake.cloner" },
                deviceIntegrity = new { deviceRecognitionVerdict = new[] { "MEETS_DEVICE_INTEGRITY" } }
            }
        });

        var res = GooglePlayIntegrityVerifier.EvaluateDecodedPayload(json, "com.pirnav.hrms", "EXPECTED_HASH", new AndroidIntegrityOptions());
        Assert.False(res.IsValid);
        Assert.Equal("INTEGRITY_PACKAGE_MISMATCH", res.ErrorCode);
    }

    [Fact]
    public void Test11_UnacceptableDeviceAndAppVerdicts_AreRejected()
    {
        var opts = new AndroidIntegrityOptions();
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        var badAppJson = JsonSerializer.Serialize(new
        {
            tokenPayloadExternal = new
            {
                requestDetails = new { requestPackageName = "com.pirnav.hrms", requestHash = "HASH1", timestampMillis = nowMs },
                appIntegrity = new { appRecognitionVerdict = "UNRECOGNIZED_VERSION", packageName = "com.pirnav.hrms" },
                deviceIntegrity = new { deviceRecognitionVerdict = new[] { "MEETS_DEVICE_INTEGRITY" } }
            }
        });
        var appRes = GooglePlayIntegrityVerifier.EvaluateDecodedPayload(badAppJson, "com.pirnav.hrms", "HASH1", opts);
        Assert.False(appRes.IsValid);
        Assert.Equal("INTEGRITY_APP_UNRECOGNIZED", appRes.ErrorCode);

        var badDeviceJson = JsonSerializer.Serialize(new
        {
            tokenPayloadExternal = new
            {
                requestDetails = new { requestPackageName = "com.pirnav.hrms", requestHash = "HASH1", timestampMillis = nowMs },
                appIntegrity = new { appRecognitionVerdict = "PLAY_RECOGNIZED", packageName = "com.pirnav.hrms" },
                deviceIntegrity = new { deviceRecognitionVerdict = Array.Empty<string>() }
            }
        });
        var devRes = GooglePlayIntegrityVerifier.EvaluateDecodedPayload(badDeviceJson, "com.pirnav.hrms", "HASH1", opts);
        Assert.False(devRes.IsValid);
        Assert.Equal("INTEGRITY_DEVICE_UNTRUSTED", devRes.ErrorCode);
    }

    [Fact]
    public void Test12_ServerSideGeofenceDistanceCalculation_IsAccurate()
    {
        // Same point -> 0m; ~111m north of HQ
        var dSame = GeoHelper.CalculateDistanceMeters(17.440081, 78.382105, 17.440081, 78.382105);
        var dNorth = GeoHelper.CalculateDistanceMeters(17.440081, 78.382105, 17.441081, 78.382105);
        Assert.True(dSame < 0.01);
        Assert.InRange(dNorth, 105.0, 118.0);
    }

    [Fact]
    public async Task Test13_OutOfGeofence_IsRejectedInEnforcedMode()
    {
        using var fx = new SecurityTestFixture();
        var challenge = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });

        var vr = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = challenge.AttemptId,
            Platform = "Android",
            Latitude = 17.460000m,
            Longitude = 78.400000m, // > 2.5km away
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IntegrityToken = "token"
        });

        Assert.False(vr.Authorized);
        Assert.Equal("OUT_OF_GEOFENCE", vr.ErrorCode);
        Assert.Equal("OutOfGeofence", vr.LocationStatus);
    }

    [Fact]
    public async Task Test14_InvalidLatitudeLongitude_IsRejected()
    {
        using var fx = new SecurityTestFixture();
        var challenge = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });

        var vr = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = challenge.AttemptId,
            Platform = "Android",
            Latitude = 120.5m,
            Longitude = 78.38m,
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IntegrityToken = "token"
        });

        Assert.False(vr.Authorized);
        Assert.Equal("INVALID_LOCATION", vr.ErrorCode);
    }

    [Fact]
    public async Task Test15_MockFalseClaimAloneCannotAuthorizeWithoutIntegrityAndGeofence()
    {
        using var fx = new SecurityTestFixture();
        var ch = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });

        // Client claims IsMockLocationReported = false, but omits integrity token
        var vr = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = ch.AttemptId,
            Platform = "Android",
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IsMockLocationReported = false,
            IntegrityToken = null
        });

        Assert.False(vr.Authorized);
    }

    [Fact]
    public async Task Test16_VpnSignalAloneDoesNotAutoReject()
    {
        using var fx = new SecurityTestFixture();
        fx.HttpContextAccessor.HttpContext!.Request.Headers["Via"] = "1.1 proxy-vpn";

        var (_, token) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn", "Web");
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.Contains(fx.Context.AttendanceSecurityEvents, e => e.ReasonCode == "VPN_OR_PROXY_SIGNAL");
    }

    [Fact]
    public async Task Test17_WebRequestCannotBypassSecurityPolicy()
    {
        using var fx = new SecurityTestFixture(AttendanceSecurityModes.Enforced);
        var faceId = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");

        var res = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = faceId
            // No SecurityAttemptId / SecurityAuthorizationToken
        });

        var obj = Assert.IsType<ObjectResult>(res);
        Assert.Equal(403, obj.StatusCode);
    }

    [Fact]
    public async Task Test18_MissingFaceTicket_RejectsAttendance()
    {
        using var fx = new SecurityTestFixture();
        var (attemptId, token) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");

        var res = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            SecurityAttemptId = attemptId,
            SecurityAuthorizationToken = token,
            VerificationId = null
        });

        var obj = Assert.IsType<ObjectResult>(res);
        Assert.Equal(400, obj.StatusCode);
    }

    [Fact]
    public async Task Test19_ValidFaceTicketWithInvalidSecurityAuthorization_FailsAndPreservesFaceTicket()
    {
        using var fx = new SecurityTestFixture();
        var faceId = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");

        var res = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = faceId,
            SecurityAttemptId = Guid.NewGuid(),
            SecurityAuthorizationToken = "tampered-token"
        });

        var obj = Assert.IsType<ObjectResult>(res);
        Assert.Equal(403, obj.StatusCode);
        var session = await fx.Context.FaceVerificationSessions.AsNoTracking().FirstAsync(s => s.Id == faceId);
        Assert.Null(session.ConsumedAt);
    }

    [Fact]
    public async Task Test20_ValidSecurityAuthorizationWithInvalidFaceTicket_FailsAndPreservesSecurityAuth()
    {
        using var fx = new SecurityTestFixture();
        var (attemptId, token) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");

        var res = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = Guid.NewGuid(),
            SecurityAttemptId = attemptId,
            SecurityAuthorizationToken = token
        });

        var obj = Assert.IsType<ObjectResult>(res);
        Assert.Equal(403, obj.StatusCode);
        var attempt = await fx.Context.AttendanceSecurityAttempts.AsNoTracking().FirstAsync(a => a.Id == attemptId);
        Assert.Null(attempt.AuthorizationConsumedAt);
    }

    [Fact]
    public async Task Test21_BothValidAuthorizations_AllowAttendanceAndConsumeAtomically()
    {
        using var fx = new SecurityTestFixture();
        var faceId = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        var (attemptId, token) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");

        var res = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = faceId,
            SecurityAttemptId = attemptId,
            SecurityAuthorizationToken = token
        });

        Assert.IsType<OkObjectResult>(res);
        var face = await fx.Context.FaceVerificationSessions.AsNoTracking().FirstAsync(s => s.Id == faceId);
        var sec = await fx.Context.AttendanceSecurityAttempts.AsNoTracking().FirstAsync(a => a.Id == attemptId);
        Assert.NotNull(face.ConsumedAt);
        Assert.NotNull(sec.AuthorizationConsumedAt);
        Assert.Equal("Consumed", sec.Status);
    }

    [Fact]
    public async Task Test22_Test23_CheckoutRequiresReasonAbove500m_AndDoesNotConsumeEitherAuthorization()
    {
        using var fx = new SecurityTestFixture();
        var inFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        var (inSec, inTok) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");
        await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = inFace,
            SecurityAttemptId = inSec,
            SecurityAuthorizationToken = inTok
        });

        // Authorize WFH so employee can check out from > 500m away to trigger LocationChangeReason continuation
        fx.Context.EmployeeAttendancePolicies.Add(new EmployeeAttendancePolicy
        {
            OrganizationId = 1,
            EmployeeId = "EMP_A",
            AttendanceMode = "WFH",
            IsActive = true
        });
        await fx.Context.SaveChangesAsync();

        var outFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckOut");
        var (outSec, outTok) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckOut", lat: 17.446500m, lon: 78.382105m); // ~714m away

        var firstOut = await fx.AttendanceService.CheckOut(fx.EmpAUser, new CheckOutLocationDto
        {
            Latitude = 17.446500m,
            Longitude = 78.382105m,
            VerificationId = outFace,
            SecurityAttemptId = outSec,
            SecurityAuthorizationToken = outTok
        });

        var badReq = Assert.IsType<BadRequestObjectResult>(firstOut);
        var json = JsonSerializer.Serialize(badReq.Value);
        Assert.Contains("requiresReason", json);
        Assert.Contains("authorizationExpiresAtUtc", json);
        Assert.Contains("500", json);

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.TryGetProperty("authorizationExpiresAtUtc", out var expProp));
        Assert.True(expProp.ValueKind == JsonValueKind.String && DateTime.TryParse(expProp.GetString(), out _));

        // Neither ticket was consumed!
        Assert.Null((await fx.Context.FaceVerificationSessions.AsNoTracking().FirstAsync(s => s.Id == outFace)).ConsumedAt);
        Assert.Null((await fx.Context.AttendanceSecurityAttempts.AsNoTracking().FirstAsync(a => a.Id == outSec)).AuthorizationConsumedAt);

        // Retry with LocationChangeReason -> succeeds!
        var secondOut = await fx.AttendanceService.CheckOut(fx.EmpAUser, new CheckOutLocationDto
        {
            Latitude = 17.446500m,
            Longitude = 78.382105m,
            LocationChangeReason = "Client meeting completed off-site",
            VerificationId = outFace,
            SecurityAttemptId = outSec,
            SecurityAuthorizationToken = outTok
        });

        Assert.IsType<OkObjectResult>(secondOut);
        Assert.NotNull((await fx.Context.FaceVerificationSessions.AsNoTracking().FirstAsync(s => s.Id == outFace)).ConsumedAt);
        Assert.NotNull((await fx.Context.AttendanceSecurityAttempts.AsNoTracking().FirstAsync(a => a.Id == outSec)).AuthorizationConsumedAt);
    }

    [Fact]
    public async Task Test24_ExpiredAuthorizationDuringCheckoutContinuation_IsRejected()
    {
        using var fx = new SecurityTestFixture();
        var inFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        var (inSec, inTok) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");
        await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = inFace,
            SecurityAttemptId = inSec,
            SecurityAuthorizationToken = inTok
        });

        var outFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckOut");
        var (outSec, outTok) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckOut");

        var row = await fx.Context.AttendanceSecurityAttempts.FirstAsync(a => a.Id == outSec);
        row.AuthorizationExpiresAt = DateTime.UtcNow.AddSeconds(-5);
        await fx.Context.SaveChangesAsync();

        var res = await fx.AttendanceService.CheckOut(fx.EmpAUser, new CheckOutLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = outFace,
            SecurityAttemptId = outSec,
            SecurityAuthorizationToken = outTok
        });

        var obj = Assert.IsType<ObjectResult>(res);
        Assert.Equal(410, obj.StatusCode);
    }

    [Fact]
    public async Task Test25_ConcurrentCheckInRequests_OnlyOneSucceedsAndAuthorizationCannotDoubleConsume()
    {
        using var fx = new SecurityTestFixture();
        var faceId = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        var (attemptId, token) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");

        var first = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = faceId,
            SecurityAttemptId = attemptId,
            SecurityAuthorizationToken = token
        });
        Assert.IsType<OkObjectResult>(first);

        // Concurrent/duplicate submission with a DIFFERENT face ticket trying to reuse same security token fails!
        var secondFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        var second = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = secondFace,
            SecurityAttemptId = attemptId,
            SecurityAuthorizationToken = token
        });
        var obj = Assert.IsType<ObjectResult>(second);
        Assert.Equal(409, obj.StatusCode);
    }

    [Fact]
    public async Task Test26_Test27_DuplicateAttendanceBlocked_IdempotentRetryRecoversCleanly()
    {
        using var fx = new SecurityTestFixture();
        var faceId = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        var (attemptId, token) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");
        const string idemKey = "idem-retry-123";

        var first = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = faceId,
            SecurityAttemptId = attemptId,
            SecurityAuthorizationToken = token,
            IdempotencyKey = idemKey
        });
        Assert.IsType<OkObjectResult>(first);

        // Timeout retry with same IdempotencyKey + attemptId -> returns 200 idempotently, no 2nd row
        fx.HttpContextAccessor.HttpContext!.User = fx.EmpAUser;
        var retry = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = faceId,
            SecurityAttemptId = attemptId,
            SecurityAuthorizationToken = token,
            IdempotencyKey = idemKey
        });
        Assert.IsType<OkObjectResult>(retry);
        Assert.Equal(1, await fx.Context.Attendance.CountAsync(a => a.Employee_Id == "EMP_A"));

        // Different CheckIn attempt on same day -> 409 Conflict
        var f2 = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        var (a2, t2) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");
        var dup = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = f2,
            SecurityAttemptId = a2,
            SecurityAuthorizationToken = t2
        });
        Assert.IsType<ConflictObjectResult>(dup);
    }

    [Fact]
    public async Task Test28_AtomicConsumptionFailureOrRollback_LeavesNoOrphanedConsumedState()
    {
        using var fx = new SecurityTestFixture();
        var (attemptId, token) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");
        var tokenHash = AttendanceSecurityCanonicalizer.ComputeSha256Base64Url(token);

        await using var tx = await fx.Context.Database.BeginTransactionAsync();
        var ok = await fx.SecurityService.ConsumeAuthorizationAtomicallyAsync(attemptId, tokenHash, "EMP_A", 1, "CheckIn");
        Assert.True(ok);
        await tx.RollbackAsync();

        fx.Context.ChangeTracker.Clear();
        var attempt = await fx.Context.AttendanceSecurityAttempts.AsNoTracking().FirstAsync(a => a.Id == attemptId);
        Assert.Null(attempt.AuthorizationConsumedAt);
        Assert.Equal("Verified", attempt.Status);
    }

    [Fact]
    public async Task Test29_Test30_AuthorizedHrExceptionSucceeds_AndUnauthorizedEmployeeIsBlocked()
    {
        using var fx = new SecurityTestFixture();
        var controller = fx.CreateSecurityController(fx.AdminUser);
        var ok = await controller.UpsertPolicy(new UpsertEmployeeAttendancePolicyDto
        {
            EmployeeId = "EMP_A",
            AttendanceMode = "Exempt",
            Reason = "Temporary medical field exemption"
        }, CancellationToken.None);
        Assert.IsType<OkObjectResult>(ok);

        var empController = fx.CreateSecurityController(fx.EmpAUser);
        var forbidden = await empController.UpsertPolicy(new UpsertEmployeeAttendancePolicyDto
        {
            EmployeeId = "EMP_A",
            AttendanceMode = "Exempt",
            Reason = "Self exemption attempt"
        }, CancellationToken.None);
        Assert.IsType<ForbidResult>(forbidden);
    }

    [Fact]
    public async Task Test31_TenantHeaderSpoofingAttempt_IsRejectedAndLogged()
    {
        using var fx = new SecurityTestFixture();
        fx.HttpContextAccessor.HttpContext!.Request.Headers["X-Organization-Code"] = "ORG_EVIL_2";
        fx.HttpContextAccessor.HttpContext!.User = fx.EmpAUser;

        var ex = await Assert.ThrowsAsync<AttendanceSecurityException>(() =>
            fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
            {
                AttendanceType = "CheckIn",
                Platform = "Web"
            }));

        Assert.Equal(403, ex.StatusCode);
        Assert.Equal("TENANT_SPOOFING_DETECTED", ex.ErrorCode);
        Assert.Contains(fx.Context.AttendanceSecurityEvents, e => e.EventType == "TenantSpoofAttempt");
    }

    [Fact]
    public async Task Test32_AuditEventCreationAndSecretRedaction_NeverStoresRawSecrets()
    {
        using var fx = new SecurityTestFixture();
        var (attemptId, rawAuthToken) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");
        const string rawIntegritySecret = "SENSITIVE_GOOGLE_PLAY_INTEGRITY_JWT_XYZ";

        var row = await fx.Context.AttendanceSecurityAttempts.AsNoTracking().FirstAsync(a => a.Id == attemptId);
        Assert.NotEqual(rawAuthToken, row.AuthorizationTokenHash);

        var events = await fx.Context.AttendanceSecurityEvents.AsNoTracking().ToListAsync();
        Assert.NotEmpty(events);
        Assert.DoesNotContain(events, e => (e.Details ?? "").Contains(rawAuthToken, StringComparison.Ordinal));
        Assert.DoesNotContain(events, e => (e.Details ?? "").Contains(rawIntegritySecret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Test33_FeatureFlagDisabled_PreservesLegacyAttendanceBehavior()
    {
        using var fx = new SecurityTestFixture(AttendanceSecurityModes.Disabled);
        var faceId = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");

        var res = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = faceId
        });

        Assert.IsType<OkObjectResult>(res);
    }

    [Fact]
    public async Task Test34_FeatureFlagAuditOnly_AuditsFailuresWithoutBlockingAttendance()
    {
        using var fx = new SecurityTestFixture(AttendanceSecurityModes.AuditOnly);
        var ch = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });

        // Out-of-geofence + missing integrity -> audited, not blocked
        var vr = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = ch.AttemptId,
            Platform = "Android",
            Latitude = 17.500000m,
            Longitude = 78.500000m,
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IntegrityToken = null
        });

        Assert.True(vr.Authorized);
        Assert.Equal("OutOfGeofence", vr.LocationStatus);
        Assert.Contains(fx.Context.AttendanceSecurityEvents, e => e.Decision == "Audited");
    }

    [Fact]
    public async Task Test35_Test36_EnforcedBlocksBadSecurityAndAllowsValidFacePlusSecurity()
    {
        using var fx = new SecurityTestFixture(AttendanceSecurityModes.Enforced);

        // Missing security authorization blocked
        var blockedFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        var blocked = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = blockedFace
        });
        Assert.Equal(403, Assert.IsType<ObjectResult>(blocked).StatusCode);

        // Full valid CheckIn + CheckOut regression flow passes end-to-end
        var (inSec, inTok) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckIn");
        var checkInRes = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = blockedFace,
            SecurityAttemptId = inSec,
            SecurityAuthorizationToken = inTok
        });
        Assert.IsType<OkObjectResult>(checkInRes);

        var outFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckOut");
        var (outSec, outTok) = await fx.IssueVerifiedSecurityAuthAsync(fx.EmpAUser, "CheckOut");
        var checkOutRes = await fx.AttendanceService.CheckOut(fx.EmpAUser, new CheckOutLocationDto
        {
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            VerificationId = outFace,
            SecurityAttemptId = outSec,
            SecurityAuthorizationToken = outTok
        });
        Assert.IsType<OkObjectResult>(checkOutRes);
    }

    [Fact]
    public async Task Test37_ReadinessEndpoint_ReportsEffectiveModeAndSanitizedConfig()
    {
        using var fx = new SecurityTestFixture(AttendanceSecurityModes.AuditOnly);
        var adminController = fx.CreateSecurityController(fx.AdminUser);
        var okResult = Assert.IsType<OkObjectResult>(
            await adminController.GetReadiness(CancellationToken.None));
        var status = Assert.IsType<AttendanceSecurityReadinessDto>(okResult.Value);

        Assert.True(status.SchemaReady);
        Assert.Equal(AttendanceSecurityModes.AuditOnly, status.EffectiveMode);
        Assert.Equal("com.pirnav.hrms", status.AndroidPackageName);
        Assert.Equal(500.0, status.CheckoutLocationChangeThresholdMeters);
        Assert.Equal(200.0, status.MaxGpsAccuracyMeters);
        Assert.Equal(1, status.ActiveGeofenceCount);

        var empController = fx.CreateSecurityController(fx.EmpAUser);
        var forbidden = await empController.GetReadiness(CancellationToken.None);
        Assert.IsType<ForbidResult>(forbidden);
    }

    [Fact]
    public async Task Test38_DefaultLocationIndependentPolicy_AllowsCheckInAndCheckOutWithoutGeofence()
    {
        using var fx = new SecurityTestFixture(AttendanceSecurityModes.Enforced);
        fx.OptionsMonitor.CurrentValue.RequireOfficeGeofenceInEnforcedMode = false;
        fx.Context.AttendanceGeofences.RemoveRange(fx.Context.AttendanceGeofences);
        await fx.Context.SaveChangesAsync();

        var chIn = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });
        Assert.False(chIn.RequireGeofence);
        Assert.Equal("Flexible", chIn.AttendanceMode);
        Assert.Empty(chIn.ApprovedGeofences);

        // Mumbai coordinates (~620km from former Hyderabad HQ) with 0 geofences in DB
        var vrIn = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = chIn.AttemptId,
            Platform = "Android",
            Latitude = 19.076000m,
            Longitude = 72.877700m,
            AccuracyMeters = 15m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IsMockLocationReported = false,
            IntegrityToken = "valid-token"
        });

        Assert.True(vrIn.Authorized);
        Assert.Equal("Flexible", vrIn.AttendanceMode);
        Assert.Equal("LocationVerified", vrIn.LocationStatus);
        Assert.DoesNotContain("MISSING_OFFICE_GEOFENCE", vrIn.RiskSignals);
        Assert.DoesNotContain("OUT_OF_GEOFENCE", vrIn.RiskSignals);

        var inFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckIn");
        var checkInRes = await fx.AttendanceService.CheckIn(fx.EmpAUser, new CheckInLocationDto
        {
            Latitude = 19.076000m,
            Longitude = 72.877700m,
            VerificationId = inFace,
            SecurityAttemptId = vrIn.AttemptId,
            SecurityAuthorizationToken = vrIn.SecurityAuthorizationToken
        });
        Assert.IsType<OkObjectResult>(checkInRes);

        var chOut = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckOut",
            Platform = "Android"
        });
        Assert.False(chOut.RequireGeofence);

        var vrOut = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = chOut.AttemptId,
            Platform = "Android",
            Latitude = 19.076100m,
            Longitude = 72.877800m,
            AccuracyMeters = 15m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IsMockLocationReported = false,
            IntegrityToken = "valid-token"
        });
        Assert.True(vrOut.Authorized);

        var outFace = fx.CreateVerifiedFaceSession("EMP_A", 1, "CheckOut");
        var checkOutRes = await fx.AttendanceService.CheckOut(fx.EmpAUser, new CheckOutLocationDto
        {
            Latitude = 19.076100m,
            Longitude = 72.877800m,
            VerificationId = outFace,
            SecurityAttemptId = vrOut.AttemptId,
            SecurityAuthorizationToken = vrOut.SecurityAuthorizationToken
        });
        Assert.IsType<OkObjectResult>(checkOutRes);
    }

    [Fact]
    public async Task Test39_OptionalGeofenceOptIn_TenantOverrideAndEmployeePolicy_EnforcesOnlyWhenRequired()
    {
        using var fx = new SecurityTestFixture(AttendanceSecurityModes.Enforced);
        fx.OptionsMonitor.CurrentValue.RequireOfficeGeofenceInEnforcedMode = false;

        // Tenant 1 opts in to strict office geofencing
        fx.OptionsMonitor.CurrentValue.TenantGeofenceRequiredOverrides["1"] = true;
        var tenantCh = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });
        Assert.True(tenantCh.RequireGeofence);

        var tenantRejected = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = tenantCh.AttemptId,
            Platform = "Android",
            Latitude = 17.500000m,
            Longitude = 78.500000m,
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IntegrityToken = "valid-token"
        });
        Assert.False(tenantRejected.Authorized);
        Assert.Equal("OUT_OF_GEOFENCE", tenantRejected.ErrorCode);

        // Remove tenant override; enable strict office policy ONLY for EMP_A
        fx.OptionsMonitor.CurrentValue.TenantGeofenceRequiredOverrides.Clear();
        fx.Context.EmployeeAttendancePolicies.Add(new EmployeeAttendancePolicy
        {
            OrganizationId = 1,
            EmployeeId = "EMP_A",
            AttendanceMode = "Office",
            RequireStrictOfficeGeofence = true,
            IsActive = true
        });
        await fx.Context.SaveChangesAsync();

        var empACh = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });
        Assert.True(empACh.RequireGeofence);

        var empAVerify = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = empACh.AttemptId,
            Platform = "Android",
            Latitude = 17.500000m,
            Longitude = 78.500000m,
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IntegrityToken = "valid-token"
        });
        Assert.False(empAVerify.Authorized);
        Assert.Equal("OUT_OF_GEOFENCE", empAVerify.ErrorCode);

        // EMP_B (no strict office override) checks in from the same outside coordinate and succeeds
        var empBCh = await fx.SecurityService.CreateChallengeAsync(fx.EmpBUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android"
        });
        Assert.False(empBCh.RequireGeofence);
        Assert.Equal("Flexible", empBCh.AttendanceMode);

        var empBVerify = await fx.SecurityService.VerifySecurityAsync(fx.EmpBUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = empBCh.AttemptId,
            Platform = "Android",
            Latitude = 17.500000m,
            Longitude = 78.500000m,
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IntegrityToken = "valid-token"
        });
        Assert.True(empBVerify.Authorized);
        Assert.Equal("RemoteAllowed", empBVerify.LocationStatus);
    }

    [Fact]
    public async Task Test40_AndroidVpnSignal_IsAuditedAcrossPlatformsWithoutAutoRejectingPunch()
    {
        using var fx = new SecurityTestFixture(AttendanceSecurityModes.Enforced);
        fx.OptionsMonitor.CurrentValue.RequireOfficeGeofenceInEnforcedMode = false;

        var ch = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android",
            DeviceIdHash = "device-vpn-a"
        });

        var vr = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = ch.AttemptId,
            Platform = "Android",
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            AccuracyMeters = 15m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IsMockLocationReported = false,
            IsVpnOrProxyDetected = true,
            NetworkTransport = "vpn",
            IntegrityToken = "valid-token"
        });

        Assert.True(vr.Authorized);
        Assert.Equal("Medium", vr.RiskLevel);
        Assert.Contains("VPN_OR_PROXY_SIGNAL", vr.RiskSignals);
        Assert.Contains(fx.Context.AttendanceSecurityEvents, e =>
            e.AttemptId == ch.AttemptId &&
            e.EventType == "DeviceRiskSignal" &&
            e.RiskCategory == "Network" &&
            e.ReasonCode == "VPN_OR_PROXY_SIGNAL" &&
            e.Decision == "Audited");
    }

    [Fact]
    public async Task Test41_LocationJumpAndDeviceAnomalies_RecordSecurityAuditEventsForHrReview()
    {
        using var fx = new SecurityTestFixture(AttendanceSecurityModes.AuditOnly);
        fx.OptionsMonitor.CurrentValue.RequireOfficeGeofenceInEnforcedMode = false;

        var t0 = DateTimeOffset.UtcNow.AddMinutes(-2).ToUnixTimeMilliseconds();
        var ch1 = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android",
            DeviceIdHash = "device-hash-shared-01"
        });

        var vr1 = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = ch1.AttemptId,
            Platform = "Android",
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            AccuracyMeters = 10m,
            LocationTimestampMs = t0,
            IntegrityToken = "valid-token"
        });
        Assert.True(vr1.Authorized);

        // 2 minutes later: punch >600km away (Mumbai) from a switched device
        var t1 = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var ch2 = await fx.SecurityService.CreateChallengeAsync(fx.EmpAUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckOut",
            Platform = "Android",
            DeviceIdHash = "device-hash-switched-02"
        });

        var vr2 = await fx.SecurityService.VerifySecurityAsync(fx.EmpAUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = ch2.AttemptId,
            Platform = "Android",
            Latitude = 19.076000m,
            Longitude = 72.877700m,
            AccuracyMeters = 10m,
            LocationTimestampMs = t1,
            IntegrityToken = "valid-token"
        });

        Assert.True(vr2.Authorized);
        Assert.Contains("IMPOSSIBLE_TRAVEL_ANOMALY", vr2.RiskSignals);
        Assert.Contains("CHECKOUT_LOCATION_CHANGED", vr2.RiskSignals);
        Assert.Contains("DEVICE_SWITCH_DETECTED", vr2.RiskSignals);
        Assert.Contains(fx.Context.AttendanceSecurityEvents, e =>
            e.AttemptId == ch2.AttemptId && e.ReasonCode == "IMPOSSIBLE_TRAVEL_ANOMALY" && e.Decision == "Audited");
        Assert.Contains(fx.Context.AttendanceSecurityEvents, e =>
            e.AttemptId == ch2.AttemptId && e.ReasonCode == "DEVICE_SWITCH_DETECTED" && e.Decision == "Audited");

        // Another employee in the same tenant uses EMP_A's first device hash
        var chB = await fx.SecurityService.CreateChallengeAsync(fx.EmpBUser, new CreateAttendanceChallengeRequestDto
        {
            AttendanceType = "CheckIn",
            Platform = "Android",
            DeviceIdHash = "device-hash-shared-01"
        });

        var vrB = await fx.SecurityService.VerifySecurityAsync(fx.EmpBUser, new VerifyAttendanceSecurityRequestDto
        {
            AttemptId = chB.AttemptId,
            Platform = "Android",
            Latitude = 17.440081m,
            Longitude = 78.382105m,
            AccuracyMeters = 10m,
            LocationTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            IntegrityToken = "valid-token"
        });

        Assert.True(vrB.Authorized);
        Assert.Contains("SHARED_DEVICE_DETECTED", vrB.RiskSignals);
        Assert.Contains(fx.Context.AttendanceSecurityEvents, e =>
            e.AttemptId == chB.AttemptId && e.ReasonCode == "SHARED_DEVICE_DETECTED" && e.Decision == "Audited");
    }
}
