using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IComplianceService
    {
        Task<List<InspectionTemplateDto>> GetTemplatesAsync(int organizationId);
        Task<InspectionTemplateDto> CreateTemplateAsync(int organizationId, string actor, SaveInspectionTemplateDto dto, ClaimsPrincipal? user = null);
        Task<InspectionTemplateDto> UpdateTemplateAsync(int organizationId, int id, string actor, SaveInspectionTemplateDto dto, ClaimsPrincipal? user = null);
        Task DeleteTemplateAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<VehicleInspectionDto>> GetInspectionsAsync(int organizationId, int? vehicleId = null);
        Task<VehicleInspectionDto> CreateInspectionAsync(int organizationId, string actor, CreateVehicleInspectionDto dto, ClaimsPrincipal? user = null);
        Task<VehicleInspectionDto> UpdateInspectionAsync(int organizationId, int id, string actor, CreateVehicleInspectionDto dto, ClaimsPrincipal? user = null);
        Task<VehicleInspectionDto> ClearInspectionBlockAsync(int organizationId, int inspectionId, string actor, string? notes = null, ClaimsPrincipal? user = null);
        Task DeleteInspectionAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<IncidentDto>> GetIncidentsAsync(int organizationId);
        Task<IncidentDto> CreateIncidentAsync(int organizationId, string actor, SaveIncidentDto dto, ClaimsPrincipal? user = null);
        Task<IncidentDto> UpdateIncidentAsync(int organizationId, int id, string actor, SaveIncidentDto dto, ClaimsPrincipal? user = null);
        Task<IncidentDto> UpdateIncidentStatusAsync(int organizationId, int id, string actor, string status, string? resolutionNotes = null, ClaimsPrincipal? user = null);
        Task<IncidentDto> CloseIncidentAsync(int organizationId, int id, string actor, string? resolutionNotes, ClaimsPrincipal? user = null);
        Task DeleteIncidentAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<InsuranceClaimDto>> GetClaimsAsync(int organizationId);
        Task<InsuranceClaimDto> CreateClaimAsync(int organizationId, string actor, SaveInsuranceClaimDto dto, ClaimsPrincipal? user = null);
        Task<InsuranceClaimDto> UpdateClaimAsync(int organizationId, int id, string actor, SaveInsuranceClaimDto dto, ClaimsPrincipal? user = null);
        Task<InsuranceClaimDto> UpdateClaimStatusAsync(int organizationId, int id, string actor, string status, string? notes = null, ClaimsPrincipal? user = null);
        Task<InsuranceClaimDto> ApproveClaimAsync(int organizationId, int id, string actor, decimal? approvedAmount, ClaimsPrincipal? user = null);
        Task DeleteClaimAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<SafetyViolationDto>> GetViolationsAsync(int organizationId);
        Task<SafetyViolationDto> CreateViolationAsync(int organizationId, string actor, SaveSafetyViolationDto dto, ClaimsPrincipal? user = null);
        Task<SafetyViolationDto> UpdateViolationAsync(int organizationId, int id, string actor, SaveSafetyViolationDto dto, ClaimsPrincipal? user = null);
        Task<SafetyViolationDto> UpdateViolationStatusAsync(int organizationId, int id, string actor, string status, ClaimsPrincipal? user = null);
        Task<SafetyViolationDto> CloseViolationAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);
        Task DeleteViolationAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);
    }
}
