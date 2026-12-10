using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_settings")]
    public class LogisticsSettings : LogisticsBaseEntity
    {
        public bool BlockDispatchOnExpiredVehicleDoc { get; set; } = true;
        public bool BlockDispatchOnExpiredLicense { get; set; } = true;
        public bool BlockDispatchOnFailedInspection { get; set; } = true;
        public bool RequireActiveDutyLog { get; set; } = false;
        public bool RequirePreDispatchInspection { get; set; } = true;
        public bool AllowRateOverride { get; set; } = true;

        public int DocumentExpiryAlertDays { get; set; } = 30;
        public int LicenseExpiryAlertDays { get; set; } = 30;
        public int MaintenanceAlertDays { get; set; } = 15;

        [MaxLength(16)]
        public string DefaultCurrency { get; set; } = "INR";

        [MaxLength(16)]
        public string DefaultDistanceUnit { get; set; } = "KM";

        [MaxLength(16)]
        public string DefaultWeightUnit { get; set; } = "KG";

        public decimal DefaultGeofenceRadiusMeters { get; set; } = 250m;
    }

    [Table("logistics_number_sequences")]
    public class NumberSequence : LogisticsBaseEntity
    {
        [Required]
        [MaxLength(64)]
        public string SequenceKey { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string Prefix { get; set; } = string.Empty;

        [Required]
        [MaxLength(16)]
        public string DateFormat { get; set; } = "NONE"; // NONE, YYYYMM, YYYYMMDD

        public int PaddingLength { get; set; } = 4;

        public long CurrentNumber { get; set; } = 0;

        [Required]
        [MaxLength(16)]
        public string ResetPeriod { get; set; } = "NEVER"; // NEVER, MONTHLY, YEARLY

        [MaxLength(32)]
        public string? LastResetPeriodKey { get; set; }

        public bool IsActive { get; set; } = true;
    }
}
