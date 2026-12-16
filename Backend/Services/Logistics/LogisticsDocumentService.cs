using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Documents.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LogisticsDocumentService : LogisticsServiceBase, ILogisticsDocumentService
    {
        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly IConsignmentService _consignmentService;

        public LogisticsDocumentService(
            LogisticsOpsDbContext logisticsDb,
            IConsignmentService consignmentService,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
            _consignmentService = consignmentService;
        }

        public async Task<LogisticsDocumentPdfDto> GenerateLrPdfAsync(int consignmentId, CancellationToken cancellationToken = default)
        {
            var lr = await _consignmentService.GenerateLrPdfAsync(consignmentId, cancellationToken);
            return new LogisticsDocumentPdfDto
            {
                DocumentType = "LR",
                DocumentNumber = lr.LrNumber,
                FileName = lr.FileName,
                Content = lr.Content
            };
        }

        public async Task<LogisticsDocumentPdfDto> GenerateTripSheetPdfAsync(int tripId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var trip = await _logisticsDb.Trips
                .AsNoTracking()
                .Include(t => t.Stops.OrderBy(s => s.StopOrder))
                .Include(t => t.Consignments.Where(c => c.IsActive))
                .FirstOrDefaultAsync(t => t.OrganizationId == tenant.OrganizationId && t.Id == tripId && !t.IsDeleted, cancellationToken)
                ?? throw new InvalidOperationException("Trip was not found in this organization.");

            var bytes = new TripSheetDocument(trip, tenant.OrganizationCode).GeneratePdf();
            return new LogisticsDocumentPdfDto
            {
                DocumentType = "TripSheet",
                DocumentNumber = trip.TripNumber,
                FileName = $"{trip.TripNumber}-tripsheet.pdf",
                Content = bytes
            };
        }

        public async Task<LogisticsDocumentPdfDto> GenerateGrnPdfAsync(int grnId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var grn = await _logisticsDb.GoodsReceiptNotes
                .AsNoTracking()
                .Include(g => g.Lines.OrderBy(l => l.LineNumber))
                .FirstOrDefaultAsync(g => g.OrganizationId == tenant.OrganizationId && g.Id == grnId && !g.IsDeleted, cancellationToken)
                ?? throw new InvalidOperationException("GRN was not found in this organization.");

            var bytes = new GrnDocument(grn, tenant.OrganizationCode).GeneratePdf();
            return new LogisticsDocumentPdfDto
            {
                DocumentType = "GRN",
                DocumentNumber = grn.GrnNumber,
                FileName = $"{grn.GrnNumber}.pdf",
                Content = bytes
            };
        }

        public async Task<LogisticsDocumentPdfDto> GeneratePackingLabelPdfAsync(int packingId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var packing = await _logisticsDb.PackingRecords
                .AsNoTracking()
                .Include(p => p.Lines)
                .FirstOrDefaultAsync(p => p.OrganizationId == tenant.OrganizationId && p.Id == packingId, cancellationToken)
                ?? throw new InvalidOperationException("PackingRecord was not found in this organization.");

            var bytes = new PackingLabelDocument(packing, tenant.OrganizationCode).GeneratePdf();
            return new LogisticsDocumentPdfDto
            {
                DocumentType = "PackingLabel",
                DocumentNumber = packing.PackingNumber,
                FileName = $"{packing.PackingNumber}-label.pdf",
                Content = bytes
            };
        }

        public async Task<LogisticsDocumentPdfDto> GenerateGatePassPdfAsync(int outwardId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var outward = await _logisticsDb.OutwardDispatches
                .AsNoTracking()
                .Include(o => o.Lines)
                .FirstOrDefaultAsync(o => o.OrganizationId == tenant.OrganizationId && o.Id == outwardId, cancellationToken)
                ?? throw new InvalidOperationException("OutwardDispatch was not found in this organization.");

            var bytes = new GatePassDocument(outward, tenant.OrganizationCode).GeneratePdf();
            return new LogisticsDocumentPdfDto
            {
                DocumentType = "GatePass",
                DocumentNumber = outward.GatePassNumber,
                FileName = $"{outward.GatePassNumber}.pdf",
                Content = bytes
            };
        }
    }
}
