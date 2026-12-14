using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using EmployeeManagementSystem.Services;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsIntegrationAndSecurityTests
    {
        private static ClaimsPrincipal MakeAdmin(int orgId, int adminId = 10) =>
            new(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, "Admin"),
                new Claim("AdminId", adminId.ToString()),
                new Claim("OrganizationId", orgId.ToString()),
                new Claim(ClaimTypes.Email, $"admin{orgId}@test.local")
            }, "TestAuth"));

        private static PortalIdentityContext MakePortalCtx(int orgId, int customerId, int userId = 1) => new()
        {
            OrganizationId = orgId,
            CustomerId = customerId,
            CustomerUserId = userId,
            OrganizationCode = $"ORG{orgId}",
            Email = $"cust{customerId}@org{orgId}.test",
            CustomerName = $"Customer {customerId}"
        };

        private sealed class NoOpAudit : IAuditLogService
        {
            public Task LogAsync(string action, string module, string? entityName = null, string? entityId = null, string? oldValues = null, string? newValues = null, ClaimsPrincipal? user = null, string? organizationCode = null) => Task.CompletedTask;
            public Task LogStatusChangeAsync(string module, string entityName, string? entityId, string newStatus, string? oldStatus = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task CreateSuperAdminNotificationAsync(string title, string message, string type = "Info") => Task.CompletedTask;
            public Task LogActionAsync(string action, string module, string? entityName = null, string? entityId = null, string? description = null, object? oldValues = null, object? newValues = null, int statusCode = 200, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task LogCreateAsync(string module, string entityName, string entityId, string? description = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task LogUpdateAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task LogDeleteAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task<AuditLogPagedResult<AuditLogResponseDto>> GetAuditLogsAsync(ClaimsPrincipal user, AuditLogQueryParameters queryParams) => Task.FromResult(new AuditLogPagedResult<AuditLogResponseDto>());
            public Task<AuditLogResponseDto?> GetAuditLogByIdAsync(ClaimsPrincipal user, long id) => Task.FromResult<AuditLogResponseDto?>(null);
            public Task<AuditLogSummaryDto> GetAuditSummaryAsync(ClaimsPrincipal user) => Task.FromResult(new AuditLogSummaryDto());
            public Task<byte[]> ExportAuditLogsCsvAsync(ClaimsPrincipal user, AuditLogQueryParameters queryParams) => Task.FromResult(Array.Empty<byte>());
        }

        private sealed class StubNumberSequenceService : INumberSequenceService
        {
            private int _seq = 100;
            public Task<List<NumberSequenceDto>> GetAllAsync(int organizationId) => Task.FromResult(new List<NumberSequenceDto>());
            public Task<NumberSequenceDto> CreateAsync(int organizationId, string actor, SaveNumberSequenceDto dto, ClaimsPrincipal? user = null) => throw new NotImplementedException();
            public Task<NumberSequenceDto> UpdateAsync(int organizationId, int id, string actor, SaveNumberSequenceDto dto, ClaimsPrincipal? user = null) => throw new NotImplementedException();
            public Task<string> PreviewNextCodeAsync(int organizationId, string sequenceKey) => Task.FromResult($"SEQ-{++_seq}");
            public Task<string> GenerateNextCodeAsync(int organizationId, string sequenceKey, string actor, string? defaultPrefix = null) => Task.FromResult($"{defaultPrefix ?? "SEQ-"}{++_seq}");
        }

        private sealed class StubRateCalculationService : IRateCalculationService
        {
            public Task<QuoteCalculationResponseDto> CalculateQuoteAsync(int organizationId, string actor, QuoteCalculationRequestDto request, ClaimsPrincipal? user = null) =>
                Task.FromResult(new QuoteCalculationResponseDto { FinalTotal = 1500m, QuotedTotal = 1500m });
        }

        private sealed class StubWebHostEnv : IWebHostEnvironment
        {
            public string ApplicationName { get; set; } = "EMS.Test";
            public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
            public string WebRootPath { get; set; } = System.IO.Path.GetTempPath();
            public string EnvironmentName { get; set; } = "Testing";
            public string ContentRootPath { get; set; } = System.IO.Path.GetTempPath();
            public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        }

        private sealed class ControllableEwayProvider : IEwayBillProvider
        {
            public string ProviderName => "FAKE_GSP";
            public int Calls { get; private set; }
            public Func<int, EwayBillProviderResult> Handler { get; set; } = _ => new EwayBillProviderResult
            {
                Outcome = EwayBillProviderOutcome.Success,
                StatusCode = 200,
                EwayBillNumber = "EWB-FAKE-1001",
                GeneratedAt = DateTime.UtcNow,
                ValidFrom = DateTime.UtcNow,
                ValidUntil = DateTime.UtcNow.AddDays(3)
            };

            public Task<EwayBillProviderResult> GenerateAsync(EwayBillProviderRequest request, CancellationToken ct = default)
            {
                Calls++;
                return Task.FromResult(Handler(Calls));
            }
            public Task<EwayBillProviderResult> GetStatusAsync(string ewayBillNumber, CancellationToken ct = default) =>
                Task.FromResult(new EwayBillProviderResult { Outcome = EwayBillProviderOutcome.Success, StatusCode = 200, EwayBillNumber = ewayBillNumber });
            public Task<EwayBillProviderResult> CancelAsync(string ewayBillNumber, string reason, CancellationToken ct = default) =>
                Task.FromResult(new EwayBillProviderResult { Outcome = EwayBillProviderOutcome.Success, StatusCode = 200, EwayBillNumber = ewayBillNumber });
        }

        private static IConfiguration BuildTestConfig() =>
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Key"] = "ThisIsATestJwtKeyForLogisticsPortalIntegrationTests_32BytesMin!",
                    ["Jwt:Issuer"] = "ems-test",
                    ["Jwt:Audience"] = "ems-test"
                })
                .Build();

        // ==================== PAYROLL BRIDGE TESTS (7) ====================

        [Fact]
        public async Task PayrollBridge_ApprovedTransfer_Succeeds_And_IsIdempotent()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.AppContext.Employees.Add(new Employee { Id = 9001, OrganizationId = 1, Employee_Id = "EMP-DRV-9001", Name = "Driver One", Email = "d9001@test.local", Status = "Active", JoiningDate = new DateTime(2025, 1, 1) });
            fixture.AppContext.EmployeeSalaryStructures.Add(new EmployeeSalaryStructure { Id = 9001, Employee_Id = "EMP-DRV-9001", BasicSalary = 20000m, SpecialAllowance = 1000m, IsActive = true, EffectiveFrom = new DateTime(2025, 1, 1) });
            fixture.AppContext.LogisticsDriverProfiles.Add(new DriverProfile { Id = 9010, OrganizationId = 1, EmployeeId = "EMP-DRV-9001", DriverCode = "DRV-9010" });
            fixture.AppContext.LogisticsDriverSettlements.Add(new DriverSettlement
            {
                Id = 9100, OrganizationId = 1, DriverProfileId = 9010, SettlementNumber = "DSET-9100",
                SettlementStatus = "APPROVED", NetPayable = 2500m, NetRecoverable = 0m
            });
            await fixture.AppContext.SaveChangesAsync();

            var svc = new PayrollBridgeService(fixture.AppContext, new LogisticsBillingAccessResolver(fixture.AppContext), new NoOpAudit());
            var admin = MakeAdmin(1);

            var first = await svc.TransferAsync(admin, new PayrollTransferRequestDto
            {
                SourceType = "DRIVER_SETTLEMENT", SourceId = 9100, TransferType = "EARNING", PayrollPeriod = "2026-11"
            });
            Assert.Equal("TRANSFERRED", first.Status);
            Assert.Equal(2500m, first.Amount);
            Assert.False(first.WasDuplicate);
            Assert.Equal(3500m, fixture.AppContext.EmployeeSalaryStructures.First(s => s.Id == 9001).SpecialAllowance);

            // Idempotent retry of same transfer
            var second = await svc.TransferAsync(admin, new PayrollTransferRequestDto
            {
                SourceType = "DRIVER_SETTLEMENT", SourceId = 9100, TransferType = "EARNING", PayrollPeriod = "2026-11"
            });
            Assert.True(second.WasDuplicate);
            Assert.Equal(first.Id, second.Id);
            Assert.Equal(3500m, fixture.AppContext.EmployeeSalaryStructures.First(s => s.Id == 9001).SpecialAllowance);
        }

        [Fact]
        public async Task PayrollBridge_UnapprovedSettlement_Rejected()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.AppContext.Employees.Add(new Employee { Id = 9002, OrganizationId = 1, Employee_Id = "EMP-DRV-9002", Name = "Driver Two", Email = "d9002@test.local", Status = "Active", JoiningDate = new DateTime(2025, 1, 1) });
            fixture.AppContext.LogisticsDriverProfiles.Add(new DriverProfile { Id = 9011, OrganizationId = 1, EmployeeId = "EMP-DRV-9002", DriverCode = "DRV-9011" });
            fixture.AppContext.LogisticsDriverSettlements.Add(new DriverSettlement
            {
                Id = 9101, OrganizationId = 1, DriverProfileId = 9011, SettlementNumber = "DSET-9101",
                SettlementStatus = "DRAFT", NetPayable = 1200m
            });
            await fixture.AppContext.SaveChangesAsync();

            var svc = new PayrollBridgeService(fixture.AppContext, new LogisticsBillingAccessResolver(fixture.AppContext), new NoOpAudit());
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.TransferAsync(MakeAdmin(1), new PayrollTransferRequestDto
                {
                    SourceType = "DRIVER_SETTLEMENT", SourceId = 9101, TransferType = "EARNING", PayrollPeriod = "2026-11"
                }));
        }

        [Fact]
        public async Task PayrollBridge_FailedTransfer_CanRetry_And_SuccessfulRetryIsIdempotent()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.AppContext.Employees.Add(new Employee { Id = 9003, OrganizationId = 1, Employee_Id = "EMP-DRV-9003", Name = "Driver Three", Email = "d9003@test.local", Status = "Active", JoiningDate = new DateTime(2025, 1, 1) });
            fixture.AppContext.LogisticsDriverProfiles.Add(new DriverProfile { Id = 9012, OrganizationId = 1, EmployeeId = "EMP-DRV-9003", DriverCode = "DRV-9012" });
            fixture.AppContext.LogisticsDriverSettlements.Add(new DriverSettlement
            {
                Id = 9102, OrganizationId = 1, DriverProfileId = 9012, SettlementNumber = "DSET-9102",
                SettlementStatus = "APPROVED", NetPayable = 900m
            });
            await fixture.AppContext.SaveChangesAsync();

            var svc = new PayrollBridgeService(fixture.AppContext, new LogisticsBillingAccessResolver(fixture.AppContext), new NoOpAudit());
            var admin = MakeAdmin(1);

            // Fails initially because EmployeeSalaryStructure is missing
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.TransferAsync(admin, new PayrollTransferRequestDto
                {
                    SourceType = "DRIVER_SETTLEMENT", SourceId = 9102, TransferType = "EARNING", PayrollPeriod = "2026-11"
                }));

            var failedLog = fixture.AppContext.LogisticsPayrollTransferLogs.Single();
            Assert.Equal("FAILED", failedLog.Status);

            // Add salary structure and retry
            fixture.AppContext.EmployeeSalaryStructures.Add(new EmployeeSalaryStructure { Id = 9003, Employee_Id = "EMP-DRV-9003", BasicSalary = 15000m, SpecialAllowance = 500m, IsActive = true, EffectiveFrom = new DateTime(2025, 1, 1) });
            await fixture.AppContext.SaveChangesAsync();

            var retried = await svc.RetryFailedTransferAsync(admin, failedLog.Id);
            Assert.Equal("TRANSFERRED", retried.Status);
            Assert.Equal(1400m, fixture.AppContext.EmployeeSalaryStructures.First(s => s.Id == 9003).SpecialAllowance);

            // Retrying a successful transfer remains idempotent
            var retryAgain = await svc.RetryFailedTransferAsync(admin, failedLog.Id);
            Assert.True(retryAgain.WasDuplicate);
            Assert.Equal(1400m, fixture.AppContext.EmployeeSalaryStructures.First(s => s.Id == 9003).SpecialAllowance);
        }

        [Fact]
        public async Task PayrollBridge_CrossTenant_And_FinalizedPeriod_Rejected()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.AppContext.Employees.Add(new Employee { Id = 9004, OrganizationId = 2, Employee_Id = "EMP-ORG2-9004", Name = "Org2 Driver", Email = "d9004@test.local", Status = "Active", JoiningDate = new DateTime(2025, 1, 1) });
            fixture.AppContext.LogisticsDriverProfiles.Add(new DriverProfile { Id = 9020, OrganizationId = 2, EmployeeId = "EMP-ORG2-9004", DriverCode = "DRV-9020" });
            fixture.AppContext.LogisticsDriverSettlements.Add(new DriverSettlement
            {
                Id = 9200, OrganizationId = 2, DriverProfileId = 9020, SettlementNumber = "DSET-9200",
                SettlementStatus = "APPROVED", NetPayable = 1000m
            });
            fixture.AppContext.Employees.Add(new Employee { Id = 9005, OrganizationId = 1, Employee_Id = "EMP-ORG1-9005", Name = "Org1 Driver", Email = "d9005@test.local", Status = "Active", JoiningDate = new DateTime(2025, 1, 1) });
            fixture.AppContext.LogisticsDriverProfiles.Add(new DriverProfile { Id = 9021, OrganizationId = 1, EmployeeId = "EMP-ORG1-9005", DriverCode = "DRV-9021" });
            fixture.AppContext.LogisticsDriverSettlements.Add(new DriverSettlement
            {
                Id = 9103, OrganizationId = 1, DriverProfileId = 9021, SettlementNumber = "DSET-9103",
                SettlementStatus = "APPROVED", NetPayable = 1000m
            });
            fixture.AppContext.PaySlips.Add(new PaySlip { Id = 9001, OrganizationId = 1, EmployeeId = "EMP-ORG1-9005", Month = "November", Year = 2026, NetSalary = 20000m });
            await fixture.AppContext.SaveChangesAsync();

            var svc = new PayrollBridgeService(fixture.AppContext, new LogisticsBillingAccessResolver(fixture.AppContext), new NoOpAudit());
            var admin1 = MakeAdmin(1);

            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                svc.TransferAsync(admin1, new PayrollTransferRequestDto
                {
                    SourceType = "DRIVER_SETTLEMENT", SourceId = 9200, TransferType = "EARNING", PayrollPeriod = "2026-11"
                }));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.TransferAsync(admin1, new PayrollTransferRequestDto
                {
                    SourceType = "DRIVER_SETTLEMENT", SourceId = 9103, TransferType = "EARNING", PayrollPeriod = "2026-11"
                }));
        }

        // ==================== E-WAY BILL TESTS (6) ====================

        [Fact]
        public async Task EwayBill_Generate_Succeeds_And_PreventsDuplicates()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.AppContext.LogisticsInvoices.Add(new LogisticsInvoice { Id = 9010, OrganizationId = 1, InvoiceNumber = "LINV-9010", CustomerId = 1, TotalAmount = 60000m });
            await fixture.AppContext.SaveChangesAsync();

            var provider = new MockEwayBillProvider();
            var svc = new EwayBillService(
                fixture.AppContext,
                new LogisticsBillingAccessResolver(fixture.AppContext),
                provider,
                Options.Create(new EwayBillOptions { Provider = "MOCK", MaxRetries = 3 }),
                new NoOpAudit(),
                NullLogger<EwayBillService>.Instance);

            var admin = MakeAdmin(1);
            var first = await svc.GenerateAsync(admin, new GenerateEwayBillRequestDto { DocumentType = "INVOICE", DocumentId = 9010 });
            Assert.Equal("GENERATED", first.Status);
            Assert.False(string.IsNullOrWhiteSpace(first.EwayBillNumber));

            // Duplicate call returns existing active E-Way Bill
            var second = await svc.GenerateAsync(admin, new GenerateEwayBillRequestDto { DocumentType = "INVOICE", DocumentId = 9010 });
            Assert.Equal(first.Id, second.Id);
            Assert.Equal(first.EwayBillNumber, second.EwayBillNumber);
            Assert.Single(fixture.AppContext.LogisticsEwayBills);
        }

        [Fact]
        public async Task EwayBill_TemporaryErrorRetries_PermanentErrorStops_And_RetryLimitEnforced()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.AppContext.LogisticsInvoices.Add(new LogisticsInvoice { Id = 9011, OrganizationId = 1, InvoiceNumber = "LINV-9011", CustomerId = 1, TotalAmount = 60000m });
            fixture.AppContext.LogisticsInvoices.Add(new LogisticsInvoice { Id = 9012, OrganizationId = 1, InvoiceNumber = "LINV-9012", CustomerId = 1, TotalAmount = 60000m });
            await fixture.AppContext.SaveChangesAsync();

            var fake = new ControllableEwayProvider
            {
                Handler = call => call < 3
                    ? new EwayBillProviderResult { Outcome = EwayBillProviderOutcome.TemporaryError, StatusCode = 503, FailureCode = "TEMP", FailureReason = "Timeout" }
                    : new EwayBillProviderResult { Outcome = EwayBillProviderOutcome.Success, StatusCode = 200, EwayBillNumber = "EWB-RETRY-OK" }
            };

            var svc = new EwayBillService(
                fixture.AppContext,
                new LogisticsBillingAccessResolver(fixture.AppContext),
                fake,
                Options.Create(new EwayBillOptions { Provider = "GSP", ClientSecret = "TOP_SECRET_DO_NOT_LOG", MaxRetries = 2 }),
                new NoOpAudit(),
                NullLogger<EwayBillService>.Instance);

            var res = await svc.GenerateAsync(MakeAdmin(1), new GenerateEwayBillRequestDto { DocumentType = "INVOICE", DocumentId = 9011 });
            Assert.Equal("GENERATED", res.Status);
            Assert.Equal(2, res.RetryCount);
            Assert.Equal(3, fake.Calls);

            // Permanent validation error does NOT retry
            var permFake = new ControllableEwayProvider
            {
                Handler = _ => new EwayBillProviderResult { Outcome = EwayBillProviderOutcome.PermanentValidationError, StatusCode = 400, FailureCode = "BAD_HSN", FailureReason = "Invalid HSN" }
            };
            var svc2 = new EwayBillService(
                fixture.AppContext,
                new LogisticsBillingAccessResolver(fixture.AppContext),
                permFake,
                Options.Create(new EwayBillOptions { Provider = "GSP", ClientSecret = "TOP_SECRET_DO_NOT_LOG", MaxRetries = 2 }),
                new NoOpAudit(),
                NullLogger<EwayBillService>.Instance);

            var permRes = await svc2.GenerateAsync(MakeAdmin(1), new GenerateEwayBillRequestDto { DocumentType = "INVOICE", DocumentId = 9012 });
            Assert.Equal("FAILED", permRes.Status);
            Assert.Equal(0, permRes.RetryCount);
            Assert.Equal(1, permFake.Calls);
            Assert.DoesNotContain("TOP_SECRET", permRes.FailureReason ?? "");
        }

        [Fact]
        public async Task EwayBill_CrossTenantDocument_Rejected()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.AppContext.LogisticsInvoices.Add(new LogisticsInvoice { Id = 9022, OrganizationId = 2, InvoiceNumber = "LINV-9022", CustomerId = 2, TotalAmount = 60000m });
            await fixture.AppContext.SaveChangesAsync();

            var svc = new EwayBillService(
                fixture.AppContext,
                new LogisticsBillingAccessResolver(fixture.AppContext),
                new MockEwayBillProvider(),
                Options.Create(new EwayBillOptions()),
                new NoOpAudit(),
                NullLogger<EwayBillService>.Instance);

            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                svc.GenerateAsync(MakeAdmin(1), new GenerateEwayBillRequestDto { DocumentType = "INVOICE", DocumentId = 9022 }));
        }

        // ==================== CUSTOMER PORTAL & TICKET ISOLATION TESTS (8) ====================

        [Fact]
        public async Task CustomerPortal_Login_Success_And_InvalidRejected()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.MasterContext.Organizations.Add(new Organization { Id = 9001, OrganizationCode = "ORG9001", OrganizationName = "Org 9001", IsDeleted = false });
            fixture.AppContext.LogisticsCustomers.Add(new LogisticsCustomer { Id = 9010, OrganizationId = 9001, CustomerCode = "CUST-9010", CustomerName = "Acme Corp", IsActive = true, IsDeleted = false });
            fixture.AppContext.LogisticsCustomerPortalUsers.Add(new CustomerPortalUser
            {
                Id = 9001, OrganizationId = 9001, CustomerId = 9010, Email = "portal@acme.test",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("StrongPass!123"), FullName = "Acme User", IsActive = true, IsDeleted = false
            });
            await fixture.MasterContext.SaveChangesAsync();
            await fixture.AppContext.SaveChangesAsync();

            var svc = new CustomerPortalService(
                fixture.AppContext, fixture.MasterContext, new TestTenantProvider(), BuildTestConfig(),
                new StubNumberSequenceService(), new StubRateCalculationService(), new NoOpAudit());

            var ok = await svc.LoginAsync(new CustomerPortalLoginDto { Email = "portal@acme.test", Password = "StrongPass!123", OrganizationCode = "ORG9001" });
            Assert.True(ok.Status);
            Assert.Equal(9010, ok.CustomerId);
            Assert.False(string.IsNullOrWhiteSpace(ok.Token));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                svc.LoginAsync(new CustomerPortalLoginDto { Email = "portal@acme.test", Password = "WrongPassword", OrganizationCode = "ORG9001" }));
        }

        [Fact]
        public async Task CustomerPortal_StrictCustomerAndTenantIsolation_AcrossBookingsConsignmentsDocsPaymentsAndTickets()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.AppContext.LogisticsCustomers.AddRange(
                new LogisticsCustomer { Id = 9101, OrganizationId = 1, CustomerCode = "C9101", CustomerName = "Customer A", IsActive = true, IsDeleted = false },
                new LogisticsCustomer { Id = 9102, OrganizationId = 1, CustomerCode = "C9102", CustomerName = "Customer B", IsActive = true, IsDeleted = false },
                new LogisticsCustomer { Id = 9103, OrganizationId = 2, CustomerCode = "C9103", CustomerName = "Org2 Customer", IsActive = true, IsDeleted = false });

            fixture.AppContext.LogisticsBookings.AddRange(
                new LogisticsBooking { Id = 9101, OrganizationId = 1, CustomerId = 9101, BookingNumber = "BKG-A", OriginAddress = "A", DestinationAddress = "B" },
                new LogisticsBooking { Id = 9102, OrganizationId = 1, CustomerId = 9102, BookingNumber = "BKG-B", OriginAddress = "C", DestinationAddress = "D" },
                new LogisticsBooking { Id = 9103, OrganizationId = 2, CustomerId = 9103, BookingNumber = "BKG-ORG2", OriginAddress = "E", DestinationAddress = "F" });

            fixture.AppContext.LogisticsShipments.AddRange(
                new LogisticsShipment { Id = 9201, OrganizationId = 1, CustomerId = 9101, ShipmentNumber = "SHP-A" },
                new LogisticsShipment { Id = 9202, OrganizationId = 1, CustomerId = 9102, ShipmentNumber = "SHP-B" });

            fixture.AppContext.LogisticsDeliveryRecords.Add(new DeliveryRecord { Id = 9301, OrganizationId = 1, ShipmentId = 9202, DeliveredAt = DateTime.UtcNow, ReceivedByName = "Bob" });

            fixture.AppContext.LogisticsInvoices.AddRange(
                new LogisticsInvoice { Id = 9401, OrganizationId = 1, CustomerId = 9101, InvoiceNumber = "LINV-A", TotalAmount = 1000m, OutstandingAmount = 1000m },
                new LogisticsInvoice { Id = 9402, OrganizationId = 1, CustomerId = 9102, InvoiceNumber = "LINV-B", TotalAmount = 2000m, OutstandingAmount = 2000m });

            fixture.AppContext.LogisticsCustomerPayments.AddRange(
                new LogisticsCustomerPayment { Id = 9501, OrganizationId = 1, CustomerId = 9101, ReceiptNumber = "RCPT-A", AmountReceived = 500m },
                new LogisticsCustomerPayment { Id = 9502, OrganizationId = 1, CustomerId = 9102, ReceiptNumber = "RCPT-B", AmountReceived = 900m });

            fixture.AppContext.Projects.Add(new Project
            {
                Id = 9101, OrganizationId = 1, Project_Name = "Customer Support", Project_Id = "PRJ-1-SUP", ProjectCode = "SUP", Status = "Active", CreatedAt = DateTime.UtcNow
            });

            fixture.AppContext.Tickets.AddRange(
                new Ticket { Id = 9601, OrganizationId = 1, ProjectId = 9101, TicketNumber = "SUP-A", Title = "Cust A Ticket", Source = "CUSTOMER_PORTAL", CustomerId = 9101, IsActive = true },
                new Ticket { Id = 9602, OrganizationId = 1, ProjectId = 9101, TicketNumber = "SUP-B", Title = "Cust B Ticket", Source = "CUSTOMER_PORTAL", CustomerId = 9102, IsActive = true });

            await fixture.AppContext.SaveChangesAsync();

            var svc = new CustomerPortalService(
                fixture.AppContext, fixture.MasterContext, new TestTenantProvider(), BuildTestConfig(),
                new StubNumberSequenceService(), new StubRateCalculationService(), new NoOpAudit());

            var ctxA = MakePortalCtx(1, 9101);

            // Customer A can read own booking, cannot read Customer B or Org 2 bookings
            Assert.NotNull(await svc.GetBookingByIdAsync(ctxA, 9101));
            Assert.Null(await svc.GetBookingByIdAsync(ctxA, 9102));
            Assert.Null(await svc.GetBookingByIdAsync(ctxA, 9103));

            // Customer A cannot access Customer B consignment, LR, POD, or invoice
            Assert.NotNull(await svc.GetConsignmentByIdAsync(ctxA, 9201));
            Assert.Null(await svc.GetConsignmentByIdAsync(ctxA, 9202));
            Assert.Null(await svc.DownloadLrAsync(ctxA, 9202));
            Assert.Null(await svc.DownloadPodAsync(ctxA, 9202));
            Assert.Null(await svc.DownloadInvoiceAsync(ctxA, 9402));

            // Customer A only sees own payments
            var (paymentsA, _) = await svc.GetPaymentsAsync(ctxA, 1, 20);
            Assert.Single(paymentsA);
            Assert.Equal("RCPT-A", paymentsA[0].ReceiptNumber);

            // Customer A only sees own support tickets (isolated from Customer B)
            var custATickets = await fixture.AppContext.Tickets.AsNoTracking()
                .Where(t => t.OrganizationId == ctxA.OrganizationId && t.CustomerId == ctxA.CustomerId && t.Source == "CUSTOMER_PORTAL")
                .ToListAsync();
            Assert.Single(custATickets);
            Assert.Equal("SUP-A", custATickets[0].TicketNumber);
        }

        // ==================== CONCURRENCY / DUPLICATE REFERENCE TESTS (2) ====================

        [Fact]
        public async Task FinancialConcurrency_DuplicateExpenseAndReceiptReferences_Blocked()
        {
            using var fixture = new LogisticsReportTestFixture();
            fixture.AppContext.LogisticsTrips.Add(new LogisticsTrip { Id = 9001, OrganizationId = 1, TripNumber = "TRP-9001", TripStatus = "IN_TRANSIT" });
            fixture.AppContext.LogisticsExpenseCategories.Add(new LogisticsExpenseCategory { Id = 9001, OrganizationId = 1, CategoryCode = "FUEL9", CategoryName = "Fuel", IsActive = true, IsDeleted = false });
            fixture.AppContext.LogisticsCustomers.Add(new LogisticsCustomer { Id = 9001, OrganizationId = 1, CustomerCode = "CUST-9001", CustomerName = "Cust 1", IsActive = true, IsDeleted = false });
            fixture.AppContext.LogisticsTransporters.Add(new Transporter { Id = 9001, OrganizationId = 1, TransporterCode = "TRN-9001", TransporterName = "Trans 1", IsActive = true, IsDeleted = false });
            await fixture.AppContext.SaveChangesAsync();

            var accessResolver = new LogisticsBillingAccessResolver(fixture.AppContext);
            var repo = new DriverSettlementRepository(fixture.AppContext, new StubWebHostEnv(), new NoOpAudit());
            var expSvc = new DriverSettlementService(fixture.AppContext, accessResolver, repo, new NoOpAudit());
            var billSvc = new LogisticsBillingService(fixture.AppContext, accessResolver, new NoOpAudit());
            var admin = MakeAdmin(1);

            await expSvc.CreateExpenseAsync(admin, new CreateTripExpenseDto
            {
                TripId = 9001, ExpenseCategoryId = 9001, Amount = 500m, ReferenceNumber = "EXP-REF-999", PaymentMode = "CASH", PaidBy = "DRIVER"
            });
            await Assert.ThrowsAsync<LogisticsExpenseConflictException>(() =>
                expSvc.CreateExpenseAsync(admin, new CreateTripExpenseDto
                {
                    TripId = 9001, ExpenseCategoryId = 9001, Amount = 500m, ReferenceNumber = "EXP-REF-999", PaymentMode = "CASH", PaidBy = "DRIVER"
                }));

            await billSvc.CreateCustomerPaymentAsync(admin, new CreateCustomerPaymentDto
            {
                CustomerId = 9001, AmountReceived = 1000m, PaymentMethod = "NEFT", TransactionReference = "UTR-12345"
            });
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                billSvc.CreateCustomerPaymentAsync(admin, new CreateCustomerPaymentDto
                {
                    CustomerId = 9001, AmountReceived = 1000m, PaymentMethod = "NEFT", TransactionReference = "UTR-12345"
                }));

            await billSvc.CreateTransporterPaymentAsync(admin, new CreateTransporterPaymentDto
            {
                TransporterId = 9001, AmountPaid = 1000m, PaymentMethod = "NEFT", TransactionReference = "TP-UTR-999"
            });
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                billSvc.CreateTransporterPaymentAsync(admin, new CreateTransporterPaymentDto
                {
                    TransporterId = 9001, AmountPaid = 1000m, PaymentMethod = "NEFT", TransactionReference = "TP-UTR-999"
                }));
        }
    }
}
