using EmployeeManagementSystem.Interfaces.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LogisticsTenantContextAccessor : ILogisticsTenantContextAccessor
    {
        public LogisticsTenantContext? Current { get; set; }
    }
}
