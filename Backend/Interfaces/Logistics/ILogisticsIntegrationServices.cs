using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IPayrollBridgeService
    {
        Task<PayrollTransferPreviewDto> PreviewTransferAsync(ClaimsPrincipal user, PayrollTransferPreviewRequestDto request, CancellationToken ct = default);
        Task<PayrollTransferLogDto> TransferAsync(ClaimsPrincipal user, PayrollTransferRequestDto request, CancellationToken ct = default);
        Task<PayrollTransferLogDto> RetryFailedTransferAsync(ClaimsPrincipal user, int transferLogId, CancellationToken ct = default);
        Task<List<PayrollTransferLogDto>> GetTransferHistoryAsync(ClaimsPrincipal user, string? payrollPeriod = null, string? employeeId = null, CancellationToken ct = default);
    }

    public enum EwayBillProviderOutcome
    {
        Success,
        TemporaryError,
        PermanentValidationError,
        AuthOrConfigurationError,
        AlreadyGenerated
    }

    public class EwayBillProviderRequest
    {
        public string RequestReference { get; set; } = string.Empty;
        public int OrganizationId { get; set; }
        public string DocumentType { get; set; } = string.Empty;
        public int DocumentId { get; set; }
        public string DocumentNumber { get; set; } = string.Empty;
        public decimal DocumentAmount { get; set; }
        public string? VehicleNumber { get; set; }
        public decimal? DistanceKm { get; set; }
    }

    public class EwayBillProviderResult
    {
        public EwayBillProviderOutcome Outcome { get; set; }
        public int StatusCode { get; set; }
        public string? EwayBillNumber { get; set; }
        public DateTime? GeneratedAt { get; set; }
        public DateTime? ValidFrom { get; set; }
        public DateTime? ValidUntil { get; set; }
        public string? FailureCode { get; set; }
        public string? FailureReason { get; set; }
        public string? SanitizedResponseSummary { get; set; }
    }

    public interface IEwayBillProvider
    {
        string ProviderName { get; }
        Task<EwayBillProviderResult> GenerateAsync(EwayBillProviderRequest request, CancellationToken ct = default);
        Task<EwayBillProviderResult> GetStatusAsync(string ewayBillNumber, CancellationToken ct = default);
        Task<EwayBillProviderResult> CancelAsync(string ewayBillNumber, string reason, CancellationToken ct = default);
    }

    public interface IEwayBillService
    {
        Task<EwayBillRecordDto> GenerateAsync(ClaimsPrincipal user, GenerateEwayBillRequestDto request, CancellationToken ct = default);
        Task<EwayBillRecordDto> RetryAsync(ClaimsPrincipal user, int ewayBillId, CancellationToken ct = default);
        Task<EwayBillRecordDto> RefreshStatusAsync(ClaimsPrincipal user, int ewayBillId, CancellationToken ct = default);
        Task<EwayBillRecordDto> CancelAsync(ClaimsPrincipal user, int ewayBillId, CancelEwayBillRequestDto request, CancellationToken ct = default);
        Task<List<EwayBillRecordDto>> GetListAsync(ClaimsPrincipal user, string? documentType = null, int? documentId = null, CancellationToken ct = default);
    }
}
