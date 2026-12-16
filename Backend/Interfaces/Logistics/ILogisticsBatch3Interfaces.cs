using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface ILiveTrackingService
    {
        Task<TripGpsPoint> IngestDriverGpsPointAsync(int tripId, GpsPointInputDto dto, CancellationToken cancellationToken = default);
        Task<BatchGpsIngestionResultDto> IngestDriverGpsBatchAsync(int tripId, BatchGpsIngestionDto dto, CancellationToken cancellationToken = default);
        Task<TripLiveTrackingDto?> GetTripLiveTrackingAsync(int tripId, int staleThresholdMinutes = 15, CancellationToken cancellationToken = default);
        Task<List<TripGpsPoint>> GetTripGpsTrailAsync(int tripId, int limit = 200, CancellationToken cancellationToken = default);
        Task<List<GeofenceEvent>> GetTripGeofenceEventsAsync(int tripId, CancellationToken cancellationToken = default);
        Task<Geofence> CreateGeofenceAsync(CreateGeofenceDto dto, CancellationToken cancellationToken = default);
        Task<List<Geofence>> GetGeofencesAsync(CancellationToken cancellationToken = default);
        Task<int> DetectAndMarkStaleTripsForOrganizationAsync(int organizationId, int staleThresholdMinutes = 15, CancellationToken cancellationToken = default);
    }

    public interface IPodMediaStorage
    {
        Task<(string StorageKey, string Sha256Hash, long FileSizeBytes, string ContentType)> SaveMediaAsync(
            int organizationId,
            int podId,
            IFormFile file,
            CancellationToken cancellationToken = default);

        Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);
        Task DeleteIfExistsAsync(string storageKey, CancellationToken cancellationToken = default);
    }

    public interface IPodAndSyncService
    {
        Task<PodOtpIssueResultDto> IssuePodOtpAsync(int tripId, IssuePodOtpDto dto, CancellationToken cancellationToken = default);
        Task<PodOtpVerifyResultDto> VerifyPodOtpAsync(int tripId, VerifyPodOtpDto dto, CancellationToken cancellationToken = default);
        Task<ProofOfDelivery> SubmitDriverPodAsync(int tripId, SubmitPodDto dto, CancellationToken cancellationToken = default);
        Task<ProofOfDelivery?> GetPodByIdAsync(int podId, CancellationToken cancellationToken = default);
        Task<PodMediaResponseDto> UploadPodMediaAsync(int podId, string mediaType, IFormFile file, CancellationToken cancellationToken = default);
        Task<(PodMedia Media, Stream Content)?> DownloadPodMediaAsync(int podId, int mediaId, CancellationToken cancellationToken = default);
        Task<DeliveryException> CreateDeliveryExceptionAsync(CreateDeliveryExceptionDto dto, ClaimsPrincipal? actorPrincipal = null, CancellationToken cancellationToken = default);
        Task<List<DeliveryException>> GetDeliveryExceptionsAsync(int? tripId = null, int? consignmentId = null, CancellationToken cancellationToken = default);
        Task<DeliveryException> RetryExceptionTicketAsync(int exceptionId, ClaimsPrincipal? actorPrincipal = null, CancellationToken cancellationToken = default);
        Task<OfflineSyncBatchResultDto> SyncDriverOfflineBatchAsync(OfflineSyncBatchDto dto, CancellationToken cancellationToken = default);
    }

    public interface ILogisticsTicketAdapter
    {
        Task<LogisticsTicketCreateResult> CreateTicketForExceptionAsync(
            LogisticsTicketCreateRequest request,
            ClaimsPrincipal? actorPrincipal,
            CancellationToken cancellationToken = default);
    }
}
