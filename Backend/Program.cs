using Amazon;
using Amazon.Rekognition;
using Amazon.S3;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.BackgroundService.Logistics;
using EmployeeManagementSystem.BackgroundServices;
using EmployeeManagementSystem.BackgroundServices.Logistics;
using EmployeeManagementSystem.Controllers;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.HostedServices;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using EmployeeManagementSystem.Services;
using EmployeeManagementSystem.Services.Logistics;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Hangfire;
using Hangfire.MySql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder.Extensions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;
using QuestPDF.Infrastructure;
using QuestPDF.Infrastructure;
using System;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Security.Claims;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// varsha - Automated verification runner for Audit Logging System
if 
(args.Contains("--test") || args.Contains("--verify-audit"))
{
    var runner = new EmployeeManagementSystem.Helpers.AuditLogVerificationRunner();
    bool passed = await runner.RunAllTestsAsync();
    Environment.Exit(passed ? 0 : 1);
    return;
}

if (args.Contains("--verify-face"))
{
    var faceRunner = new EmployeeManagementSystem.Helpers.FaceRecognitionVerificationRunner();
    bool passed = faceRunner.RunAllTests();
    Environment.Exit(passed ? 0 : 1);
    return;
}


//// ================= FIREBASE CONFIGURATION =================

//// Firebase configuration for Mobile Push Notifications
//const string firebaseProjectId = "peoplehrsync";

//var firebaseCredentialsPath =
//    Environment.GetEnvironmentVariable("FIREBASE_CREDENTIALS_PATH")
//    ?? builder.Configuration["Firebase:CredentialsPath"]
//    ?? (builder.Environment.IsDevelopment() ? null : "/run/secrets/firebase-admin.json");

//if (!string.IsNullOrEmpty(firebaseCredentialsPath) && File.Exists(firebaseCredentialsPath))
//{
//    try
//    {
//        FirebaseApp.Create(new AppOptions
//        {
//            Credential = GoogleCredential.FromFile(firebaseCredentialsPath),
//            ProjectId = firebaseProjectId
//        });

//        Console.WriteLine(
//            $"Firebase initialized for project: {firebaseProjectId}");

//        builder.Services.AddSingleton<FirebaseMessaging>(
//            _ => FirebaseMessaging.DefaultInstance);
//    }

// ================= FIREBASE CONFIGURATION =================

// Firebase configuration for Mobile Push Notifications

const string firebaseProjectId = "peoplehrsync";

var firebaseCredentialsPath =
    Environment.GetEnvironmentVariable("FIREBASE_CREDENTIALS_PATH")
    ?? builder.Configuration["Firebase:CredentialsPath"]
    ?? (builder.Environment.IsDevelopment()
        ? null
        : "/run/secrets/firebase-admin.json");

if (builder.Environment.IsDevelopment() &&
    (string.IsNullOrWhiteSpace(firebaseCredentialsPath) || !File.Exists(firebaseCredentialsPath)))
{
    Console.WriteLine(
        "[Firebase] Warning: Credentials file is missing or unconfigured in Development. Skipping Firebase initialization; push notifications are unavailable in this local run.");
}
else
{
    if (string.IsNullOrWhiteSpace(firebaseCredentialsPath))
    {
        throw new InvalidOperationException(
            "Firebase credentials path is not configured.");
    }

    if (!File.Exists(firebaseCredentialsPath))
    {
        throw new FileNotFoundException(
            "Firebase service account file not found.",
            firebaseCredentialsPath);
    }

    try
    {
        // Reuse an existing Firebase app, or initialize it.
        var firebaseApp = FirebaseApp.DefaultInstance
            ?? FirebaseApp.Create(new AppOptions
            {
                Credential = GoogleCredential.FromFile(
                    firebaseCredentialsPath),
                ProjectId = firebaseProjectId
            });

        // Get messaging instance for the initialized app.
        var messaging = FirebaseMessaging.GetMessaging(firebaseApp);

        // Register Firebase Messaging with dependency injection.
        builder.Services.AddSingleton<FirebaseMessaging>(messaging);

        Console.WriteLine(
            $"[Firebase] Initialized successfully: {firebaseProjectId}");
    }
    catch (Exception ex)
    {
        throw new InvalidOperationException(
            "Firebase initialization failed. Check the service account configuration.",
            ex);
    }
}

// ================= SERVICES =================

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
    })
    .ConfigureApiBehaviorOptions(options => {
        options.SuppressModelStateInvalidFilter = true;
    });

builder.Services.AddHttpContextAccessor();
// ================= AWS S3 CONFIGURATION =================

var awsRegion = builder.Configuration["AWS:S3:Region"];

if (string.IsNullOrWhiteSpace(awsRegion))
{
    throw new InvalidOperationException(
        "AWS S3 region is not configured in appsettings.json.");
}

var rekognitionRegion = builder.Configuration["AWS:Rekognition:Region"];
if (string.IsNullOrWhiteSpace(rekognitionRegion))
{
    rekognitionRegion = awsRegion;
}

builder.Services.AddSingleton<IAmazonS3>(_ =>
{
    return new AmazonS3Client(
        RegionEndpoint.GetBySystemName(awsRegion));
});
builder.Services.AddSingleton<IAmazonRekognition>(
    _ => new AmazonRekognitionClient(
        RegionEndpoint.GetBySystemName(rekognitionRegion)));

builder.Services.AddHttpClient("AwsSts", client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
});

builder.Services.AddScoped<
    ISelfieStorageService,
    SelfieStorageService>();

builder.Services.AddScoped<IFaceVerificationSchemaInitializer, FaceVerificationSchemaInitializer>();
builder.Services.AddScoped<IFaceAuditService, FaceAuditService>();
builder.Services.AddScoped<IFaceMatchingService, FaceMatchingService>();
builder.Services.AddScoped<IFaceLivenessService, FaceLivenessService>();
builder.Services.AddScoped<IFaceRegistrationService, FaceRegistrationService>();
builder.Services.AddScoped<IFaceVerificationService, FaceVerificationService>();

// Protect sender-account SMTP passwords at rest. Configure DataProtection:KeysPath to a persistent, access-restricted volume in production.
var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
var dataProtectionBuilder = builder.Services.AddDataProtection()
    .SetApplicationName("EmployeeManagementSystem");
if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    Directory.CreateDirectory(dataProtectionKeysPath);
    dataProtectionBuilder.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
}

builder.Services.AddScoped<IEmailService, EmailService>();

builder.Services.AddScoped<JwtHelper>();

builder.Services.AddMemoryCache();
builder.Services.AddScoped<ITenantProvider, TenantProvider>();
builder.Services.AddScoped<ITenantService, TenantService>();

var serverVersion = new MySqlServerVersion(new Version(8, 0, 36));

builder.Services.AddDbContext<MasterDbContext>(options =>
{
    var masterConn = builder.Configuration.GetConnectionString("MasterConnection")
        ?? throw new InvalidOperationException("MasterConnection string is not configured in appsettings.json.");
    options.UseMySql(
        masterConn,
        serverVersion,
        mysqlOptions =>
        {
            mysqlOptions.EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(10),
                errorNumbersToAdd: null);
        });
});

builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
{
    var tenantProvider = serviceProvider.GetRequiredService<ITenantProvider>();
    var connStr = tenantProvider.GetTenantConnectionString();
    if (string.IsNullOrWhiteSpace(connStr))
    {
        connStr = builder.Configuration.GetConnectionString("MasterConnection")!;
    }
    options.UseMySql(
        connStr,
        serverVersion,
        mysqlOptions =>
        {
            mysqlOptions.EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(10),
                errorNumbersToAdd: null);
        });
});
builder.Services.AddHangfire(config =>
{
    var masterConn = builder.Configuration.GetConnectionString("MasterConnection")
        ?? throw new InvalidOperationException("MasterConnection string is not configured in appsettings.json.");
    config.UseStorage(
        new MySqlStorage(
            masterConn,
            new MySqlStorageOptions
            {
                PrepareSchemaIfNecessary = true,
                QueuePollInterval = TimeSpan.FromSeconds(15)
            }
        ));
});

builder.Services.AddHangfireServer(options =>
{
    options.WorkerCount = 3;
});
builder.Services.AddScoped<IOfferLetterService, OfferLetterService>();

builder.Services.AddScoped<IPaySlipService, PaySlipService>();

builder.Services.AddScoped<IDashboardService, DashboardService>();

builder.Services.AddScoped<IAttendanceService, AttendanceService>();

builder.Services.AddScoped<LocationMismatchEmailJobService>();

builder.Services.AddScoped<IEmployeeService, EmployeeService>();

builder.Services.AddScoped<IEmployeeLeaveService, EmployeeLeaveService>();

builder.Services.AddScoped<ITaskManagementService, TaskManagementService>();

builder.Services.AddScoped<IAssetService, AssetService>();

builder.Services.AddScoped<IUserNotificationService, UserNotificationService>();

builder.Services.AddScoped<IUserDashboardService, UserDashboardService>();

builder.Services.AddScoped<IAdminNotificationService, AdminNotificationService>();

builder.Services.AddScoped<IRolePermissionService, RolePermissionService>();

builder.Services.AddScoped<IRoleService, RoleService>();

builder.Services.AddScoped<ReportsService>();

builder.Services.AddScoped<IManualPayslipService, ManualPayslipService>();

//builder.Services.AddHostedService<AutoCheckoutService>();

builder.Services.AddScoped<ExperienceOfferLetterService>();
builder.Services.AddScoped<ITeamService, TeamService>();

builder.Services.AddScoped<ModuleSearchService>();
builder.Services.AddScoped<
    IEmployeeDocumentService,
    EmployeeDocumentService>();
builder.Services.AddScoped<ILeaveBalanceService, LeaveBalanceService>();
builder.Services.AddScoped<ITicketService, TicketService>();

//builder.Services.AddHostedService<TicketAssignmentHostedService>();
builder.Services.AddScoped<ITicketAssignmentEngine, TicketAssignmentEngine>();
builder.Services.AddScoped<ITicketOverdueService, TicketOverdueService>();
builder.Services.AddHostedService<BirthdayEmailService>();
builder.Services.AddHostedService<TicketOverdueBackgroundService>();
builder.Services.AddScoped<IAgreementService, AgreementService>();
builder.Services.AddScoped<IAgreementTemplateService, AgreementTemplateService>();
builder.Services.AddScoped<IAdminAuthorizationService, AdminAuthorizationService>();

builder.Services.AddScoped<IRelievingLetterService, RelievingLetterService>();
builder.Services.AddScoped<IUserPermissionService, UserPermissionService>();
builder.Services.AddScoped<IPermissionService, PermissionService>();
builder.Services.AddScoped<IBrandingService, BrandingService>();

builder.Services.AddScoped<IFileStorageService, FileStorageService>();

builder.Services.AddScoped<IForm16Service, Form16Service>();

builder.Services.AddScoped<IEmployeeResignationService, EmployeeResignationService>();

builder.Services.AddScoped<IEmployeeClearanceService, EmployeeClearanceService>();

builder.Services.AddScoped<IExitInterviewService, ExitInterviewService>();

builder.Services.AddScoped<IFullFinalSettlementService, FullFinalSettlementService>();

builder.Services.AddScoped<IWorkflowEngineService, WorkflowEngineService>();

builder.Services.AddScoped<IShiftService, ShiftService>();

builder.Services.AddScoped<IEmployeeShiftService, EmployeeShiftService>();

builder.Services.AddScoped<IShiftRosterService, ShiftRosterService>();

builder.Services.AddScoped<IShiftPlannerService, ShiftPlannerService>();

builder.Services.AddScoped<IShiftSwapService, ShiftSwapService>();

builder.Services.AddScoped<IShiftChangeRequestService, ShiftChangeRequestService>();

builder.Services.AddScoped<IEmployeeWeeklyOffService, EmployeeWeeklyOffService>();

builder.Services.AddScoped<IShiftRotationService, ShiftRotationService>();
builder.Services.AddScoped<ISuperAdminService, SuperAdminService>();
builder.Services.AddScoped<IAdminPermissionService, AdminPermissionService>();
builder.Services.AddScoped<
    IAdminSubscriptionService,
    AdminSubscriptionService>();

builder.Services.AddScoped<
    IExperienceLetterService,
    ExperienceLetterService>();
builder.Services.AddScoped<
    IEmployeeSalaryStructureService,
    EmployeeSalaryStructureService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
//builder.Services.AddHostedService<BirthdayEmailService>();
builder.Services.AddScoped<
    IFcmNotificationService,
    FcmNotificationService>();
builder.Services.AddScoped<ITemplateService, TemplateService>();
builder.Services.AddScoped<
    IAppraisalSalaryService,
    AppraisalSalaryService>();//Vishnu change
//builder.Services.AddScoped<PermissionFilter>();

// ================= LOGISTICS GROUP 1 SERVICES =================
builder.Services.AddScoped<ILogisticsSettingsService, LogisticsSettingsService>();
builder.Services.AddScoped<INumberSequenceService, NumberSequenceService>();
builder.Services.AddScoped<IBasicMastersService, BasicMastersService>();
builder.Services.AddScoped<IGeofenceService, GeofenceService>();
builder.Services.AddScoped<ILocationRouteService, LocationRouteService>();
builder.Services.AddScoped<ICommercialMastersService, CommercialMastersService>();
builder.Services.AddScoped<IRateCalculationService, RateCalculationService>();
builder.Services.AddScoped<IFleetService, FleetService>();
builder.Services.AddScoped<IDriverService, DriverService>();
builder.Services.AddScoped<IComplianceService, ComplianceService>();
builder.Services.AddScoped<ILogisticsExpiryAlertService, LogisticsExpiryAlertService>();
builder.Services.AddScoped<IDispatchEligibilityService, DispatchEligibilityService>();
builder.Services.AddHostedService<LogisticsExpiryAlertHostedService>();


// Logistics Reports Services (Module #1013)
builder.Services.AddScoped<ILogisticsReportAccessResolver, LogisticsReportAccessResolver>();
builder.Services.AddScoped<ILogisticsReportRepository, LogisticsReportRepository>();
builder.Services.AddScoped<ILogisticsReportService, LogisticsReportService>();
builder.Services.AddScoped<ILogisticsReportExportService, LogisticsReportExportService>();

// Logistics Freight & Billing Services (Module #1011)
builder.Services.AddScoped<ILogisticsBillingAccessResolver, LogisticsBillingAccessResolver>();
builder.Services.AddScoped<ILogisticsBillingService, LogisticsBillingService>();
builder.Services.AddScoped<ILogisticsBillingExportService, LogisticsBillingExportService>();

// Logistics Expenses & Settlements Services (Module #1010)
builder.Services.AddScoped<IDriverSettlementRepository, DriverSettlementRepository>();
builder.Services.AddScoped<ILogisticsExpensesSettlementsService, DriverSettlementService>();
builder.Services.AddScoped<ILogisticsExpensesExportService, LogisticsExpensesExportService>();

// Logistics Dashboard Services (Module #1001)
builder.Services.AddScoped<ILogisticsDashboardRepository, LogisticsDashboardRepository>();
builder.Services.AddScoped<ILogisticsDashboardService, LogisticsDashboardService>();
builder.Services.AddScoped<ILogisticsDashboardExportService, LogisticsDashboardExportService>();

// Logistics Payroll Bridge, E-Way Bill & Customer Portal Services
builder.Services.AddScoped<IPayrollBridgeService, PayrollBridgeService>();
builder.Services.Configure<EwayBillOptions>(builder.Configuration.GetSection("EwayBill"));
builder.Services.AddHttpClient("EwayBillGsp");
builder.Services.AddScoped<IEwayBillProvider>(sp =>
{
    var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<EwayBillOptions>>().Value;
    return string.Equals(opts.Provider, "GSP", StringComparison.OrdinalIgnoreCase)
        ? ActivatorUtilities.CreateInstance<GspEwayBillProvider>(sp)
        : new MockEwayBillProvider();
});
builder.Services.AddScoped<IEwayBillService, EwayBillService>();
builder.Services.AddScoped<CustomerIsolationFilter>();
builder.Services.AddScoped<ICustomerPortalService, CustomerPortalService>();

// TypeFilterAttribute (PermissionAttribute) instantiates PermissionFilter via ObjectFactory.

// ================= LOGISTICS MODULE (BATCH 1) =================
builder.Services.AddScoped<ILogisticsTenantContextAccessor, LogisticsTenantContextAccessor>();
builder.Services.AddScoped<ILogisticsConnectionResolver, LogisticsConnectionResolver>();
builder.Services.AddScoped<ILogisticsFeatureFlagService, LogisticsFeatureFlagService>();
builder.Services.AddSingleton<ILogisticsDbContextFactory, LogisticsOpsDbContextFactory>();

builder.Services.AddDbContext<LogisticsOpsDbContext>((serviceProvider, options) =>
{
    var tenantAccessor = serviceProvider.GetRequiredService<ILogisticsTenantContextAccessor>();
    var tenantContext = tenantAccessor.Current
        ?? throw new UnauthorizedAccessException(
            "Validated Logistics tenant context is required before accessing LogisticsOpsDbContext.");

    options.UseMySql(
        tenantContext.ConnectionString,
        serverVersion,
        mysqlOptions =>
        {
            mysqlOptions.EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(10),
                errorNumbersToAdd: null);
        });
});

builder.Services.AddScoped<ILogisticsDriverProfileService, LogisticsDriverProfileService>();
builder.Services.AddScoped<ILogisticsVehicleService, LogisticsVehicleService>();
builder.Services.AddScoped<ILogisticsCustomerService, LogisticsCustomerService>();
builder.Services.AddScoped<ILogisticsLocationService, LogisticsLocationService>();
builder.Services.AddScoped<ILogisticsRouteService, LogisticsRouteService>();
builder.Services.AddScoped<ILogisticsRateCardService, LogisticsRateCardService>();

// ================= LOGISTICS MODULE (BATCH 2: STEPS 3-6) =================
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<IBookingService>(sp => sp.GetRequiredService<BookingService>());
builder.Services.AddScoped<IBulkBookingImportService, BulkBookingImportService>();
builder.Services.AddScoped<IConsignmentService, ConsignmentService>();
builder.Services.AddScoped<ITripStatusWorkflow, TripStatusWorkflow>();
builder.Services.AddScoped<ITripService, TripService>();
builder.Services.AddScoped<IDriverMobileService, DriverMobileService>();
builder.Services.AddScoped<ILogisticsDriverAppService, LogisticsDriverAppService>();

// ================= LOGISTICS MODULE (BATCH 3: STEPS 7-9) =================
builder.Services.AddScoped<ILiveTrackingService, LiveTrackingService>();
builder.Services.AddSingleton<IPodMediaStorage, PodMediaStorageService>();
builder.Services.AddScoped<ILogisticsTicketAdapter, LogisticsTicketAdapter>();
builder.Services.AddScoped<IPodAndSyncService, PodAndSyncService>();
builder.Services.AddScoped<LogisticsStaleGpsJob>();

// ================= LOGISTICS MODULE (BATCH 4: STEPS 10-12) =================
builder.Services.AddScoped<IWarehouseInboundService, WarehouseInboundService>();
builder.Services.AddScoped<IInventoryControlService, InventoryControlService>();
builder.Services.AddScoped<ILogisticsDocumentService, LogisticsDocumentService>();
builder.Services.AddScoped<IOpsQueryService, OpsQueryService>();

// ================= LOGISTICS REPORTS (MODULE #1013) =================
builder.Services.AddScoped<ILogisticsReportAccessResolver, LogisticsReportAccessResolver>();
builder.Services.AddScoped<ILogisticsReportRepository, LogisticsReportRepository>();
builder.Services.AddScoped<ILogisticsReportService, LogisticsReportService>();
builder.Services.AddScoped<ILogisticsReportExportService, LogisticsReportExportService>();

// ================= LOGISTICS FREIGHT & BILLING (MODULE #1011) =================
builder.Services.AddScoped<ILogisticsBillingAccessResolver, LogisticsBillingAccessResolver>();
builder.Services.AddScoped<ILogisticsBillingService, LogisticsBillingService>();
builder.Services.AddScoped<ILogisticsBillingExportService, LogisticsBillingExportService>();

// ================= LOGISTICS EXPENSES & SETTLEMENTS (MODULE #1010) =================
builder.Services.AddScoped<IDriverSettlementRepository, DriverSettlementRepository>();
builder.Services.AddScoped<ILogisticsExpensesSettlementsService, DriverSettlementService>();
builder.Services.AddScoped<ILogisticsExpensesExportService, LogisticsExpensesExportService>();

// ================= LOGISTICS DASHBOARD (MODULE #1001) =================
builder.Services.AddScoped<ILogisticsDashboardRepository, LogisticsDashboardRepository>();
builder.Services.AddScoped<ILogisticsDashboardService, LogisticsDashboardService>();
builder.Services.AddScoped<ILogisticsDashboardExportService, LogisticsDashboardExportService>();

// ================= PAYROLL / E-WAY BILL / CUSTOMER PORTAL =================
builder.Services.AddScoped<IPayrollBridgeService, PayrollBridgeService>();

builder.Services.Configure<EwayBillOptions>(
    builder.Configuration.GetSection("EwayBill"));

builder.Services.AddHttpClient("EwayBillGsp");

builder.Services.AddScoped<IEwayBillProvider>(sp =>
{
    var opts = sp
        .GetRequiredService<Microsoft.Extensions.Options.IOptions<EwayBillOptions>>()
        .Value;

    return string.Equals(
        opts.Provider,
        "GSP",
        StringComparison.OrdinalIgnoreCase)
        ? ActivatorUtilities.CreateInstance<GspEwayBillProvider>(sp)
        : new MockEwayBillProvider();
});

builder.Services.AddScoped<IEwayBillService, EwayBillService>();
builder.Services.AddScoped<CustomerIsolationFilter>();
builder.Services.AddScoped<ICustomerPortalService, CustomerPortalService>();

// ================= CORS =================

var configuredCorsOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>();

var allowedCorsOrigins = configuredCorsOrigins is { Length: > 0 }
    ? configuredCorsOrigins
    : new[]
    {
        "https://peoplehrsync.com",
        "http://localhost:3000",
        "http://localhost:4200",
        "http://localhost:5173",
         "http://localhost:5174",
          "http://localhost:8801",
        "https://test.hrms.pirnav.com",
         "https://www.test.hrms.pirnav.com"
    };

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        if (allowedCorsOrigins.Contains("*"))
        {
            policy.SetIsOriginAllowed(_ => true);
        }
        else
        {
            policy.WithOrigins(allowedCorsOrigins);
        }

        policy
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// ================= JWT =================

JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)

    .AddJwtBearer(options =>

    {
        options.RequireHttpsMetadata = false;
        options.SaveToken = true;

        options.TokenValidationParameters = new TokenValidationParameters

        {

            ValidateIssuer = true,

            ValidateAudience = true,

            ValidateLifetime = true,

            ValidateIssuerSigningKey = true,

            ValidIssuer = builder.Configuration["Jwt:Issuer"],

            ValidAudience = builder.Configuration["Jwt:Audience"],

            IssuerSigningKey = new SymmetricSecurityKey(

                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)

            ),

            RoleClaimType = ClaimTypes.Role,

            NameClaimType = "EmployeeId"

        };

    });

builder.Services.AddAuthorization();

// ================= SWAGGER =================

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>

{

    options.SwaggerDoc("v1", new OpenApiInfo

    {

        Title = "Employee Management System API",

        Version = "v1"

    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme

    {

        Name = "Authorization",

        Type = SecuritySchemeType.Http,

        Scheme = "bearer",

        BearerFormat = "JWT",

        In = ParameterLocation.Header,

        Description = "Enter: Bearer {your JWT token}"

    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement

    {

        {

            new OpenApiSecurityScheme

            {

                Reference = new OpenApiReference

                {

                    Type = ReferenceType.SecurityScheme,

                    Id = "Bearer"

                }

            },

            new string[] {}

        }

    });

});

// ================= BUILD =================
QuestPDF.Settings.License = LicenseType.Community;

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var masterDb = scope.ServiceProvider.GetRequiredService<MasterDbContext>();

    try
    {
        Console.WriteLine("Testing Master Database connection...");

        if (masterDb.Database.CanConnect())
        {
            Console.WriteLine("Master Database Connected Successfully.");
        }
        else
        {
            Console.WriteLine("Master Database Connection Failed.");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Master Database connection check error: {ex.Message}");
    }

    try
    {
        var faceSchemaInitializer = scope.ServiceProvider.GetRequiredService<IFaceVerificationSchemaInitializer>();
        await faceSchemaInitializer.EnsureAllTenantsSchemaAsync();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Face verification schema sync warning: {ex.Message}");
    }
}
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders =
        ForwardedHeaders.XForwardedFor |
        ForwardedHeaders.XForwardedProto
});

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles();

app.UseRouting();

app.UseCors("AllowAll");

app.UseSwagger();

app.UseSwaggerUI();
app.UseHangfireDashboard("/hangfire");

app.UseAuthentication();

app.UseAuthorization();

app.UseMiddleware<LogisticsTenantMiddleware>();

RecurringJob.AddOrUpdate<LogisticsStaleGpsJob>(
    "logistics-stale-gps-detector",
    job => job.ExecuteAsync(15, CancellationToken.None),
    Cron.MinuteInterval(5));

app.MapControllers();

app.Run();
    
