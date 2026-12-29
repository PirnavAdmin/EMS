using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Amazon;
using Amazon.Rekognition;
using Amazon.Rekognition.Model;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using EmployeeManagementSystem.Controllers;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EmployeeManagementSystem.Tests;

public class FaceVerificationErrorHandlingTests
{
    private sealed class StubAmazonS3Client : AmazonS3Client
    {
        public Func<PutObjectRequest, Task<PutObjectResponse>>? OnPutObjectAsync { get; set; }
        public Func<GetObjectRequest, Task<GetObjectResponse>>? OnGetObjectAsync { get; set; }

        public StubAmazonS3Client()
            : base(new BasicAWSCredentials("test-key", "test-secret"), RegionEndpoint.APSouth2)
        {
        }

        public override Task<PutObjectResponse> PutObjectAsync(
            PutObjectRequest request,
            CancellationToken cancellationToken = default) =>
            OnPutObjectAsync != null
                ? OnPutObjectAsync(request)
                : Task.FromResult(new PutObjectResponse { HttpStatusCode = System.Net.HttpStatusCode.OK });

        public override Task<GetObjectResponse> GetObjectAsync(
            GetObjectRequest request,
            CancellationToken cancellationToken = default) =>
            OnGetObjectAsync != null
                ? OnGetObjectAsync(request)
                : Task.FromResult(new GetObjectResponse
                {
                    ResponseStream = new MemoryStream(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 5, 6, 7, 8 })
                });
    }

    private sealed class StubAmazonRekognitionClient : AmazonRekognitionClient
    {
        public Func<DetectFacesRequest, Task<DetectFacesResponse>>? OnDetectFacesAsync { get; set; }
        public Func<CompareFacesRequest, Task<CompareFacesResponse>>? OnCompareFacesAsync { get; set; }

        public StubAmazonRekognitionClient()
            : base(new BasicAWSCredentials("test-key", "test-secret"), RegionEndpoint.APSouth1)
        {
        }

        public override Task<DetectFacesResponse> DetectFacesAsync(
            DetectFacesRequest request,
            CancellationToken cancellationToken = default) =>
            OnDetectFacesAsync != null
                ? OnDetectFacesAsync(request)
                : Task.FromResult(new DetectFacesResponse
                {
                    FaceDetails = new List<FaceDetail>
                    {
                        new()
                        {
                            Confidence = 99.5f,
                            BoundingBox = new BoundingBox { Width = 0.5f, Height = 0.5f },
                            Quality = new ImageQuality { Brightness = 80f, Sharpness = 80f }
                        }
                    }
                });

        public override Task<CompareFacesResponse> CompareFacesAsync(
            CompareFacesRequest request,
            CancellationToken cancellationToken = default) =>
            OnCompareFacesAsync != null
                ? OnCompareFacesAsync(request)
                : Task.FromResult(new CompareFacesResponse
                {
                    FaceMatches = new List<CompareFacesMatch>
                    {
                        new()
                        {
                            Similarity = 98.5f,
                            Face = new ComparedFace { BoundingBox = new BoundingBox { Width = 0.5f, Height = 0.5f } }
                        }
                    }
                });
    }

    private sealed class NoOpFaceSchemaInitializer : IFaceVerificationSchemaInitializer
    {
        public Task EnsureSchemaAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task EnsureAllTenantsSchemaAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NoOpFaceAuditService : IFaceAuditService
    {
        public Task LogVerificationAttemptAsync(
            string employeeId,
            int organizationId,
            Guid? verificationSessionId,
            string attendanceType,
            string matchStatus,
            decimal? matchScore,
            string livenessStatus,
            string blinkStatus,
            string? failureReason,
            DateTime? verifiedAt,
            ClaimsPrincipal? user = null,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeHistoryAsync(
            ClaimsPrincipal user,
            int limit = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FaceVerificationLogDto>>(Array.Empty<FaceVerificationLogDto>());

        public Task<IReadOnlyList<FaceVerificationLogDto>> GetAdminLogsAsync(
            ClaimsPrincipal user,
            string? employeeId = null,
            int limit = 100,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FaceVerificationLogDto>>(Array.Empty<FaceVerificationLogDto>());
    }

    private sealed class NoOpPermissionService : IPermissionService
    {
        public Task<List<object>> GetFinalPermissions(string employeeId) => Task.FromResult(new List<object>());
        public Task<bool> HasPermission(ClaimsPrincipal user, int moduleId, string permission) => Task.FromResult(false);
        public Task<bool> HasModulePermission(ClaimsPrincipal user, string moduleName, string permission) => Task.FromResult(false);
        public Task<bool> HasModuleAccessAsync(string employeeId, int moduleId) => Task.FromResult(false);
        public Task<HashSet<string>> GetEmployeesWithModuleAccessAsync(IEnumerable<string> employeeIds, int moduleId) => Task.FromResult(new HashSet<string>());
        public Task<bool> HasModulePermissionByNameAsync(ClaimsPrincipal user, string moduleName, string permission = "view", CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class StubFaceRegistrationService : IFaceRegistrationService
    {
        public Task<FaceStatusResponseDto> GetStatusAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceStatusResponseDto> RegisterAsync(ClaimsPrincipal user, FaceRegistrationRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceStatusResponseDto> RequestReRegistrationAsync(ClaimsPrincipal user, AdminReRegisterFaceRequest? request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceStatusResponseDto> RevokeAsync(ClaimsPrincipal user, AdminRevokeFaceRequest? request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AdminFaceProfileSummaryDto>> GetOrganizationProfilesAsync(ClaimsPrincipal user, string? search = null, string? status = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceStatusResponseDto> SetAlternativeAttendanceAsync(ClaimsPrincipal user, AdminAlternativeAttendanceRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceIdentitySummaryDto> GetFaceIdentitySummaryAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceIdentityPagedResponseDto> GetFaceIdentityRegistrationsAsync(ClaimsPrincipal user, FaceIdentityQueryDto query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceIdentityDetailDto> GetFaceIdentityDetailAsync(ClaimsPrincipal user, string employeeId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceIdentityImageResponseDto> GetRegisteredFaceImageAsync(ClaimsPrincipal user, string employeeId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceIdentityDetailDto> RegisterEmployeeFaceAsync(ClaimsPrincipal user, string employeeId, ReRegisterEmployeeFaceRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FaceIdentityDetailDto> ReRegisterEmployeeFaceAsync(ClaimsPrincipal user, string employeeId, ReRegisterEmployeeFaceRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeFaceHistoryAsync(ClaimsPrincipal user, string employeeId, int limit = 50, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<AttendanceFaceOverviewPagedDto> GetAttendanceFaceOverviewAsync(ClaimsPrincipal user, AttendanceFaceOverviewQueryDto query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private sealed class StubFaceLivenessService : IFaceLivenessService
    {
        public Task<CreateFaceSessionResponseDto> CreateSessionAsync(ClaimsPrincipal user, CreateFaceSessionRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CompleteLivenessResponseDto> CompleteLivenessAsync(ClaimsPrincipal user, CompleteLivenessRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private static (SqliteConnection Conn, AppDbContext Context, IConfiguration Config, ClaimsPrincipal User, EmployeeFaceProfile Profile) CreateFixture()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();

        var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(conn)
            .Options;

        var ctx = new AppDbContext(dbOptions);
        ctx.Database.EnsureCreated();

        ctx.Roles.Add(new Role
        {
            RoleId = 52,
            Name = "Employee",
            IsActive = true,
            OrganizationId = 4
        });

        ctx.Employees.Add(new Employee
        {
            Employee_Id = "P003",
            Name = "Test Employee",
            Department = "IT",
            RoleId = 52,
            RoleName = "Employee",
            Status = "Active",
            Email = "p003@demo.local",
            CTC = 600000m,
            JoiningDate = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            OrganizationId = 4,
            AdminId = 4
        });

        var profile = new EmployeeFaceProfile
        {
            EmployeeId = "P003",
            OrganizationId = 4,
            FaceReferenceKey = "face-profiles/4/P003/reference-test.jpg",
            IsRegistered = true,
            Status = "Active",
            FailureCount = 0
        };
        ctx.EmployeeFaceProfiles.Add(profile);
        ctx.SaveChanges();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AWS:S3:BucketName"] = "facecapturebucket",
                ["FaceVerification:MatchThreshold"] = "90",
                ["FaceVerification:TicketExpiryMinutes"] = "5"
            })
            .Build();

        var user = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("EmployeeId", "P003"),
            new Claim("OrganizationId", "4"),
            new Claim(ClaimTypes.Role, "Employee"),
            new Claim("RoleId", "52")
        }, "TestAuth"));

        return (conn, ctx, config, user, profile);
    }

    private static IFormFile CreateSelfieFormFile()
    {
        var bytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4 };
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, bytes.Length, "CapturedImage", "selfie.jpg")
        {
            Headers = new HeaderDictionary(),
            ContentType = "image/jpeg"
        };
    }

    private static FaceRecognitionController BuildController(
        AppDbContext ctx,
        IConfiguration config,
        IMemoryCache cache,
        ClaimsPrincipal user,
        IAmazonS3 s3,
        IAmazonRekognition rekognition)
    {
        var httpAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } };
        var matchingService = new FaceMatchingService(
            rekognition,
            s3,
            config,
            cache,
            NullLogger<FaceMatchingService>.Instance);

        var verificationService = new FaceVerificationService(
            ctx,
            s3,
            config,
            cache,
            matchingService,
            new NoOpFaceAuditService(),
            new NoOpFaceSchemaInitializer(),
            httpAccessor,
            NullLogger<FaceVerificationService>.Instance);

        return new FaceRecognitionController(
            new StubFaceRegistrationService(),
            new StubFaceLivenessService(),
            verificationService,
            new NoOpFaceAuditService(),
            new NoOpPermissionService(),
            NullLogger<FaceRecognitionController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = user }
            }
        };
    }

    [Fact]
    public async Task Verify_WhenAwsCredentialsFailToResolve_ReturnsSanitized503_Not500_AndPreservesFailureCount()
    {
        var (conn, ctx, config, user, profile) = CreateFixture();
        await using var _ = ctx;
        using var __ = conn;
        using var cache = new MemoryCache(new MemoryCacheOptions());

        using var s3 = new StubAmazonS3Client
        {
            OnPutObjectAsync = _ => Task.FromException<PutObjectResponse>(new AmazonClientException("Failed to resolve AWS credentials."))
        };
        using var rekognition = new StubAmazonRekognitionClient
        {
            OnDetectFacesAsync = _ => Task.FromException<DetectFacesResponse>(
                new AmazonClientException("Failed to resolve AWS credentials. Secrets check: AKIAIOSFODNN7EXAMPLE"))
        };

        var controller = BuildController(ctx, config, cache, user, s3, rekognition);

        var result = await controller.Verify(new AttendanceVerificationRequest
        {
            AttendanceType = "CheckIn",
            BlinkVerified = true,
            BlinkCount = 2,
            CapturedImage = CreateSelfieFormFile()
        }, CancellationToken.None);

        var obj = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, obj.StatusCode);

        var payloadJson = JsonSerializer.Serialize(obj.Value);
        Assert.Contains("AWS_SERVICE_UNAVAILABLE", payloadJson);
        Assert.DoesNotContain("AKIA", payloadJson);
        Assert.DoesNotContain("resolve AWS credentials", payloadJson);
        Assert.Equal(0, profile.FailureCount);
    }

    [Fact]
    public async Task Verify_WhenS3OrCompareFacesHitsAmazonClientException_ReturnsSanitized503_Not500()
    {
        var (conn, ctx, config, user, profile) = CreateFixture();
        await using var _ = ctx;
        using var __ = conn;
        using var cache = new MemoryCache(new MemoryCacheOptions());

        using var s3 = new StubAmazonS3Client
        {
            OnPutObjectAsync = _ => Task.FromException<PutObjectResponse>(new AmazonClientException("Failed to resolve AWS credentials.")),
            OnGetObjectAsync = _ => Task.FromException<GetObjectResponse>(new AmazonClientException("Failed to resolve AWS credentials."))
        };
        using var rekognition = new StubAmazonRekognitionClient();

        var controller = BuildController(ctx, config, cache, user, s3, rekognition);

        var result = await controller.Verify(new AttendanceVerificationRequest
        {
            AttendanceType = "CheckIn",
            BlinkVerified = true,
            BlinkCount = 2,
            CapturedImage = CreateSelfieFormFile()
        }, CancellationToken.None);

        var obj = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, obj.StatusCode);

        var payloadJson = JsonSerializer.Serialize(obj.Value);
        Assert.Contains("AWS_SERVICE_UNAVAILABLE", payloadJson);
        Assert.Equal(0, profile.FailureCount);
    }

    [Fact]
    public async Task Verify_WhenAwsSucceedsAndFaceMatches_IssuesVerificationId_WithZeroRegression()
    {
        var (conn, ctx, config, user, profile) = CreateFixture();
        await using var _ = ctx;
        using var __ = conn;
        using var cache = new MemoryCache(new MemoryCacheOptions());

        using var s3 = new StubAmazonS3Client();
        using var rekognition = new StubAmazonRekognitionClient();

        var controller = BuildController(ctx, config, cache, user, s3, rekognition);

        var result = await controller.Verify(new AttendanceVerificationRequest
        {
            AttendanceType = "CheckIn",
            BlinkVerified = true,
            BlinkCount = 2,
            CapturedImage = CreateSelfieFormFile()
        }, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var dto = Assert.IsType<FaceVerificationResponseDto>(ok.Value);
        Assert.True(dto.Verified);
        Assert.NotNull(dto.VerificationId);
        Assert.Equal("Matched", dto.MatchStatus);
    }

    [Fact]
    public async Task Verify_WhenAwsRequestTimesOut_ReturnsSanitized504_Not500_AndPreservesFailureCount()
    {
        var (conn, ctx, config, user, profile) = CreateFixture();
        await using var _ = ctx;
        using var __ = conn;
        using var cache = new MemoryCache(new MemoryCacheOptions());

        using var s3 = new StubAmazonS3Client();
        using var rekognition = new StubAmazonRekognitionClient
        {
            OnDetectFacesAsync = _ => Task.FromException<DetectFacesResponse>(
                new TaskCanceledException("Simulated AWS SDK HTTP timeout"))
        };

        var controller = BuildController(ctx, config, cache, user, s3, rekognition);

        var result = await controller.Verify(new AttendanceVerificationRequest
        {
            AttendanceType = "CheckIn",
            BlinkVerified = true,
            BlinkCount = 2,
            CapturedImage = CreateSelfieFormFile()
        }, CancellationToken.None);

        var obj = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status504GatewayTimeout, obj.StatusCode);

        var payloadJson = JsonSerializer.Serialize(obj.Value);
        Assert.Contains("NETWORK_TIMEOUT", payloadJson);
        Assert.DoesNotContain("Simulated AWS SDK", payloadJson);
        Assert.Equal(0, profile.FailureCount);
    }

    [Fact]
    public async Task Verify_WhenFaceDoesNotMatchThreshold_Returns422FaceMismatch_AndIncrementsFailureCount()
    {
        var (conn, ctx, config, user, profile) = CreateFixture();
        await using var _ = ctx;
        using var __ = conn;
        using var cache = new MemoryCache(new MemoryCacheOptions());

        using var s3 = new StubAmazonS3Client();
        using var rekognition = new StubAmazonRekognitionClient
        {
            OnCompareFacesAsync = _ => Task.FromResult(new CompareFacesResponse
            {
                FaceMatches = new List<CompareFacesMatch>
                {
                    new()
                    {
                        Similarity = 62.5f,
                        Face = new ComparedFace { BoundingBox = new BoundingBox { Width = 0.5f, Height = 0.5f } }
                    }
                }
            })
        };

        var controller = BuildController(ctx, config, cache, user, s3, rekognition);

        var result = await controller.Verify(new AttendanceVerificationRequest
        {
            AttendanceType = "CheckIn",
            BlinkVerified = true,
            BlinkCount = 2,
            CapturedImage = CreateSelfieFormFile()
        }, CancellationToken.None);

        var unprocessable = Assert.IsType<UnprocessableEntityObjectResult>(result);
        var payloadJson = JsonSerializer.Serialize(unprocessable.Value);
        Assert.Contains("FACE_MISMATCH", payloadJson);
        Assert.Contains("\"Verified\":false", payloadJson);
        Assert.DoesNotContain("\"VerificationId\":\"", payloadJson);
        Assert.Equal(1, profile.FailureCount);
    }
}
