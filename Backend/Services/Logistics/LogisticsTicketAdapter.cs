using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EmployeeManagementSystem.Services.Logistics
{
    /// <summary>
    /// Isolates Logistics exception ticket creation from EMS TicketService.
    /// Never auto-creates a Project; returns Disabled or ConfigurationRequired unless
    /// explicitly enabled and mapped to an existing tenant-owned Project record.
    /// </summary>
    public sealed class LogisticsTicketAdapter : ILogisticsTicketAdapter
    {
        private readonly IConfiguration _configuration;
        private readonly AppDbContext _appDb;
        private readonly ITicketService _ticketService;
        private readonly ILogger<LogisticsTicketAdapter> _logger;

        public LogisticsTicketAdapter(
            IConfiguration configuration,
            AppDbContext appDb,
            ITicketService ticketService,
            ILogger<LogisticsTicketAdapter> logger)
        {
            _configuration = configuration;
            _appDb = appDb;
            _ticketService = ticketService;
            _logger = logger;
        }

        public async Task<LogisticsTicketCreateResult> CreateTicketForExceptionAsync(
            LogisticsTicketCreateRequest request,
            ClaimsPrincipal? actorPrincipal,
            CancellationToken cancellationToken = default)
        {
            var enabled = _configuration.GetValue<bool>("Logistics:TicketIntegration:Enabled");
            if (!enabled)
            {
                return new LogisticsTicketCreateResult
                {
                    Status = "Disabled",
                    Message = "Logistics ticket integration is disabled (Logistics:TicketIntegration:Enabled = false)."
                };
            }

            var mappedProjectId =
                _configuration.GetValue<int?>($"Logistics:TicketIntegration:ProjectMappings:{request.OrganizationId}")
                ?? (!string.IsNullOrWhiteSpace(request.OrganizationCode)
                    ? _configuration.GetValue<int?>($"Logistics:TicketIntegration:ProjectMappings:{request.OrganizationCode}")
                    : null);

            if (!mappedProjectId.HasValue || mappedProjectId.Value <= 0)
            {
                return new LogisticsTicketCreateResult
                {
                    Status = "ConfigurationRequired",
                    Message = "No valid Logistics project mapping is configured for this organization."
                };
            }

            // Verify the mapped Project actually exists in the current tenant's AppDbContext
            // before calling ITicketService (which would otherwise auto-create a General project).
            var projectExists = await _appDb.Projects
                .AsNoTracking()
                .AnyAsync(p => p.Id == mappedProjectId.Value && p.OrganizationId == request.OrganizationId, cancellationToken);

            if (!projectExists)
            {
                return new LogisticsTicketCreateResult
                {
                    Status = "ConfigurationRequired",
                    Message = $"Configured Logistics ProjectId {mappedProjectId.Value} was not found for this organization."
                };
            }

            if (actorPrincipal == null)
            {
                return new LogisticsTicketCreateResult
                {
                    Status = "ConfigurationRequired",
                    Message = "Authenticated actor principal is required to create an EMS ticket."
                };
            }

            try
            {
                var priority = request.Severity switch
                {
                    "Critical" => "Critical",
                    "High" => "High",
                    "Low" => "Low",
                    _ => "Medium"
                };

                var response = await _ticketService.CreateTicket(new CreateTicketDto
                {
                    OrganizationId = request.OrganizationId,
                    ProjectId = mappedProjectId.Value,
                    Title = $"[Logistics] {request.ExceptionType} (Trip #{request.TripId}, Consignment #{request.ConsignmentId})",
                    Description = request.Description,
                    Technology = "Logistics",
                    Module = "Logistics",
                    Priority = priority
                }, actorPrincipal);

                return new LogisticsTicketCreateResult
                {
                    Status = "Created",
                    TicketId = response.TicketId,
                    TicketNumber = response.TicketNumber,
                    Message = "EMS ticket created."
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to create EMS ticket for Logistics DeliveryException {ExceptionId} in Organization {OrganizationId}.",
                    request.DeliveryExceptionId,
                    request.OrganizationId);

                return new LogisticsTicketCreateResult
                {
                    Status = "Failed",
                    Message = "EMS ticket creation failed; Logistics exception has been preserved."
                };
            }
        }
    }
}
