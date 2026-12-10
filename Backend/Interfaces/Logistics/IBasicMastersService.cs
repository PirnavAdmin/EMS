using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IBasicMastersService
    {
        Task<List<VehicleTypeDto>> GetVehicleTypesAsync(int organizationId);
        Task<VehicleTypeDto?> GetVehicleTypeByIdAsync(int organizationId, int id);
        Task<VehicleTypeDto> CreateVehicleTypeAsync(int organizationId, string actor, SaveVehicleTypeDto dto, ClaimsPrincipal? user = null);
        Task<VehicleTypeDto> UpdateVehicleTypeAsync(int organizationId, int id, string actor, SaveVehicleTypeDto dto, ClaimsPrincipal? user = null);
        Task DeleteVehicleTypeAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<MaterialCategoryDto>> GetMaterialCategoriesAsync(int organizationId);
        Task<MaterialCategoryDto?> GetMaterialCategoryByIdAsync(int organizationId, int id);
        Task<MaterialCategoryDto> CreateMaterialCategoryAsync(int organizationId, string actor, SaveMaterialCategoryDto dto, ClaimsPrincipal? user = null);
        Task<MaterialCategoryDto> UpdateMaterialCategoryAsync(int organizationId, int id, string actor, SaveMaterialCategoryDto dto, ClaimsPrincipal? user = null);
        Task DeleteMaterialCategoryAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<CustomerDto>> GetCustomersAsync(int organizationId);
        Task<CustomerDto?> GetCustomerByIdAsync(int organizationId, int id);
        Task<CustomerDto> CreateCustomerAsync(int organizationId, string actor, SaveCustomerDto dto, ClaimsPrincipal? user = null);
        Task<CustomerDto> UpdateCustomerAsync(int organizationId, int id, string actor, SaveCustomerDto dto, ClaimsPrincipal? user = null);
        Task DeleteCustomerAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<CustomerAddressDto>> GetCustomerAddressesAsync(int organizationId, int customerId);
        Task<CustomerAddressDto> CreateCustomerAddressAsync(int organizationId, int customerId, string actor, SaveCustomerAddressDto dto, ClaimsPrincipal? user = null);
        Task<CustomerAddressDto> UpdateCustomerAddressAsync(int organizationId, int customerId, int addressId, string actor, SaveCustomerAddressDto dto, ClaimsPrincipal? user = null);
        Task DeleteCustomerAddressAsync(int organizationId, int customerId, int addressId, string actor, ClaimsPrincipal? user = null);
    }
}
