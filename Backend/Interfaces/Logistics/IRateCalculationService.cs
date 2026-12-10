using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IRateCalculationService
    {
        Task<QuoteCalculationResponseDto> CalculateQuoteAsync(int organizationId, string actor, QuoteCalculationRequestDto request, ClaimsPrincipal? user = null);
    }
}
