using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class LogisticsSettingsDto
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public bool BlockDispatchOnExpiredVehicleDoc { get; set; } = true;
        public bool BlockDispatchOnExpiredLicense { get; set; } = true;
        public bool BlockDispatchOnExpiredDriverLicence
        {
            get => BlockDispatchOnExpiredLicense;
            set => BlockDispatchOnExpiredLicense = value;
        }
        public bool BlockDispatchOnFailedInspection { get; set; } = true;
        public bool RequireActiveDutyLog { get; set; } = false;
        public bool RequirePreDispatchInspection { get; set; } = true;
        public bool AllowRateOverride { get; set; } = true;
        public int DocumentExpiryAlertDays { get; set; } = 30;
        public int LicenseExpiryAlertDays { get; set; } = 30;
        public int MaintenanceAlertDays { get; set; } = 15;
        public int ExpiryAlertDays1
        {
            get => DocumentExpiryAlertDays;
            set => DocumentExpiryAlertDays = value;
        }
        public int ExpiryAlertDays2
        {
            get => MaintenanceAlertDays;
            set => MaintenanceAlertDays = value;
        }
        public int ExpiryAlertDays3 { get; set; } = 7;
        public string DefaultCurrency { get; set; } = "INR";
        public string DefaultDistanceUnit { get; set; } = "KM";
        public string DefaultWeightUnit { get; set; } = "KG";
        public decimal DefaultGeofenceRadiusMeters { get; set; } = 250m;
        public DateTime UpdatedAt { get; set; }
    }

    public class UpdateLogisticsSettingsDto
    {
        public bool BlockDispatchOnExpiredVehicleDoc { get; set; } = true;
        public bool BlockDispatchOnExpiredLicense { get; set; } = true;
        public bool? BlockDispatchOnExpiredDriverLicence { get; set; }
        public bool BlockDispatchOnFailedInspection { get; set; } = true;
        public bool RequireActiveDutyLog { get; set; } = false;
        public bool RequirePreDispatchInspection { get; set; } = true;
        public bool AllowRateOverride { get; set; } = true;

        [Range(1, 365)]
        public int DocumentExpiryAlertDays { get; set; } = 30;

        [Range(1, 365)]
        public int LicenseExpiryAlertDays { get; set; } = 30;

        [Range(1, 365)]
        public int MaintenanceAlertDays { get; set; } = 15;

        public int? ExpiryAlertDays1 { get; set; }
        public int? ExpiryAlertDays2 { get; set; }

        [Required, MaxLength(16)]
        public string DefaultCurrency { get; set; } = "INR";

        [Required, MaxLength(16)]
        public string DefaultDistanceUnit { get; set; } = "KM";

        [Required, MaxLength(16)]
        public string DefaultWeightUnit { get; set; } = "KG";

        [Range(10, 100000)]
        public decimal DefaultGeofenceRadiusMeters { get; set; } = 250m;
    }

    public class NumberSequenceDto
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public string SequenceKey { get; set; } = string.Empty;
        public string Prefix { get; set; } = string.Empty;
        public string DateFormat { get; set; } = "NONE";
        public int PaddingLength { get; set; }
        public long CurrentNumber { get; set; }
        public string ResetPeriod { get; set; } = "NEVER";
        public string? LastResetPeriodKey { get; set; }
        public bool IsActive { get; set; }
        public string PreviewCode { get; set; } = string.Empty;
    }

    public class SaveNumberSequenceDto
    {
        [Required, MaxLength(64)]
        public string SequenceKey { get; set; } = string.Empty;

        [Required, MaxLength(32)]
        public string Prefix { get; set; } = string.Empty;

        [Required, MaxLength(16)]
        public string DateFormat { get; set; } = "NONE";

        [Range(1, 12)]
        public int PaddingLength { get; set; } = 4;

        [Range(0, long.MaxValue)]
        public long CurrentNumber { get; set; } = 0;

        [Required, MaxLength(16)]
        public string ResetPeriod { get; set; } = "NEVER";

        public bool IsActive { get; set; } = true;
    }
}
