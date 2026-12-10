using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class DispatchEligibilityService : IDispatchEligibilityService
    {
        private readonly AppDbContext _context;

        public DispatchEligibilityService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<DispatchEligibilityResponseDto> CheckEligibilityAsync(
            int organizationId,
            int? vehicleId,
            int? driverProfileId,
            int? materialCategoryId = null,
            string? requiredLicenceClass = null)
        {
            var result = new DispatchEligibilityResponseDto();

            if (!vehicleId.HasValue && !driverProfileId.HasValue)
            {
                result.BlockReasons.Add("At least a vehicleId or driverProfileId must be specified.");
                result.IsEligible = false;
                return result;
            }

            var settings = await _context.LogisticsSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.OrganizationId == organizationId);

            bool blockExpiredVehicleDoc = settings?.BlockDispatchOnExpiredVehicleDoc ?? true;
            bool blockExpiredLicense = settings?.BlockDispatchOnExpiredLicense ?? true;
            bool blockFailedInspection = settings?.BlockDispatchOnFailedInspection ?? true;
            bool requireActiveDutyLog = settings?.RequireActiveDutyLog ?? false;

            var today = DateTime.UtcNow.Date;
            string? effectiveRequiredClass = string.IsNullOrWhiteSpace(requiredLicenceClass)
                ? null
                : requiredLicenceClass.Trim().ToUpperInvariant();
            bool requiresHazmat = false;

            if (materialCategoryId.HasValue)
            {
                var mat = await _context.LogisticsMaterialCategories
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.Id == materialCategoryId.Value && !m.IsDeleted);
                if (mat != null)
                {
                    if (mat.IsHazardous) requiresHazmat = true;
                    if (string.IsNullOrWhiteSpace(effectiveRequiredClass) && !string.IsNullOrWhiteSpace(mat.RequiresSpecialLicenseClass))
                    {
                        effectiveRequiredClass = mat.RequiresSpecialLicenseClass.Trim().ToUpperInvariant();
                    }
                }
            }

            if (vehicleId.HasValue)
            {
                var vehicle = await _context.LogisticsVehicles
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == vehicleId.Value && !v.IsDeleted);

                if (vehicle == null)
                {
                    result.BlockReasons.Add($"Vehicle #{vehicleId.Value} was not found in your organization.");
                }
                else
                {
                    string? vtSpecialClass = null;
                    if (vehicle.VehicleTypeId.HasValue)
                    {
                        vtSpecialClass = await _context.LogisticsVehicleTypes
                            .AsNoTracking()
                            .Where(vt => vt.OrganizationId == organizationId && vt.Id == vehicle.VehicleTypeId.Value && !vt.IsDeleted)
                            .Select(vt => vt.RequiresSpecialLicenseClass)
                            .FirstOrDefaultAsync();

                        if (string.IsNullOrWhiteSpace(effectiveRequiredClass) && !string.IsNullOrWhiteSpace(vtSpecialClass))
                        {
                            effectiveRequiredClass = vtSpecialClass.Trim().ToUpperInvariant();
                        }
                    }

                    result.VehicleSummary = new EligibilityVehicleSummaryDto
                    {
                        Id = vehicle.Id,
                        VehicleCode = vehicle.VehicleCode,
                        RegistrationNumber = vehicle.RegistrationNumber,
                        CurrentStatus = vehicle.CurrentStatus,
                        RequiresSpecialLicenseClass = vtSpecialClass,
                        OdometerKm = vehicle.OdometerKm
                    };

                    if (!vehicle.IsActive)
                    {
                        result.BlockReasons.Add($"Vehicle {vehicle.RegistrationNumber} is inactive.");
                    }

                    if (!string.Equals(vehicle.CurrentStatus, "AVAILABLE", StringComparison.OrdinalIgnoreCase))
                    {
                        result.BlockReasons.Add($"Vehicle {vehicle.RegistrationNumber} status is '{vehicle.CurrentStatus}' (must be AVAILABLE).");
                    }

                    var docs = await _context.LogisticsVehicleDocuments
                        .AsNoTracking()
                        .Where(d => d.OrganizationId == organizationId && d.VehicleId == vehicle.Id && !d.IsDeleted)
                        .ToListAsync();

                    var expiredMandatory = docs
                        .Where(d => d.IsMandatory && d.ExpiryDate.HasValue && d.ExpiryDate.Value.Date < today)
                        .ToList();

                    if (expiredMandatory.Any())
                    {
                        var names = string.Join(", ", expiredMandatory.Select(d => d.DocumentType));
                        var msg = $"Vehicle {vehicle.RegistrationNumber} has expired mandatory document(s): {names}.";
                        if (blockExpiredVehicleDoc) result.BlockReasons.Add(msg);
                        else result.Warnings.Add(msg);
                    }

                    var unverifiedMandatory = docs
                        .Where(d => d.IsMandatory && !string.Equals(d.VerificationStatus, "VERIFIED", StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    if (unverifiedMandatory.Any())
                    {
                        result.Warnings.Add($"Mandatory vehicle document(s) pending/rejected verification: {string.Join(", ", unverifiedMandatory.Select(d => d.DocumentType))}.");
                    }

                    var blockingInspections = await _context.LogisticsVehicleInspections
                        .AsNoTracking()
                        .Where(i => i.OrganizationId == organizationId && !i.IsDeleted && i.VehicleId == vehicle.Id && i.BlocksDispatch && !i.BlockCleared)
                        .ToListAsync();

                    if (blockingInspections.Any())
                    {
                        var codes = string.Join(", ", blockingInspections.Select(i => i.InspectionCode));
                        var msg = $"Vehicle {vehicle.RegistrationNumber} has unresolved blocking inspection(s): {codes}.";
                        if (blockFailedInspection) result.BlockReasons.Add(msg);
                        else result.Warnings.Add(msg);
                    }
                }
            }

            if (driverProfileId.HasValue)
            {
                var driver = await _context.LogisticsDriverProfiles
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == driverProfileId.Value && !d.IsDeleted);

                if (driver == null)
                {
                    result.BlockReasons.Add($"Driver profile #{driverProfileId.Value} was not found in your organization.");
                }
                else
                {
                    var emp = await _context.Employees
                        .AsNoTracking()
                        .FirstOrDefaultAsync(e => e.OrganizationId == organizationId && e.Employee_Id == driver.EmployeeId);

                    var hasOpenDuty = await _context.LogisticsDriverDutyLogs
                        .AsNoTracking()
                        .AnyAsync(dl => dl.OrganizationId == organizationId && dl.DriverProfileId == driver.Id && dl.Status == "OPEN");

                    var driverName = emp?.Name ?? driver.DriverCode;
                    result.DriverSummary = new EligibilityDriverSummaryDto
                    {
                        Id = driver.Id,
                        EmployeeId = driver.EmployeeId,
                        DriverCode = driver.DriverCode,
                        DriverName = driverName,
                        AvailabilityStatus = driver.AvailabilityStatus,
                        IsHazmatCertified = driver.IsHazmatCertified,
                        HasOpenDutyLog = hasOpenDuty
                    };

                    if (emp == null)
                    {
                        result.BlockReasons.Add($"Linked employee record '{driver.EmployeeId}' not found.");
                    }
                    else if (!string.Equals(emp.Status, "Active", StringComparison.OrdinalIgnoreCase))
                    {
                        result.BlockReasons.Add($"Driver employee '{emp.Name}' is '{emp.Status}' (must be Active).");
                    }

                    if (!driver.IsActive)
                    {
                        result.BlockReasons.Add($"Driver profile {driver.DriverCode} is inactive.");
                    }

                    var driverAvailableForDispatch =
                        string.Equals(driver.AvailabilityStatus, "AVAILABLE", StringComparison.OrdinalIgnoreCase) ||
                        (requireActiveDutyLog && hasOpenDuty && string.Equals(driver.AvailabilityStatus, "ON_DUTY", StringComparison.OrdinalIgnoreCase));

                    if (!driverAvailableForDispatch)
                    {
                        result.BlockReasons.Add($"Driver {driverName} availability status is '{driver.AvailabilityStatus}'.");
                    }

                    var hasApprovedLeave = await _context.EmployeeLeaves
                        .AsNoTracking()
                        .AnyAsync(l => l.OrganizationId == organizationId
                                       && l.EmployeeId == driver.EmployeeId
                                       && l.FromDate.Date <= today
                                       && l.ToDate.Date >= today
                                       && (l.Status == "Approved" || l.HRStatus == "Approved"));

                    if (hasApprovedLeave)
                    {
                        result.BlockReasons.Add($"Driver {driverName} has approved leave overlapping today ({today:yyyy-MM-dd}).");
                    }

                    var licences = await _context.LogisticsDriverLicences
                        .AsNoTracking()
                        .Where(l => l.OrganizationId == organizationId && l.DriverProfileId == driver.Id && !l.IsDeleted)
                        .ToListAsync();

                    var validVerifiedLicences = licences
                        .Where(l => string.Equals(l.VerificationStatus, "VERIFIED", StringComparison.OrdinalIgnoreCase)
                                    && l.ExpiryDate.Date >= today)
                        .ToList();

                    if (!validVerifiedLicences.Any())
                    {
                        var msg = $"Driver {driverName} does not have an active, verified, non-expired driving licence.";
                        if (blockExpiredLicense) result.BlockReasons.Add(msg);
                        else result.Warnings.Add(msg);
                    }
                    else if (!string.IsNullOrWhiteSpace(effectiveRequiredClass) &&
                             !validVerifiedLicences.Any(l => string.Equals(l.LicenceClass, effectiveRequiredClass, StringComparison.OrdinalIgnoreCase)))
                    {
                        result.BlockReasons.Add($"Driver {driverName} lacks required verified licence class '{effectiveRequiredClass}'.");
                    }

                    if (requiresHazmat)
                    {
                        var hasValidHazmatEndorsement = validVerifiedLicences
                            .Any(l => l.HazmatEndorsementExpiry.HasValue && l.HazmatEndorsementExpiry.Value.Date >= today);

                        if (!driver.IsHazmatCertified && !hasValidHazmatEndorsement)
                        {
                            result.BlockReasons.Add("Selected hazardous cargo requires Hazmat certification or non-expired Hazmat endorsement.");
                        }
                    }

                    if (requireActiveDutyLog && !hasOpenDuty)
                    {
                        result.BlockReasons.Add($"Driver {driverName} does not have an active/OPEN duty log as required by Logistics Settings.");
                    }
                }
            }

            result.IsEligible = result.BlockReasons.Count == 0;
            return result;
        }
    }
}
