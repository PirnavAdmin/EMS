using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface ICommercialMastersService
    {
        Task<List<RateCardDto>> GetRateCardsAsync(int organizationId);
        Task<RateCardDto?> GetRateCardByIdAsync(int organizationId, int id);
        Task<RateCardDto> CreateRateCardAsync(int organizationId, string actor, SaveRateCardDto dto, ClaimsPrincipal? user = null);
        Task<RateCardDto> UpdateRateCardAsync(int organizationId, int id, string actor, SaveRateCardDto dto, ClaimsPrincipal? user = null);
        Task DeleteRateCardAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<TaxChargeConfigDto>> GetTaxChargesAsync(int organizationId);
        Task<TaxChargeConfigDto?> GetTaxChargeByIdAsync(int organizationId, int id);
        Task<TaxChargeConfigDto> CreateTaxChargeAsync(int organizationId, string actor, SaveTaxChargeConfigDto dto, ClaimsPrincipal? user = null);
        Task<TaxChargeConfigDto> UpdateTaxChargeAsync(int organizationId, int id, string actor, SaveTaxChargeConfigDto dto, ClaimsPrincipal? user = null);
        Task DeleteTaxChargeAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<RateOverrideAuditDto>> GetRateOverrideAuditsAsync(int organizationId);
        Task<RateOverrideAuditDto> RecordRateOverrideAuditAsync(int organizationId, string actor, CreateRateOverrideAuditDto dto, ClaimsPrincipal? user = null);
    }
}
