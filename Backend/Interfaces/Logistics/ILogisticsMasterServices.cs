using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface ILogisticsDriverProfileService
    {
        Task<LogisticsPagedResult<LogisticsDriverProfile>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, string? status = null, CancellationToken cancellationToken = default);
        Task<LogisticsDriverProfile?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<LogisticsDriverProfile> CreateAsync(CreateLogisticsDriverProfileDto dto, CancellationToken cancellationToken = default);
        Task<LogisticsDriverProfile?> UpdateAsync(int id, UpdateLogisticsDriverProfileDto dto, CancellationToken cancellationToken = default);
        Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default);
    }

    public interface ILogisticsVehicleService
    {
        Task<LogisticsPagedResult<LogisticsVehicle>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, string? status = null, CancellationToken cancellationToken = default);
        Task<LogisticsVehicle?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<LogisticsVehicle> CreateAsync(CreateLogisticsVehicleDto dto, CancellationToken cancellationToken = default);
        Task<LogisticsVehicle?> UpdateAsync(int id, UpdateLogisticsVehicleDto dto, CancellationToken cancellationToken = default);
        Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default);
    }

    public interface ILogisticsCustomerService
    {
        Task<LogisticsPagedResult<LogisticsCustomer>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, bool? isActive = null, CancellationToken cancellationToken = default);
        Task<LogisticsCustomer?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<LogisticsCustomer> CreateAsync(CreateLogisticsCustomerDto dto, CancellationToken cancellationToken = default);
        Task<LogisticsCustomer?> UpdateAsync(int id, UpdateLogisticsCustomerDto dto, CancellationToken cancellationToken = default);
        Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default);
    }

    public interface ILogisticsLocationService
    {
        Task<LogisticsPagedResult<LogisticsLocation>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, string? locationType = null, CancellationToken cancellationToken = default);
        Task<LogisticsLocation?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<LogisticsLocation> CreateAsync(CreateLogisticsLocationDto dto, CancellationToken cancellationToken = default);
        Task<LogisticsLocation?> UpdateAsync(int id, UpdateLogisticsLocationDto dto, CancellationToken cancellationToken = default);
        Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default);
    }

    public interface ILogisticsRouteService
    {
        Task<LogisticsPagedResult<LogisticsRoute>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, bool? isActive = null, CancellationToken cancellationToken = default);
        Task<LogisticsRoute?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<LogisticsRoute> CreateAsync(CreateLogisticsRouteDto dto, CancellationToken cancellationToken = default);
        Task<LogisticsRoute?> UpdateAsync(int id, UpdateLogisticsRouteDto dto, CancellationToken cancellationToken = default);
        Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default);
    }

    public interface ILogisticsRateCardService
    {
        Task<LogisticsPagedResult<LogisticsRateCard>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, bool? isActive = null, CancellationToken cancellationToken = default);
        Task<LogisticsRateCard?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<LogisticsRateCard> CreateAsync(CreateLogisticsRateCardDto dto, CancellationToken cancellationToken = default);
        Task<LogisticsRateCard?> UpdateAsync(int id, UpdateLogisticsRateCardDto dto, CancellationToken cancellationToken = default);
        Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default);
        Task<RateQuoteResultDto> CalculateQuoteAsync(CalculateRateQuoteRequestDto request, CancellationToken cancellationToken = default);
    }
}
