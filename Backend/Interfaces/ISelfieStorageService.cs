
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.Interfaces
{
    public interface ISelfieStorageService
    {
        Task<string> UploadAsync(
    IFormFile file,
    int? organizationId,
    string employeeId,
    string imageType);
        Task DeleteAsync(string storageKey);
        string? GetPresignedUrl(string? storageKey);
    }
}
