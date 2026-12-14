using System.Threading;
using System.Threading.Tasks;

namespace EmployeeManagementSystem.Interfaces
{
    public interface IFaceVerificationSchemaInitializer
    {
        Task EnsureSchemaAsync(CancellationToken cancellationToken = default);
        Task EnsureAllTenantsSchemaAsync(CancellationToken cancellationToken = default);
    }
}
