using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class TripStatusWorkflow : ITripStatusWorkflow
    {
        public static class Statuses
        {
            public const string Planned = "Planned";
            public const string Assigned = "Assigned";
            public const string InspectionPending = "InspectionPending";
            public const string InTransit = "InTransit";
            public const string Completed = "Completed";
            public const string Cancelled = "Cancelled";
        }

        private static readonly Dictionary<string, string[]> AllowedTransitions = new(StringComparer.OrdinalIgnoreCase)
        {
            [Statuses.Planned] = new[] { Statuses.Assigned, Statuses.Cancelled },
            [Statuses.Assigned] = new[] { Statuses.InspectionPending, Statuses.Cancelled },
            [Statuses.InspectionPending] = new[] { Statuses.InTransit, Statuses.Cancelled },
            [Statuses.InTransit] = new[] { Statuses.Completed, Statuses.Cancelled },
            [Statuses.Completed] = Array.Empty<string>(),
            [Statuses.Cancelled] = Array.Empty<string>()
        };

        private readonly LogisticsOpsDbContext _logisticsDb;

        public TripStatusWorkflow(LogisticsOpsDbContext logisticsDb)
        {
            _logisticsDb = logisticsDb;
        }

        public bool CanTransition(string currentStatus, string targetStatus)
        {
            if (string.IsNullOrWhiteSpace(currentStatus) || string.IsNullOrWhiteSpace(targetStatus))
            {
                return false;
            }

            if (!AllowedTransitions.TryGetValue(currentStatus.Trim(), out var allowed))
            {
                return false;
            }

            return allowed.Any(s => string.Equals(s, targetStatus.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public async Task<Trip> TransitionAsync(
            int organizationId,
            Trip trip,
            string targetStatus,
            string? actorIdentifier,
            string? actorRole,
            string? reason = null,
            int? expectedRowVersion = null,
            CancellationToken cancellationToken = default)
        {
            if (trip.OrganizationId != organizationId)
            {
                throw new UnauthorizedAccessException("Trip does not belong to the current organization.");
            }

            if (expectedRowVersion.HasValue && trip.RowVersion != expectedRowVersion.Value)
            {
                throw new InvalidOperationException("Concurrent trip modification detected. Refresh and retry.");
            }

            if (!CanTransition(trip.Status, targetStatus))
            {
                throw new InvalidOperationException($"Invalid trip status transition from '{trip.Status}' to '{targetStatus}'.");
            }

            var normalizedTarget = AllowedTransitions.Keys
                .First(k => string.Equals(k, targetStatus.Trim(), StringComparison.OrdinalIgnoreCase));

            if (normalizedTarget == Statuses.Assigned && (!trip.VehicleId.HasValue || !trip.DriverProfileId.HasValue))
            {
                throw new InvalidOperationException("Cannot transition trip to Assigned without both VehicleId and DriverProfileId.");
            }

            if (normalizedTarget == Statuses.InTransit)
            {
                if (!trip.VehicleId.HasValue || !trip.DriverProfileId.HasValue)
                {
                    throw new InvalidOperationException("Trip must have an assigned vehicle and driver before starting.");
                }

                // Latest pre-trip inspection must be Passed for the currently assigned driver and vehicle
                var latestInspection = await _logisticsDb.PreTripInspections
                    .AsNoTracking()
                    .Where(i =>
                        i.OrganizationId == organizationId &&
                        i.TripId == trip.Id &&
                        i.DriverProfileId == trip.DriverProfileId.Value &&
                        i.VehicleId == trip.VehicleId.Value)
                    .OrderByDescending(i => i.InspectedAtUtc)
                    .ThenByDescending(i => i.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                if (latestInspection == null || !string.Equals(latestInspection.Outcome, "Passed", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("A passed pre-trip inspection is required before starting the trip.");
                }
            }

            var previousStatus = trip.Status;
            trip.Status = normalizedTarget;
            trip.RowVersion += 1;
            trip.UpdatedAtUtc = DateTime.UtcNow;
            trip.UpdatedBy = actorIdentifier;

            if (normalizedTarget == Statuses.InTransit)
            {
                trip.ActualStartUtc = DateTime.UtcNow;
            }
            else if (normalizedTarget == Statuses.Completed)
            {
                trip.CompletedAtUtc = DateTime.UtcNow;
            }
            else if (normalizedTarget == Statuses.Cancelled)
            {
                trip.CancelledAtUtc = DateTime.UtcNow;
                trip.CancellationReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            }

            _logisticsDb.TripStatusHistories.Add(new TripStatusHistory
            {
                OrganizationId = organizationId,
                TripId = trip.Id,
                FromStatus = previousStatus,
                ToStatus = normalizedTarget,
                ChangedAtUtc = DateTime.UtcNow,
                ChangedBy = actorIdentifier,
                ActorRole = actorRole,
                Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
            });

            return trip;
        }
    }
}
