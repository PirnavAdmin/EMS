using System;
using System.Collections.Generic;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public sealed class DriverActivityRowDto
    {
        public int Id { get; set; }
        public int TripId { get; set; }
        public string TripNumber { get; set; } = string.Empty;
        public int? DriverId { get; set; }
        public int? DriverProfileId { get; set; }
        public string? DriverCode { get; set; }
        public string? EmployeeId { get; set; }
        public string? DriverName { get; set; }
        public int? VehicleId { get; set; }
        public string? VehiclePlate { get; set; }
        public int? RouteId { get; set; }
        public string? RouteName { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime? CheckInTime { get; set; }
        public string? InspectionResult { get; set; }
        public string? DutyStatus { get; set; }
        public string? ShiftType { get; set; }
        public DateTime? PlannedStartUtc { get; set; }
        public DateTime? ActualStartUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public DateTime? UpdatedAtUtc { get; set; }
    }

    public sealed class DriverRosterOptionDto
    {
        public int Id { get; set; }
        public int DriverId { get; set; }
        public string DriverCode { get; set; } = string.Empty;
        public string? EmployeeId { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public string AvailabilityStatus { get; set; } = string.Empty;
        public bool IsDispatchEligible { get; set; }
        public int? VehicleId { get; set; }
        public string? VehiclePlate { get; set; }
    }

    public sealed class DriverActivityResponseDto
    {
        public List<DriverActivityRowDto> Activity { get; set; } = new();
        public List<DriverRosterOptionDto> Drivers { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public sealed class DriverPodSummaryDto
    {
        public int Id { get; set; }
        public int TripId { get; set; }
        public string? TripNumber { get; set; }
        public int ConsignmentId { get; set; }
        public int? TripStopId { get; set; }
        public int? RecordedByDriverProfileId { get; set; }
        public string? DriverName { get; set; }
        public string ClientOperationId { get; set; } = string.Empty;
        public string DeliveryOutcome { get; set; } = string.Empty;
        public string RecipientName { get; set; } = string.Empty;
        public string? RecipientPhone { get; set; }
        public string? Remarks { get; set; }
        public bool OtpVerified { get; set; }
        public bool SignatureCaptured { get; set; }
        public DateTime DeliveredAtUtc { get; set; }
        public int ItemCount { get; set; }
        public int MediaCount { get; set; }
    }

    public sealed class OfflineQueueItemDto
    {
        public int Id { get; set; }
        public int DriverProfileId { get; set; }
        public string? DriverName { get; set; }
        public string? DriverCode { get; set; }
        public string ClientOperationId { get; set; } = string.Empty;
        public string OperationType { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public int? ResultEntityId { get; set; }
        public string? ResultMessage { get; set; }
        public DateTime ProcessedAtUtc { get; set; }
    }
}

