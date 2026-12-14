using System.Data;
using System.Data.Common;
using System.Security.Claims;
using System.Text.Json;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public sealed class BillingTaxConfigSnapshot
    {
        public int Id { get; init; }
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string ChargeType { get; init; } = "TAX";
        public string CalculationMode { get; init; } = "PERCENTAGE";
        public decimal RateValue { get; init; }
    }

    public sealed class BillingCustomerSnapshot
    {
        public int Id { get; init; }
        public string CustomerCode { get; init; } = string.Empty;
        public string CustomerName { get; init; } = string.Empty;
        public string? TaxNumber { get; init; }
        public string? BillingAddress { get; init; }
        public int PaymentTermsDays { get; init; } = 30;
    }

    public sealed class LogisticsBillingHelper
    {
        public static readonly string[] FinalizedInvoiceStatuses = { "POSTED", "ISSUED", "PARTIALLY_PAID", "PAID", "OVERDUE" };
        public static readonly string[] NonFinalInvoiceStatuses = { "DRAFT", "SUBMITTED", "APPROVED", "REJECTED", "CANCELLED", "VOID" };
        public static readonly string[] FinalizedBillStatuses = { "POSTED", "PENDING", "PARTIAL", "SETTLED" };
        public static readonly string[] NonFinalBillStatuses = { "DRAFT", "SUBMITTED", "APPROVED", "REJECTED", "CANCELLED", "VOID" };
        public static readonly string[] ValidInvoicePaymentStatuses = { "SETTLED", "COMPLETED", "RECEIVED" };

        private readonly AppDbContext _context;
        private readonly IAuditLogService? _auditLogService;

        public LogisticsBillingHelper(AppDbContext context, IAuditLogService? auditLogService = null)
        {
            _context = context;
            _auditLogService = auditLogService;
        }

        public async Task<BillingCustomerSnapshot?> GetCustomerSnapshotAsync(
            int organizationId,
            int customerId,
            CancellationToken cancellationToken = default)
        {
            return await _context.LogisticsCustomers
                .AsNoTracking()
                .Where(c => c.OrganizationId == organizationId && c.Id == customerId && !c.IsDeleted)
                .Select(c => new BillingCustomerSnapshot
                {
                    Id = c.Id,
                    CustomerCode = c.CustomerCode,
                    CustomerName = c.CustomerName,
                    TaxNumber = c.TaxNumber,
                    BillingAddress = c.BillingAddress,
                    PaymentTermsDays = c.PaymentTermsDays
                })
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task<string> GetDefaultCurrencyAsync(int organizationId, CancellationToken cancellationToken = default)
        {
            var currency = await _context.LogisticsSettings
                .AsNoTracking()
                .Where(s => s.OrganizationId == organizationId)
                .Select(s => s.DefaultCurrency)
                .FirstOrDefaultAsync(cancellationToken);

            return string.IsNullOrWhiteSpace(currency) ? "INR" : currency.Trim().ToUpperInvariant();
        }

        public async Task<List<BillingTaxConfigSnapshot>> GetActiveTaxConfigsAsync(
            int organizationId,
            DateTime asOfDate,
            CancellationToken cancellationToken = default)
        {
            if (_context.Database.IsMySql())
            {
                return await LoadMySqlTaxConfigsAsync(organizationId, asOfDate.Date, cancellationToken);
            }

            return await _context.LogisticsTaxChargeConfigs
                .AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted && t.IsActive)
                .OrderBy(t => t.Id)
                .Select(t => new BillingTaxConfigSnapshot
                {
                    Id = t.Id,
                    Code = t.Code,
                    Name = t.Name,
                    ChargeType = t.ChargeType,
                    CalculationMode = t.CalculationMode,
                    RateValue = t.RateValue
                })
                .ToListAsync(cancellationToken);
        }

        private async Task<List<BillingTaxConfigSnapshot>> LoadMySqlTaxConfigsAsync(
            int organizationId,
            DateTime asOfDate,
            CancellationToken cancellationToken)
        {
            var conn = _context.Database.GetDbConnection();
            bool opened = false;
            if (conn.State != ConnectionState.Open)
            {
                await conn.OpenAsync(cancellationToken);
                opened = true;
            }

            try
            {
                bool hasLegacyChargeCode = false;
                using (var colCmd = conn.CreateCommand())
                {
                    colCmd.CommandText = @"
                        SELECT COUNT(*)
                        FROM information_schema.COLUMNS
                        WHERE TABLE_SCHEMA = DATABASE()
                          AND TABLE_NAME = 'logistics_tax_charge_configs'
                          AND COLUMN_NAME = 'ChargeCode'";
                    hasLegacyChargeCode = Convert.ToInt32(await colCmd.ExecuteScalarAsync(cancellationToken)) > 0;
                }

                using var cmd = conn.CreateCommand();
                if (hasLegacyChargeCode)
                {
                    cmd.CommandText = @"
                        SELECT Id, ChargeCode, ChargeName, ChargeCategory, CalculationType, RateValue
                        FROM logistics_tax_charge_configs
                        WHERE OrganizationId = @orgId
                          AND IsDeleted = 0
                          AND IsActive = 1
                          AND EffectiveFrom <= @asOf
                          AND (EffectiveTo IS NULL OR EffectiveTo >= @asOf)
                        ORDER BY Id";
                    AddParameter(cmd, "@orgId", organizationId);
                    AddParameter(cmd, "@asOf", asOfDate);
                }
                else
                {
                    cmd.CommandText = @"
                        SELECT Id, Code, Name, ChargeType, CalculationMode, RateValue
                        FROM logistics_tax_charge_configs
                        WHERE OrganizationId = @orgId
                          AND IsDeleted = 0
                          AND IsActive = 1
                        ORDER BY Id";
                    AddParameter(cmd, "@orgId", organizationId);
                }

                var result = new List<BillingTaxConfigSnapshot>();
                using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    result.Add(new BillingTaxConfigSnapshot
                    {
                        Id = reader.GetInt32(0),
                        Code = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                        Name = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                        ChargeType = reader.IsDBNull(3) ? "TAX" : reader.GetString(3),
                        CalculationMode = reader.IsDBNull(4) ? "PERCENTAGE" : reader.GetString(4),
                        RateValue = reader.IsDBNull(5) ? 0m : reader.GetDecimal(5)
                    });
                }

                return result;
            }
            finally
            {
                if (opened && conn.State == ConnectionState.Open)
                {
                    await conn.CloseAsync();
                }
            }
        }

        public async Task<string> GenerateNextNumberAsync(
            int organizationId,
            string sequenceKey,
            string defaultPrefix,
            string dateFormat = "YYYYMM",
            string resetPeriod = "YEARLY",
            CancellationToken cancellationToken = default)
        {
            var key = sequenceKey.Trim().ToUpperInvariant();
            var now = DateTime.UtcNow;

            if (_context.Database.IsMySql())
            {
                return await GenerateMySqlSequenceAsync(organizationId, key, defaultPrefix, dateFormat, resetPeriod, now, cancellationToken);
            }

            // SQLite / non-MySQL relational path using NumberSequence entity cleanly
            var seq = await _context.LogisticsNumberSequences
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.SequenceKey == key, cancellationToken);

            if (seq == null)
            {
                seq = new NumberSequence
                {
                    OrganizationId = organizationId,
                    SequenceKey = key,
                    Prefix = defaultPrefix,
                    DateFormat = dateFormat,
                    PaddingLength = 5,
                    CurrentNumber = 0,
                    ResetPeriod = resetPeriod,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _context.LogisticsNumberSequences.Add(seq);
            }

            var currentPeriodKey = GetResetPeriodKey(seq.ResetPeriod, now);
            if (!string.Equals(seq.ResetPeriod, "NEVER", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(seq.LastResetPeriodKey, currentPeriodKey, StringComparison.OrdinalIgnoreCase))
            {
                seq.CurrentNumber = 1;
                seq.LastResetPeriodKey = currentPeriodKey;
            }
            else
            {
                seq.CurrentNumber += 1;
                if (string.IsNullOrWhiteSpace(seq.LastResetPeriodKey))
                {
                    seq.LastResetPeriodKey = currentPeriodKey;
                }
            }

            seq.UpdatedAt = now;
            await _context.SaveChangesAsync(cancellationToken);
            return FormatCode(seq.Prefix, seq.DateFormat, seq.PaddingLength, seq.CurrentNumber, now);
        }

        private async Task<string> GenerateMySqlSequenceAsync(
            int organizationId,
            string key,
            string defaultPrefix,
            string dateFormat,
            string resetPeriod,
            DateTime now,
            CancellationToken cancellationToken)
        {
            var conn = _context.Database.GetDbConnection();
            bool opened = false;
            if (conn.State != ConnectionState.Open)
            {
                await conn.OpenAsync(cancellationToken);
                opened = true;
            }

            var dbTx = _context.Database.CurrentTransaction?.GetDbTransaction();

            try
            {
                int? seqId = null;
                string prefix = defaultPrefix;
                string df = dateFormat;
                int padding = 5;
                long currentNum = 0;
                string rp = resetPeriod;
                string? lastResetKey = null;

                using (var selectCmd = conn.CreateCommand())
                {
                    selectCmd.Transaction = dbTx;
                    selectCmd.CommandText = @"
                        SELECT Id, Prefix, DateFormat, PaddingLength, CurrentNumber, ResetPeriod, LastResetPeriodKey
                        FROM logistics_number_sequences
                        WHERE OrganizationId = @orgId AND SequenceKey = @key
                        LIMIT 1 FOR UPDATE";
                    AddParameter(selectCmd, "@orgId", organizationId);
                    AddParameter(selectCmd, "@key", key);

                    using var reader = await selectCmd.ExecuteReaderAsync(cancellationToken);
                    if (await reader.ReadAsync(cancellationToken))
                    {
                        seqId = reader.GetInt32(0);
                        prefix = reader.GetString(1);
                        df = reader.GetString(2);
                        padding = reader.GetInt32(3);
                        currentNum = reader.GetInt64(4);
                        rp = reader.GetString(5);
                        lastResetKey = reader.IsDBNull(6) ? null : reader.GetString(6);
                    }
                }

                var currentPeriodKey = GetResetPeriodKey(rp, now);
                long nextNumber;
                string? updatedResetKey = lastResetKey;

                if (!string.Equals(rp, "NEVER", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(lastResetKey, currentPeriodKey, StringComparison.OrdinalIgnoreCase))
                {
                    nextNumber = 1;
                    updatedResetKey = currentPeriodKey;
                }
                else
                {
                    nextNumber = currentNum + 1;
                    if (string.IsNullOrWhiteSpace(updatedResetKey))
                    {
                        updatedResetKey = currentPeriodKey;
                    }
                }

                if (seqId.HasValue)
                {
                    using var updateCmd = conn.CreateCommand();
                    updateCmd.Transaction = dbTx;
                    updateCmd.CommandText = @"
                        UPDATE logistics_number_sequences
                        SET CurrentNumber = @num, LastResetPeriodKey = @resetKey, UpdatedAt = @now
                        WHERE Id = @id";
                    AddParameter(updateCmd, "@num", nextNumber);
                    AddParameter(updateCmd, "@resetKey", (object?)updatedResetKey ?? DBNull.Value);
                    AddParameter(updateCmd, "@now", now);
                    AddParameter(updateCmd, "@id", seqId.Value);
                    await updateCmd.ExecuteNonQueryAsync(cancellationToken);
                }
                else
                {
                    using var insertCmd = conn.CreateCommand();
                    insertCmd.Transaction = dbTx;
                    insertCmd.CommandText = @"
                        INSERT INTO logistics_number_sequences
                            (OrganizationId, SequenceKey, Prefix, DateFormat, CurrentNumber, PaddingLength, ResetPeriod, LastResetPeriodKey, IsActive, CreatedAt, UpdatedAt)
                        VALUES
                            (@orgId, @key, @prefix, @df, @num, @pad, @rp, @resetKey, 1, @now, @now)";
                    AddParameter(insertCmd, "@orgId", organizationId);
                    AddParameter(insertCmd, "@key", key);
                    AddParameter(insertCmd, "@prefix", prefix);
                    AddParameter(insertCmd, "@df", df);
                    AddParameter(insertCmd, "@num", nextNumber);
                    AddParameter(insertCmd, "@pad", padding);
                    AddParameter(insertCmd, "@rp", rp);
                    AddParameter(insertCmd, "@resetKey", (object?)updatedResetKey ?? DBNull.Value);
                    AddParameter(insertCmd, "@now", now);
                    await insertCmd.ExecuteNonQueryAsync(cancellationToken);
                }

                return FormatCode(prefix, df, padding, nextNumber, now);
            }
            finally
            {
                if (opened && conn.State == ConnectionState.Open)
                {
                    await conn.CloseAsync();
                }
            }
        }

        public static (decimal netAmount, decimal paidAmount, decimal outstandingAmount, decimal creditTotal, decimal debitTotal, string paymentStatus)
            ComputeInvoiceBalances(
                LogisticsInvoice invoice,
                IEnumerable<LogisticsInvoiceAdjustment> adjustments,
                IEnumerable<LogisticsInvoicePayment> invoicePayments)
        {
            var postedAdjs = adjustments
                .Where(a => !a.IsDeleted && a.ApprovalStatus == "APPROVED")
                .ToList();

            decimal creditTotal = postedAdjs
                .Where(a => a.AdjustmentType == "CREDIT_NOTE" || a.AdjustmentType == "DISCOUNT" || a.AdjustmentType == "WRITE_OFF")
                .Sum(a => a.Amount);

            decimal debitTotal = postedAdjs
                .Where(a => a.AdjustmentType == "DEBIT_NOTE")
                .Sum(a => a.Amount);

            decimal netAmount = Math.Round(Math.Max(0m, invoice.TotalAmount - creditTotal + debitTotal), 2, MidpointRounding.AwayFromZero);

            var validPayments = invoicePayments
                .Where(p => !p.IsDeleted && ValidInvoicePaymentStatuses.Contains(p.PaymentStatus))
                .ToList();

            // Deduplicate by non-empty ExternalTransactionRef just like LogisticsReportRepository
            decimal paidAmount = 0m;
            var seenRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in validPayments.OrderBy(p => p.Id))
            {
                if (!string.IsNullOrWhiteSpace(p.ExternalTransactionRef))
                {
                    if (!seenRefs.Add(p.ExternalTransactionRef.Trim()))
                    {
                        continue;
                    }
                }

                paidAmount += p.Amount;
            }

            paidAmount = Math.Round(paidAmount, 2, MidpointRounding.AwayFromZero);
            decimal outstanding = Math.Round(Math.Max(0m, netAmount - paidAmount), 2, MidpointRounding.AwayFromZero);

            string paymentStatus;
            if (invoice.InvoiceStatus == "CANCELLED")
            {
                paymentStatus = "CANCELLED";
            }
            else if (invoice.InvoiceStatus == "VOID")
            {
                paymentStatus = "VOID";
            }
            else if (outstanding <= 0m && (paidAmount > 0m || netAmount == 0m && creditTotal > 0m))
            {
                paymentStatus = "PAID";
            }
            else if (paidAmount > 0m)
            {
                paymentStatus = "PARTIAL";
            }
            else if (invoice.DueDate.HasValue && invoice.DueDate.Value.Date < DateTime.UtcNow.Date && FinalizedInvoiceStatuses.Contains(invoice.InvoiceStatus))
            {
                paymentStatus = "OVERDUE";
            }
            else
            {
                paymentStatus = "UNPAID";
            }

            return (netAmount, paidAmount, outstanding, Math.Round(creditTotal, 2), Math.Round(debitTotal, 2), paymentStatus);
        }

        public async Task RecalculateAndPersistInvoiceFinancialsAsync(
            int organizationId,
            LogisticsInvoice invoice,
            CancellationToken cancellationToken = default)
        {
            var adjustments = await _context.LogisticsInvoiceAdjustments
                .Where(a => a.OrganizationId == organizationId && a.InvoiceId == invoice.Id && !a.IsDeleted)
                .ToListAsync(cancellationToken);

            var payments = await _context.LogisticsInvoicePayments
                .Where(p => p.OrganizationId == organizationId && p.InvoiceId == invoice.Id && !p.IsDeleted)
                .ToListAsync(cancellationToken);

            var (_, paidAmount, outstandingAmount, _, _, paymentStatus) = ComputeInvoiceBalances(invoice, adjustments, payments);
            invoice.PaidAmount = paidAmount;
            invoice.OutstandingAmount = outstandingAmount;
            invoice.PaymentStatus = paymentStatus;
            invoice.UpdatedAt = DateTime.UtcNow;
        }

        public async Task LogBillingAuditAsync(
            int organizationId,
            string entityType,
            int entityId,
            string? entityNumber,
            string action,
            string? previousStatus,
            string? newStatus,
            string actor,
            string? remarks = null,
            object? payload = null,
            ClaimsPrincipal? user = null,
            CancellationToken cancellationToken = default)
        {
            var log = new LogisticsBillingAuditLog
            {
                OrganizationId = organizationId,
                EntityType = entityType,
                EntityId = entityId,
                EntityNumber = entityNumber,
                Action = action,
                PreviousStatus = previousStatus,
                NewStatus = newStatus,
                Actor = actor,
                OccurredAt = DateTime.UtcNow,
                Remarks = remarks,
                PayloadJson = payload == null ? null : JsonSerializer.Serialize(payload),
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsBillingAuditLogs.Add(log);

            if (_auditLogService != null)
            {
                await _auditLogService.LogActionAsync(
                    action,
                    "FreightAndBilling",
                    entityType,
                    entityId.ToString(),
                    $"{entityType} {entityNumber ?? entityId.ToString()}: {action} ({previousStatus ?? "-"} -> {newStatus ?? "-"})",
                    previousStatus == null ? null : new { Status = previousStatus },
                    payload ?? (newStatus == null ? null : new { Status = newStatus }),
                    200,
                    user: user);
            }
        }

        private static string GetResetPeriodKey(string resetPeriod, DateTime utcNow)
        {
            return resetPeriod.ToUpperInvariant() switch
            {
                "MONTHLY" => utcNow.ToString("yyyyMM"),
                "YEARLY" => utcNow.ToString("yyyy"),
                _ => "ALL"
            };
        }

        private static string FormatCode(string prefix, string dateFormat, int paddingLength, long number, DateTime utcNow)
        {
            var datePart = dateFormat.ToUpperInvariant() switch
            {
                "YYYYMMDD" => utcNow.ToString("yyyyMMdd"),
                "YYYYMM" => utcNow.ToString("yyyyMM"),
                _ => string.Empty
            };

            var padded = number.ToString().PadLeft(Math.Clamp(paddingLength, 1, 10), '0');
            if (string.IsNullOrEmpty(datePart))
            {
                return $"{prefix}{padded}";
            }

            var cleanPrefix = prefix.EndsWith("-") ? prefix : $"{prefix}-";
            return $"{cleanPrefix}{datePart}-{padded}";
        }

        private static void AddParameter(DbCommand cmd, string name, object value)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value;
            cmd.Parameters.Add(p);
        }
    }
}
