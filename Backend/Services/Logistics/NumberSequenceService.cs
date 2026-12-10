using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class NumberSequenceService : INumberSequenceService
    {
        private static readonly string[] AllowedDateFormats = { "NONE", "YYYYMM", "YYYYMMDD" };
        private static readonly string[] AllowedResetPeriods = { "NEVER", "MONTHLY", "YEARLY" };

        private static readonly Dictionary<string, string> DefaultPrefixMap = new(StringComparer.OrdinalIgnoreCase)
        {
            ["CUST"] = "CUST-",
            ["VEH"] = "VEH-",
            ["MNT"] = "MNT-",
            ["DRV"] = "DRV-",
            ["INSP"] = "INSP-",
            ["INC"] = "INC-",
            ["CLM"] = "CLM-",
            ["VIOL"] = "VIOL-",
            ["LOC"] = "LOC-",
            ["RTE"] = "RTE-",
            ["RC"] = "RC-"
        };

        private readonly AppDbContext _context;
        private readonly IAuditLogService _auditLogService;

        public NumberSequenceService(AppDbContext context, IAuditLogService auditLogService)
        {
            _context = context;
            _auditLogService = auditLogService;
        }

        public async Task<List<NumberSequenceDto>> GetAllAsync(int organizationId)
        {
            var list = await _context.LogisticsNumberSequences
                .AsNoTracking()
                .Where(x => x.OrganizationId == organizationId)
                .OrderBy(x => x.SequenceKey)
                .ToListAsync();

            var now = DateTime.UtcNow;
            return list.Select(x => MapToDto(x, now)).ToList();
        }

        public async Task<NumberSequenceDto> CreateAsync(
            int organizationId,
            string actor,
            SaveNumberSequenceDto dto,
            ClaimsPrincipal? user = null)
        {
            var key = LogisticsTenantHelper.NormalizeCode(dto.SequenceKey);
            var dateFormat = LogisticsTenantHelper.NormalizeCode(dto.DateFormat);
            var resetPeriod = LogisticsTenantHelper.NormalizeCode(dto.ResetPeriod);
            ValidateFormats(key, dateFormat, resetPeriod);

            var exists = await _context.LogisticsNumberSequences
                .AnyAsync(x => x.OrganizationId == organizationId && x.SequenceKey == key);
            if (exists)
            {
                throw new InvalidOperationException($"Number sequence '{key}' already exists.");
            }

            var entity = new NumberSequence
            {
                OrganizationId = organizationId,
                SequenceKey = key,
                Prefix = dto.Prefix.Trim(),
                DateFormat = dateFormat,
                PaddingLength = dto.PaddingLength,
                CurrentNumber = dto.CurrentNumber,
                ResetPeriod = resetPeriod,
                IsActive = dto.IsActive,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsNumberSequences.Add(entity);
            await _context.SaveChangesAsync();

            var result = MapToDto(entity, DateTime.UtcNow);
            await _auditLogService.LogCreateAsync("LogisticsSettings", nameof(NumberSequence), entity.Id.ToString(),
                $"Created number sequence {key}", result, user: user);
            return result;
        }

        public async Task<NumberSequenceDto> UpdateAsync(
            int organizationId,
            int id,
            string actor,
            SaveNumberSequenceDto dto,
            ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsNumberSequences
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id)
                ?? throw new KeyNotFoundException("Number sequence not found.");

            var key = LogisticsTenantHelper.NormalizeCode(dto.SequenceKey);
            var dateFormat = LogisticsTenantHelper.NormalizeCode(dto.DateFormat);
            var resetPeriod = LogisticsTenantHelper.NormalizeCode(dto.ResetPeriod);
            ValidateFormats(key, dateFormat, resetPeriod);

            var duplicate = await _context.LogisticsNumberSequences
                .AnyAsync(x => x.OrganizationId == organizationId && x.Id != id && x.SequenceKey == key);
            if (duplicate)
            {
                throw new InvalidOperationException($"Number sequence '{key}' already exists.");
            }

            var oldDto = MapToDto(entity, DateTime.UtcNow);

            entity.SequenceKey = key;
            entity.Prefix = dto.Prefix.Trim();
            entity.DateFormat = dateFormat;
            entity.PaddingLength = dto.PaddingLength;
            entity.CurrentNumber = dto.CurrentNumber;
            entity.ResetPeriod = resetPeriod;
            entity.IsActive = dto.IsActive;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var newDto = MapToDto(entity, DateTime.UtcNow);
            await _auditLogService.LogUpdateAsync("LogisticsSettings", nameof(NumberSequence), entity.Id.ToString(),
                $"Updated number sequence {key}", oldDto, newDto, user: user);
            return newDto;
        }

        public async Task<string> PreviewNextCodeAsync(int organizationId, string sequenceKey)
        {
            var key = LogisticsTenantHelper.NormalizeCode(sequenceKey);
            var seq = await _context.LogisticsNumberSequences
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.SequenceKey == key);

            var now = DateTime.UtcNow;
            if (seq == null)
            {
                var fallbackPrefix = DefaultPrefixMap.TryGetValue(key, out var p) ? p : $"{key}-";
                return FormatCode(fallbackPrefix, "NONE", 4, 1, now);
            }

            var nextNumber = ShouldReset(seq, now) ? 1 : seq.CurrentNumber + 1;
            return FormatCode(seq.Prefix, seq.DateFormat, seq.PaddingLength, nextNumber, now);
        }

        public async Task<string> GenerateNextCodeAsync(
            int organizationId,
            string sequenceKey,
            string actor = "system",
            string? defaultPrefix = null)
        {
            var key = LogisticsTenantHelper.NormalizeCode(sequenceKey);
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Sequence key is required.", nameof(sequenceKey));
            }

            IDbContextTransaction? ownedTx = null;
            if (_context.Database.CurrentTransaction == null && _context.Database.IsRelational())
            {
                ownedTx = await _context.Database.BeginTransactionAsync();
            }

            try
            {
                NumberSequence? seq;
                if (_context.Database.IsRelational())
                {
                    seq = await _context.LogisticsNumberSequences
                        .FromSqlInterpolated($@"SELECT * FROM logistics_number_sequences WHERE OrganizationId = {organizationId} AND SequenceKey = {key} FOR UPDATE")
                        .FirstOrDefaultAsync();
                }
                else
                {
                    seq = await _context.LogisticsNumberSequences
                        .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.SequenceKey == key);
                }

                var now = DateTime.UtcNow;
                if (seq == null)
                {
                    var prefix = !string.IsNullOrWhiteSpace(defaultPrefix)
                        ? defaultPrefix.Trim()
                        : (DefaultPrefixMap.TryGetValue(key, out var mapped) ? mapped : $"{key}-");

                    seq = new NumberSequence
                    {
                        OrganizationId = organizationId,
                        SequenceKey = key,
                        Prefix = prefix,
                        DateFormat = "NONE",
                        PaddingLength = 4,
                        CurrentNumber = 0,
                        ResetPeriod = "NEVER",
                        IsActive = true,
                        CreatedBy = actor,
                        UpdatedBy = actor,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    _context.LogisticsNumberSequences.Add(seq);
                }

                if (ShouldReset(seq, now))
                {
                    seq.CurrentNumber = 0;
                    seq.LastResetPeriodKey = GetPeriodKey(seq.ResetPeriod, now);
                }
                else if (string.IsNullOrWhiteSpace(seq.LastResetPeriodKey) && seq.ResetPeriod != "NEVER")
                {
                    seq.LastResetPeriodKey = GetPeriodKey(seq.ResetPeriod, now);
                }

                seq.CurrentNumber += 1;
                seq.UpdatedBy = actor;
                seq.UpdatedAt = now;

                await _context.SaveChangesAsync();

                if (ownedTx != null)
                {
                    await ownedTx.CommitAsync();
                }

                return FormatCode(seq.Prefix, seq.DateFormat, seq.PaddingLength, seq.CurrentNumber, now);
            }
            catch
            {
                if (ownedTx != null)
                {
                    await ownedTx.RollbackAsync();
                }
                throw;
            }
            finally
            {
                if (ownedTx != null)
                {
                    await ownedTx.DisposeAsync();
                }
            }
        }

        private static void ValidateFormats(string key, string dateFormat, string resetPeriod)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("SequenceKey is required.");
            if (!AllowedDateFormats.Contains(dateFormat))
                throw new ArgumentException("DateFormat must be NONE, YYYYMM, or YYYYMMDD.");
            if (!AllowedResetPeriods.Contains(resetPeriod))
                throw new ArgumentException("ResetPeriod must be NEVER, MONTHLY, or YEARLY.");
        }

        private static bool ShouldReset(NumberSequence seq, DateTime now)
        {
            if (string.Equals(seq.ResetPeriod, "NEVER", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var currentPeriodKey = GetPeriodKey(seq.ResetPeriod, now);
            return !string.Equals(seq.LastResetPeriodKey, currentPeriodKey, StringComparison.OrdinalIgnoreCase);
        }

        private static string? GetPeriodKey(string resetPeriod, DateTime now)
        {
            return resetPeriod.ToUpperInvariant() switch
            {
                "MONTHLY" => now.ToString("yyyyMM"),
                "YEARLY" => now.ToString("yyyy"),
                _ => null
            };
        }

        private static string FormatCode(string prefix, string dateFormat, int paddingLength, long number, DateTime now)
        {
            var datePart = (dateFormat ?? "NONE").ToUpperInvariant() switch
            {
                "YYYYMM" => now.ToString("yyyyMM") + "-",
                "YYYYMMDD" => now.ToString("yyyyMMdd") + "-",
                _ => string.Empty
            };

            var padded = number.ToString().PadLeft(Math.Clamp(paddingLength, 1, 12), '0');
            return $"{prefix}{datePart}{padded}";
        }

        private static NumberSequenceDto MapToDto(NumberSequence s, DateTime now)
        {
            var nextNum = ShouldReset(s, now) ? 1 : s.CurrentNumber + 1;
            return new NumberSequenceDto
            {
                Id = s.Id,
                OrganizationId = s.OrganizationId,
                SequenceKey = s.SequenceKey,
                Prefix = s.Prefix,
                DateFormat = s.DateFormat,
                PaddingLength = s.PaddingLength,
                CurrentNumber = s.CurrentNumber,
                ResetPeriod = s.ResetPeriod,
                LastResetPeriodKey = s.LastResetPeriodKey,
                IsActive = s.IsActive,
                PreviewCode = FormatCode(s.Prefix, s.DateFormat, s.PaddingLength, nextNum, now)
            };
        }
    }
}
