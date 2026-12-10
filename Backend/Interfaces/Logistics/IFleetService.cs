using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IFleetService
    {
        Task<List<VehicleDto>> GetVehiclesAsync(int organizationId, string? status = null);
        Task<VehicleDto?> GetVehicleByIdAsync(int organizationId, int id);
        Task<VehicleDto> CreateVehicleAsync(int organizationId, string actor, SaveVehicleDto dto, ClaimsPrincipal? user = null);
        Task<VehicleDto> UpdateVehicleAsync(int organizationId, int id, string actor, SaveVehicleDto dto, ClaimsPrincipal? user = null);
        Task DeleteVehicleAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);
        Task<VehicleDto> UpdateVehicleStatusAsync(int organizationId, int id, string actor, UpdateVehicleStatusDto dto, ClaimsPrincipal? user = null);

        Task<List<VehicleDocumentDto>> GetVehicleDocumentsAsync(int organizationId, int vehicleId);
        Task<VehicleDocumentDto> AddVehicleDocumentAsync(int organizationId, int vehicleId, string actor, UploadVehicleDocumentDto dto, ClaimsPrincipal? user = null);
        Task<VehicleDocumentDto> VerifyVehicleDocumentAsync(int organizationId, int documentId, string actor, VerifyDocumentDto dto, ClaimsPrincipal? user = null);
        Task<(string FullPath, string FileName, string ContentType)> GetVehicleDocumentFileAsync(int organizationId, int documentId);
        Task DeleteVehicleDocumentAsync(int organizationId, int documentId, string actor, ClaimsPrincipal? user = null);

        Task<List<VehicleMaintenanceDto>> GetVehicleMaintenanceAsync(int organizationId, int? vehicleId = null);
        Task<VehicleMaintenanceDto> StartMaintenanceAsync(int organizationId, int vehicleId, string actor, CreateVehicleMaintenanceDto dto, ClaimsPrincipal? user = null);
        Task<VehicleMaintenanceDto> UpdateMaintenanceAsync(int organizationId, int maintenanceId, string actor, CreateVehicleMaintenanceDto dto, ClaimsPrincipal? user = null);
        Task<VehicleMaintenanceDto> UpdateMaintenanceStatusAsync(int organizationId, int maintenanceId, string actor, string status, string? notes = null, ClaimsPrincipal? user = null);
        Task<VehicleMaintenanceDto> CompleteMaintenanceAsync(int organizationId, int maintenanceId, string actor, CompleteVehicleMaintenanceDto dto, ClaimsPrincipal? user = null);
        Task DeleteMaintenanceAsync(int organizationId, int maintenanceId, string actor, ClaimsPrincipal? user = null);

        Task<List<FuelLogDto>> GetFuelLogsAsync(int organizationId, int? vehicleId = null);
        Task<FuelLogDto> AddFuelLogAsync(int organizationId, int vehicleId, string actor, CreateFuelLogDto dto, ClaimsPrincipal? user = null);
        Task<FuelLogDto> UpdateFuelLogAsync(int organizationId, int fuelLogId, string actor, CreateFuelLogDto dto, ClaimsPrincipal? user = null);
        Task DeleteFuelLogAsync(int organizationId, int fuelLogId, string actor, ClaimsPrincipal? user = null);
    }
}
