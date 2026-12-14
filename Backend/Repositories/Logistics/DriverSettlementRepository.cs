using System.Security.Claims;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public sealed class LogisticsExpenseConflictException : Exception
    {
        public LogisticsExpenseConflictException(string message) : base(message) { }
    }

    public interface IDriverSettlementRepository
    {
        Task<string> GenerateUniqueNumberAsync(int organizationId, string seqKey, string prefix, Func<string, Task<bool>> existsCheck, CancellationToken ct = default);
        Task<string> GetDefaultCurrencyAsync(int organizationId, CancellationToken ct = default);
        Task ValidateTripDriverVehicleBranchAsync(LogisticsBillingAccessContext access, int? tripId, bool tripRequired, int? driverId, bool driverRequired, int? vehicleId, int? branchId, CancellationToken ct = default);
        Task<LogisticsTrip?> GetTripAsync(int organizationId, int tripId, CancellationToken ct = default);
        Task<Dictionary<int, (string Code, string Name)>> GetDriverNameMapAsync(int organizationId, CancellationToken ct = default);
        Task<Dictionary<int, string>> GetVehicleNumberMapAsync(int organizationId, CancellationToken ct = default);
        Task<Dictionary<int, string>> GetTripNumberMapAsync(int organizationId, CancellationToken ct = default);
        Task<Dictionary<int, string>> GetBranchNameMapAsync(int organizationId, CancellationToken ct = default);
        Task RecordExpenseHistoryAsync(int organizationId, int expenseId, string action, string? prevStatus, string? newStatus, string actor, string? comments, string? remarks, CancellationToken ct = default);
        Task RecordSettlementHistoryAsync(int organizationId, int settlementId, string action, string? prevStatus, string? newStatus, string actor, string? comments, CancellationToken ct = default);
        Task<FileStorage> StoreDocumentAsync(IFormFile file, int organizationId, string category, string uploadedBy, CancellationToken ct = default);
        Task<(FileStorage meta, byte[] bytes)> LoadDocumentAsync(int organizationId, int fileId, CancellationToken ct = default);
    }

    public class DriverSettlementRepository : IDriverSettlementRepository
    {
        private static readonly string[] AllowedReceiptExtensions = { ".pdf", ".png", ".jpg", ".jpeg", ".webp", ".csv", ".xlsx" };
        private const long MaxReceiptBytes = 10 * 1024 * 1024; // 10 MB

        private readonly AppDbContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly LogisticsBillingHelper _billingHelper;

        public DriverSettlementRepository(
            AppDbContext context,
            IWebHostEnvironment environment,
            IAuditLogService? auditLogService = null)
        {
            _context = context;
            _environment = environment;
            _billingHelper = new LogisticsBillingHelper(context, auditLogService);
        }

        public async Task<string> GenerateUniqueNumberAsync(
            int organizationId,
            string seqKey,
            string prefix,
            Func<string, Task<bool>> existsCheck,
            CancellationToken ct = default)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                var cand = await _billingHelper.GenerateNextNumberAsync(organizationId, seqKey, prefix, "YYYYMM", "YEARLY", ct);
                if (!await existsCheck(cand)) return cand;
            }
            return $"{prefix}{DateTime.UtcNow:yyyyMMddHHmmssfff}";
        }

        public Task<string> GetDefaultCurrencyAsync(int organizationId, CancellationToken ct = default)
            => _billingHelper.GetDefaultCurrencyAsync(organizationId, ct);

        public async Task<LogisticsTrip?> GetTripAsync(int organizationId, int tripId, CancellationToken ct = default)
        {
            return await _context.LogisticsTrips.AsNoTracking()
                .FirstOrDefaultAsync(t => t.OrganizationId == organizationId && t.Id == tripId && !t.IsDeleted, ct);
        }

        public async Task ValidateTripDriverVehicleBranchAsync(
            LogisticsBillingAccessContext access,
            int? tripId,
            bool tripRequired,
            int? driverId,
            bool driverRequired,
            int? vehicleId,
            int? branchId,
            CancellationToken ct = default)
        {
            if (branchId.HasValue)
            {
                bool brExists = await _context.Branches.AsNoTracking()
                    .AnyAsync(b => b.OrganizationId == access.OrganizationId && b.Id == branchId.Value, ct);
                if (!brExists) throw new InvalidOperationException("Branch not found in this organization.");
            }

            if (tripRequired && !tripId.HasValue)
                throw new InvalidOperationException("TripId is required.");

            if (tripId.HasValue)
            {
                var trip = await _context.LogisticsTrips.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.OrganizationId == access.OrganizationId && t.Id == tripId.Value && !t.IsDeleted, ct)
                    ?? throw new InvalidOperationException("Trip not found in this organization.");

                if (access.RestrictedBranchId.HasValue && trip.BranchId.HasValue && trip.BranchId != access.RestrictedBranchId.Value)
                    throw new LogisticsReportForbiddenException("Trip belongs to another branch.");
            }

            if (driverRequired && !driverId.HasValue)
                throw new InvalidOperationException("DriverId is required.");

            if (driverId.HasValue)
            {
                bool drvExists = await _context.LogisticsDriverProfiles.AsNoTracking()
                    .AnyAsync(d => d.OrganizationId == access.OrganizationId && d.Id == driverId.Value && !d.IsDeleted, ct);
                if (!drvExists) throw new InvalidOperationException("Driver not found in this organization.");
            }

            if (vehicleId.HasValue)
            {
                bool vehExists = await _context.LogisticsVehicles.AsNoTracking()
                    .AnyAsync(v => v.OrganizationId == access.OrganizationId && v.Id == vehicleId.Value && !v.IsDeleted, ct);
                if (!vehExists) throw new InvalidOperationException("Vehicle not found in this organization.");
            }
        }

        public async Task<Dictionary<int, (string Code, string Name)>> GetDriverNameMapAsync(int organizationId, CancellationToken ct = default)
        {
            var rows = await (
                from d in _context.LogisticsDriverProfiles.AsNoTracking()
                where d.OrganizationId == organizationId && !d.IsDeleted
                join e in _context.Employees.AsNoTracking().Where(e => e.OrganizationId == organizationId)
                    on d.EmployeeId equals e.Employee_Id into ej
                from e in ej.DefaultIfEmpty()
                select new { d.Id, d.DriverCode, Name = e != null ? e.Name : d.DriverCode }
            ).ToListAsync(ct);

            return rows.ToDictionary(r => r.Id, r => (r.DriverCode, r.Name));
        }

        public async Task<Dictionary<int, string>> GetVehicleNumberMapAsync(int organizationId, CancellationToken ct = default)
        {
            return await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber, ct);
        }

        public async Task<Dictionary<int, string>> GetTripNumberMapAsync(int organizationId, CancellationToken ct = default)
        {
            return await _context.LogisticsTrips.AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted)
                .ToDictionaryAsync(t => t.Id, t => t.TripNumber, ct);
        }

        public async Task<Dictionary<int, string>> GetBranchNameMapAsync(int organizationId, CancellationToken ct = default)
        {
            return await _context.Branches.AsNoTracking()
                .Where(b => b.OrganizationId == organizationId)
                .ToDictionaryAsync(b => b.Id, b => b.BranchName ?? $"Branch #{b.Id}", ct);
        }

        public Task RecordExpenseHistoryAsync(
            int organizationId,
            int expenseId,
            string action,
            string? prevStatus,
            string? newStatus,
            string actor,
            string? comments,
            string? remarks,
            CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            _context.LogisticsExpenseApprovalHistories.Add(new ExpenseApprovalHistory
            {
                OrganizationId = organizationId,
                ExpenseId = expenseId,
                Action = action,
                PreviousStatus = prevStatus,
                NewStatus = newStatus,
                ActionBy = actor,
                ActionAt = now,
                Comments = comments,
                Remarks = remarks,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = now,
                UpdatedAt = now
            });
            return Task.CompletedTask;
        }

        public Task RecordSettlementHistoryAsync(
            int organizationId,
            int settlementId,
            string action,
            string? prevStatus,
            string? newStatus,
            string actor,
            string? comments,
            CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            _context.LogisticsSettlementApprovalHistories.Add(new SettlementApprovalHistory
            {
                OrganizationId = organizationId,
                SettlementId = settlementId,
                Action = action,
                PreviousStatus = prevStatus,
                NewStatus = newStatus,
                ActionBy = actor,
                ActionAt = now,
                Comments = comments,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = now,
                UpdatedAt = now
            });
            return Task.CompletedTask;
        }

        public async Task<FileStorage> StoreDocumentAsync(
            IFormFile file,
            int organizationId,
            string category,
            string uploadedBy,
            CancellationToken ct = default)
        {
            if (file == null || file.Length == 0)
                throw new InvalidOperationException("Uploaded file is empty.");

            if (file.Length > MaxReceiptBytes)
                throw new InvalidOperationException("Uploaded file exceeds the 10 MB limit.");

            var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? string.Empty;
            if (!AllowedReceiptExtensions.Contains(ext))
                throw new InvalidOperationException($"Unsupported file type '{ext}'. Allowed: {string.Join(", ", AllowedReceiptExtensions)}.");

            var rootPath = !string.IsNullOrWhiteSpace(_environment.WebRootPath)
                ? _environment.WebRootPath
                : Path.Combine(_environment.ContentRootPath, "wwwroot");

            var folder = Path.Combine(rootPath, "uploads", "LogisticsExpenses", organizationId.ToString());
            Directory.CreateDirectory(folder);

            var savedName = $"{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(folder, savedName);

            await using (var stream = new FileStream(fullPath, FileMode.Create))
            {
                await file.CopyToAsync(stream, ct);
            }

            var entity = new FileStorage
            {
                Company_Id = organizationId,
                ModuleName = "LogisticsExpenses",
                FileCategory = category,
                OriginalFileName = Path.GetFileName(file.FileName),
                SavedFileName = savedName,
                FilePath = $"/uploads/LogisticsExpenses/{organizationId}/{savedName}",
                FileExtension = ext,
                FileSize = file.Length,
                MimeType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
                UploadedBy = uploadedBy,
                UploadedDate = DateTime.UtcNow,
                IsActive = true
            };

            _context.FileStorage.Add(entity);
            await _context.SaveChangesAsync(ct);
            return entity;
        }

        public async Task<(FileStorage meta, byte[] bytes)> LoadDocumentAsync(
            int organizationId,
            int fileId,
            CancellationToken ct = default)
        {
            var meta = await _context.FileStorage.AsNoTracking()
                .FirstOrDefaultAsync(f => f.FileId == fileId && f.Company_Id == organizationId && f.IsActive, ct)
                ?? throw new KeyNotFoundException("Receipt/document not found in this organization.");

            var rootPath = !string.IsNullOrWhiteSpace(_environment.WebRootPath)
                ? _environment.WebRootPath
                : Path.Combine(_environment.ContentRootPath, "wwwroot");

            var fullPath = Path.GetFullPath(Path.Combine(rootPath, meta.FilePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
            var normalizedRoot = Path.GetFullPath(rootPath);
            if (!fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("Invalid document path.");

            if (!File.Exists(fullPath))
                throw new KeyNotFoundException("Document binary could not be found on storage.");

            var bytes = await File.ReadAllBytesAsync(fullPath, ct);
            return (meta, bytes);
        }
    }
}
