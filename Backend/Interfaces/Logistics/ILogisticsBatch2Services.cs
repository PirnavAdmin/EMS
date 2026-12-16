using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IBookingService
    {
        Task<LogisticsPagedResult<Booking>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, string? status = null, CancellationToken cancellationToken = default);
        Task<Booking?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<Booking> CreateAsync(CreateBookingDto dto, CancellationToken cancellationToken = default);
        Task<Booking?> UpdateAsync(int id, UpdateBookingDto dto, CancellationToken cancellationToken = default);
        Task<bool> CancelAsync(int id, CancellationToken cancellationToken = default);
    }

    public interface IBulkBookingImportService
    {
        Task<BulkImportBatch> ImportFileAsync(string clientBatchId, IFormFile file, CancellationToken cancellationToken = default);
        Task<BulkImportBatch> ImportRowsAsync(BulkImportJsonRequestDto request, CancellationToken cancellationToken = default);
        Task<BulkImportBatch?> GetBatchByIdAsync(int batchId, CancellationToken cancellationToken = default);
        Task<LogisticsPagedResult<BulkImportBatch>> GetBatchesAsync(int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    }

    public interface IConsignmentService
    {
        Task<LogisticsPagedResult<Consignment>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, string? status = null, CancellationToken cancellationToken = default);
        Task<Consignment?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<Consignment> CreateFromBookingAsync(CreateConsignmentDto dto, CancellationToken cancellationToken = default);
        Task<LrPdfResultDto> GenerateLrPdfAsync(int consignmentId, CancellationToken cancellationToken = default);
    }

    public interface ITripStatusWorkflow
    {
        bool CanTransition(string currentStatus, string targetStatus);
        Task<Trip> TransitionAsync(
            int organizationId,
            Trip trip,
            string targetStatus,
            string? actorIdentifier,
            string? actorRole,
            string? reason = null,
            int? expectedRowVersion = null,
            CancellationToken cancellationToken = default);
    }

    public interface ITripService
    {
        Task<LogisticsPagedResult<Trip>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, string? status = null, CancellationToken cancellationToken = default);
        Task<Trip?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<Trip> CreateAsync(CreateTripDto dto, CancellationToken cancellationToken = default);
        Task<Trip> AssignResourcesAsync(int tripId, AssignTripResourcesDto dto, CancellationToken cancellationToken = default);
        Task<Trip> AssignConsignmentsAsync(int tripId, AssignTripConsignmentsDto dto, CancellationToken cancellationToken = default);
        Task<Trip> CancelAsync(int tripId, CancelTripDto dto, CancellationToken cancellationToken = default);
    }

    public interface IDriverMobileService
    {
        Task<LogisticsPagedResult<Trip>> GetMyTripsAsync(int page = 1, int pageSize = 20, string? status = null, CancellationToken cancellationToken = default);
        Task<Trip?> GetMyTripByIdAsync(int tripId, CancellationToken cancellationToken = default);
        Task<PreTripInspection> SubmitPreTripInspectionAsync(int tripId, SubmitPreTripInspectionDto dto, CancellationToken cancellationToken = default);
        Task<Trip> StartTripAsync(int tripId, CancellationToken cancellationToken = default);
        Task<TripStop> MarkStopArrivedAsync(int tripId, int stopId, StopArrivalDto? dto = null, CancellationToken cancellationToken = default);
        Task<TripStop> ConfirmStopPickupAsync(int tripId, int stopId, ConfirmStopPickupDto? dto = null, CancellationToken cancellationToken = default);
    }
}
