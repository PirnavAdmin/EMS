namespace EmployeeManagementSystem.Interfaces
{
    using System.Security.Claims;

    public interface IPermissionService
    {
        Task<List<object>> GetFinalPermissions(string employeeId);

        Task<bool> HasPermission(
            ClaimsPrincipal user,
            int moduleId,
            string permission);
        Task<bool> HasModulePermission(

    ClaimsPrincipal user,

    string moduleName,

    string permission

);

        Task<bool> HasModuleAccessAsync(string employeeId, int moduleId); // varsha

        Task<HashSet<string>> GetEmployeesWithModuleAccessAsync(IEnumerable<string> employeeIds, int moduleId); // varsha

        Task<bool> HasModulePermissionByNameAsync(
            ClaimsPrincipal user,
            string moduleName,
            string permission = "view",
            CancellationToken cancellationToken = default);
    }
}
