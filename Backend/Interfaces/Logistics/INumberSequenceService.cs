using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface INumberSequenceService
    {
        Task<List<NumberSequenceDto>> GetAllAsync(int organizationId);
        Task<NumberSequenceDto> CreateAsync(int organizationId, string actor, SaveNumberSequenceDto dto, ClaimsPrincipal? user = null);
        Task<NumberSequenceDto> UpdateAsync(int organizationId, int id, string actor, SaveNumberSequenceDto dto, ClaimsPrincipal? user = null);
        Task<string> PreviewNextCodeAsync(int organizationId, string sequenceKey);
        Task<string> GenerateNextCodeAsync(int organizationId, string sequenceKey, string actor = "system", string? defaultPrefix = null);
    }
}
