using System.Globalization;
using System.Security.Claims;
using System.Text;
using ClosedXML.Excel;
using EmployeeManagementSystem.DTOs.Logistics;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class LogisticsExpensesExportService : ILogisticsExpensesExportService
    {
        public const int MaxExcelOrCsvRows = 10_000;
        public const int MaxPdfRows = 2_500;

        private const string ExcelMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string CsvMime = "text/csv; charset=utf-8";
        private const string PdfMime = "application/pdf";

        private enum ColKind { Text, Int, Currency, Percent, Date }
        private sealed record ExportCol(string Header, ColKind Kind, float Width = 1f);

        private sealed class ReportTable
        {
            public string FileKey { get; init; } = string.Empty;
            public string Title { get; init; } = string.Empty;
            public List<ExportCol> Columns { get; init; } = new();
            public List<object?[]> Rows { get; init; } = new();
            public int TotalRecords { get; init; }
        }

        private readonly ILogisticsExpensesSettlementsService _service;

        public LogisticsExpensesExportService(ILogisticsExpensesSettlementsService service)
        {
            _service = service;
        }

        public async Task<ExpenseExportResult> ExportSettlementStatementPdfAsync(
            ClaimsPrincipal user, int settlementId, CancellationToken ct = default)
        {
            var breakdown = await _service.GetSettlementStatementAsync(user, settlementId, ct);
            var s = breakdown.Summary;

            var pdf = Document.Create(c =>
            {
                c.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Text("DRIVER TRIP EXPENSE & SETTLEMENT STATEMENT").FontSize(14).Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Text($"Settlement #: {s.SettlementNumber}  |  Status: {s.SettlementStatus}  |  Payment: {s.PaymentStatus}");
                        col.Item().Text($"Driver: {s.DriverName}  |  Trip: {s.TripNumber ?? "-"}  |  Vehicle: {s.VehicleNumber ?? "-"}  |  Date: {s.SettlementDate:yyyy-MM-dd}");
                        col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    });

                    page.Content().PaddingVertical(10).Column(col =>
                    {
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(cols => { cols.RelativeColumn(1.2f); cols.RelativeColumn(3f); cols.RelativeColumn(1f); cols.RelativeColumn(1f); });
                            t.Header(h =>
                            {
                                h.Cell().Background("#1E3A5F").Padding(4).Text("Type").FontColor(Colors.White).Bold();
                                h.Cell().Background("#1E3A5F").Padding(4).Text("Description").FontColor(Colors.White).Bold();
                                h.Cell().Background("#1E3A5F").Padding(4).Text("Debit (-)").FontColor(Colors.White).Bold();
                                h.Cell().Background("#1E3A5F").Padding(4).Text("Credit (+)").FontColor(Colors.White).Bold();
                            });

                            foreach (var d in s.Details)
                            {
                                t.Cell().BorderBottom(0.5f).Padding(3).Text(d.DetailType);
                                t.Cell().BorderBottom(0.5f).Padding(3).Text(d.Description);
                                t.Cell().BorderBottom(0.5f).Padding(3).AlignRight().Text($"{d.DebitAmount:N2}");
                                t.Cell().BorderBottom(0.5f).Padding(3).AlignRight().Text($"{d.CreditAmount:N2}");
                            }
                        });

                        col.Item().PaddingTop(12).Width(280).AlignRight().Table(sum =>
                        {
                            sum.ColumnsDefinition(cols => { cols.RelativeColumn(); cols.ConstantColumn(100); });
                            void Row(string lbl, decimal val, bool bold = false)
                            {
                                var a = sum.Cell().Padding(3).Text(lbl);
                                var b = sum.Cell().Padding(3).AlignRight().Text($"{s.CurrencyCode} {val:N2}");
                                if (bold) { a.Bold(); b.Bold(); }
                            }
                            Row("Approved Driver-Paid Expenses:", s.TotalApprovedExpenses);
                            Row("Company-Paid Expenses (Info):", s.CompanyPaidExpenses);
                            Row("Advances Issued:", s.TotalAdvancesIssued);
                            Row("Advance Adjustments (Memo):", s.TotalAdvanceAdjustments);
                            Row("Additional Payables:", s.AdditionalPayables);
                            Row("Other Recoveries:", s.OtherRecoveries);
                            Row("Net Payable to Driver:", s.NetPayable, true);
                            Row("Net Recoverable from Driver:", s.NetRecoverable, true);
                            Row("Paid / Recovered:", s.NetPayable > 0m ? s.PaidAmount : s.RecoveredAmount);
                            Row("Outstanding Balance:", s.NetPayable > 0m ? s.OutstandingPayable : s.OutstandingRecoverable, true);
                        });
                    });

                    page.Footer().AlignRight().Text(x =>
                    {
                        x.Span("Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages();
                    });
                });
            }).GeneratePdf();

            return new ExpenseExportResult
            {
                Content = pdf,
                ContentType = PdfMime,
                FileName = $"settlement-{SanitizeFileSegment(s.SettlementNumber)}.pdf"
            };
        }

        public async Task<ExpenseExportResult> ExportReportAsync(
            ClaimsPrincipal user,
            string reportKey,
            LogisticsExpenseQueryDto query,
            CancellationToken ct = default)
        {
            var fullQuery = CloneForExport(query, MaxExcelOrCsvRows);
            var key = reportKey.Trim().ToLowerInvariant();
            ReportTable table = key switch
            {
                "trip-expenses" => await BuildTripExpenseTableAsync(user, fullQuery, ct),
                "driver-expenses" => await BuildDriverExpenseTableAsync(user, fullQuery, ct),
                "categories" => await BuildCategoryTableAsync(user, fullQuery, ct),
                "pending-approvals" => await BuildPendingApprovalTableAsync(user, fullQuery, ct),
                "driver-advances" => await BuildAdvanceTableAsync(user, fullQuery, ct),
                "advance-utilization" => await BuildAdvanceUtilizationTableAsync(user, fullQuery, ct),
                "settlements" => await BuildSettlementTableAsync(user, fullQuery, "Driver Settlement Report", false, false, ct),
                "driver-payable" => await BuildSettlementTableAsync(user, fullQuery, "Driver Payable Report", true, false, ct),
                "driver-recoverable" => await BuildSettlementTableAsync(user, fullQuery, "Driver Recoverable Report", false, true, ct),
                "settlement-payments" => await BuildPaymentTableAsync(user, fullQuery, ct),
                "branch-expenses" => await BuildBranchExpenseTableAsync(user, fullQuery, ct),
                "monthly-expenses" => await BuildMonthlyExpenseTableAsync(user, fullQuery, ct),
                _ => throw new InvalidOperationException($"Unsupported export report '{reportKey}'.")
            };

            var fmt = (query.Export ?? "excel").Trim().ToLowerInvariant();
            return fmt switch
            {
                "pdf" => RenderPdf(table),
                "csv" => RenderCsv(table),
                "excel" or "xlsx" => RenderExcel(table),
                _ => throw new InvalidOperationException($"Unsupported export format '{query.Export}'.")
            };
        }

        private async Task<ReportTable> BuildTripExpenseTableAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto q, CancellationToken ct)
        {
            var p = await _service.GetTripExpenseReportAsync(user, q, ct);
            return new ReportTable
            {
                FileKey = "trip-expenses",
                Title = "Trip Expense Report",
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Expense #", ColKind.Text), new("Date", ColKind.Date), new("Trip #", ColKind.Text), new("Driver", ColKind.Text, 1.4f), new("Category", ColKind.Text), new("Paid By", ColKind.Text), new("Amount", ColKind.Currency), new("Tax", ColKind.Currency), new("Total", ColKind.Currency), new("Approval", ColKind.Text), new("Settlement", ColKind.Text) },
                Rows = p.Data.Select(x => new object?[] { x.ExpenseNumber, x.ExpenseDate, x.TripNumber, x.DriverName ?? "-", x.ExpenseCategory, x.PaidBy, x.Amount, x.TaxAmount, x.TotalAmount, x.ApprovalStatus, x.SettlementStatus }).ToList()
            };
        }

        private async Task<ReportTable> BuildDriverExpenseTableAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto q, CancellationToken ct)
        {
            var p = await _service.GetDriverExpenseReportAsync(user, q, ct);
            return new ReportTable
            {
                FileKey = "driver-expenses",
                Title = "Driver Expense Report",
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Driver", ColKind.Text, 1.6f), new("Count", ColKind.Int), new("Driver-Paid", ColKind.Currency), new("Company-Paid", ColKind.Currency), new("Total", ColKind.Currency), new("Approved", ColKind.Currency), new("Pending", ColKind.Currency) },
                Rows = p.Data.Select(x => new object?[] { x.DriverName, x.ExpenseCount, x.DriverPaidAmount, x.CompanyPaidAmount, x.TotalExpenseAmount, x.ApprovedAmount, x.PendingAmount }).ToList()
            };
        }

        private async Task<ReportTable> BuildCategoryTableAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto q, CancellationToken ct)
        {
            var p = await _service.GetExpenseCategoryReportAsync(user, q, ct);
            return new ReportTable
            {
                FileKey = "expense-categories",
                Title = "Expense Category Report",
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Type", ColKind.Text), new("Category", ColKind.Text, 1.5f), new("Count", ColKind.Int), new("Base", ColKind.Currency), new("Tax", ColKind.Currency), new("Total", ColKind.Currency) },
                Rows = p.Data.Select(x => new object?[] { x.ExpenseType, x.CategoryName, x.ExpenseCount, x.BaseAmount, x.TaxAmount, x.TotalAmount }).ToList()
            };
        }

        private async Task<ReportTable> BuildPendingApprovalTableAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto q, CancellationToken ct)
        {
            var p = await _service.GetPendingExpenseApprovalReportAsync(user, q, ct);
            return new ReportTable
            {
                FileKey = "pending-expense-approvals",
                Title = "Pending Expense Approval Report",
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Expense #", ColKind.Text), new("Date", ColKind.Date), new("Trip #", ColKind.Text), new("Driver", ColKind.Text, 1.4f), new("Category", ColKind.Text), new("Total", ColKind.Currency), new("Status", ColKind.Text) },
                Rows = p.Data.Select(x => new object?[] { x.ExpenseNumber, x.ExpenseDate, x.TripNumber, x.DriverName ?? "-", x.ExpenseCategory, x.TotalAmount, x.ApprovalStatus }).ToList()
            };
        }

        private async Task<ReportTable> BuildAdvanceTableAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto q, CancellationToken ct)
        {
            var p = await _service.GetDriverAdvanceReportAsync(user, q, ct);
            return new ReportTable
            {
                FileKey = "driver-advances",
                Title = "Driver Advance Report",
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Advance #", ColKind.Text), new("Date", ColKind.Date), new("Driver", ColKind.Text, 1.5f), new("Trip #", ColKind.Text), new("Requested", ColKind.Currency), new("Approved", ColKind.Currency), new("Issued", ColKind.Currency), new("Adjusted", ColKind.Currency), new("Balance", ColKind.Currency), new("Status", ColKind.Text) },
                Rows = p.Data.Select(x => new object?[] { x.AdvanceNumber, x.AdvanceDate, x.DriverName, x.TripNumber ?? "-", x.RequestedAmount, x.ApprovedAmount, x.IssuedAmount, x.AdjustedAmount, x.AvailableBalance, x.Status }).ToList()
            };
        }

        private async Task<ReportTable> BuildAdvanceUtilizationTableAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto q, CancellationToken ct)
        {
            var p = await _service.GetAdvanceUtilizationReportAsync(user, q, ct);
            return new ReportTable
            {
                FileKey = "advance-utilization",
                Title = "Advance Utilization Report",
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Advance #", ColKind.Text), new("Date", ColKind.Date), new("Driver", ColKind.Text, 1.5f), new("Issued", ColKind.Currency), new("Adjusted", ColKind.Currency), new("Unused", ColKind.Currency), new("Util %", ColKind.Percent), new("Status", ColKind.Text) },
                Rows = p.Data.Select(x => new object?[] { x.AdvanceNumber, x.AdvanceDate, x.DriverName, x.IssuedAmount, x.AdjustedAmount, x.UnusedBalance, x.UtilizationPercentage, x.Status }).ToList()
            };
        }

        private async Task<ReportTable> BuildSettlementTableAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto q, string title, bool payableOnly, bool recoverableOnly, CancellationToken ct)
        {
            var p = payableOnly
                ? await _service.GetDriverPayableReportAsync(user, q, ct)
                : recoverableOnly
                    ? await _service.GetDriverRecoverableReportAsync(user, q, ct)
                    : await _service.GetDriverSettlementReportAsync(user, q, ct);

            return new ReportTable
            {
                FileKey = payableOnly ? "driver-payable" : recoverableOnly ? "driver-recoverable" : "driver-settlements",
                Title = title,
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Settlement #", ColKind.Text), new("Date", ColKind.Date), new("Driver", ColKind.Text, 1.4f), new("Trip #", ColKind.Text), new("Expenses", ColKind.Currency), new("Advances", ColKind.Currency), new("Net Payable", ColKind.Currency), new("Net Recoverable", ColKind.Currency), new("Status", ColKind.Text), new("Payment", ColKind.Text) },
                Rows = p.Data.Select(x => new object?[] { x.SettlementNumber, x.SettlementDate, x.DriverName, x.TripNumber ?? "-", x.TotalApprovedExpenses, x.TotalAdvancesIssued, x.NetPayable, x.NetRecoverable, x.SettlementStatus, x.PaymentStatus }).ToList()
            };
        }

        private async Task<ReportTable> BuildPaymentTableAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto q, CancellationToken ct)
        {
            var p = await _service.GetSettlementPaymentReportAsync(user, q, ct);
            return new ReportTable
            {
                FileKey = "settlement-payments",
                Title = "Settlement Payment Report",
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Payment #", ColKind.Text), new("Date", ColKind.Date), new("Settlement #", ColKind.Text), new("Driver", ColKind.Text, 1.4f), new("Type", ColKind.Text), new("Mode", ColKind.Text), new("Amount", ColKind.Currency), new("Status", ColKind.Text) },
                Rows = p.Data.Select(x => new object?[] { x.PaymentNumber, x.PaymentDate, x.SettlementNumber, x.DriverName, x.PaymentType, x.PaymentMode, x.Amount, x.Status }).ToList()
            };
        }

        private async Task<ReportTable> BuildBranchExpenseTableAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto q, CancellationToken ct)
        {
            var p = await _service.GetBranchExpenseReportAsync(user, q, ct);
            return new ReportTable
            {
                FileKey = "branch-expenses",
                Title = "Branch-Wise Expense Report",
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Branch", ColKind.Text, 1.5f), new("Count", ColKind.Int), new("Total Expenses", ColKind.Currency), new("Approved", ColKind.Currency), new("Advances Issued", ColKind.Currency), new("Settlement Payable", ColKind.Currency) },
                Rows = p.Data.Select(x => new object?[] { x.BranchName, x.ExpenseCount, x.TotalExpenses, x.ApprovedExpenses, x.AdvancesIssued, x.SettlementNetPayable }).ToList()
            };
        }

        private async Task<ReportTable> BuildMonthlyExpenseTableAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto q, CancellationToken ct)
        {
            var p = await _service.GetMonthlyExpenseReportAsync(user, q, ct);
            return new ReportTable
            {
                FileKey = "monthly-expenses",
                Title = "Monthly Expense Summary Report",
                TotalRecords = p.Pagination.TotalRecords,
                Columns = new() { new("Period", ColKind.Text), new("Count", ColKind.Int), new("Total Expenses", ColKind.Currency), new("Approved", ColKind.Currency), new("Advances Issued", ColKind.Currency), new("Payable", ColKind.Currency), new("Recoverable", ColKind.Currency) },
                Rows = p.Data.Select(x => new object?[] { x.Period, x.ExpenseCount, x.TotalExpenses, x.ApprovedExpenses, x.AdvancesIssued, x.SettlementsPayable, x.SettlementsRecoverable }).ToList()
            };
        }

        // ================= RENDERERS =================

        private static ExpenseExportResult RenderExcel(ReportTable table)
        {
            using var wb = new XLWorkbook();
            var sheetName = table.Title.Length > 31 ? table.Title[..31] : table.Title;
            var ws = wb.Worksheets.Add(sheetName);
            int cols = Math.Max(1, table.Columns.Count);

            ws.Cell(1, 1).Value = table.Title;
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Range(1, 1, 1, cols).Merge();

            ws.Cell(2, 1).Value = $"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} | Records: {table.TotalRecords}";
            ws.Range(2, 1, 2, cols).Merge();

            for (int c = 0; c < table.Columns.Count; c++)
            {
                var cell = ws.Cell(4, c + 1);
                cell.Value = table.Columns[c].Header;
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A5F");
            }

            if (table.Rows.Count == 0)
            {
                ws.Cell(5, 1).Value = "No records found.";
                ws.Range(5, 1, 5, cols).Merge();
            }
            else
            {
                for (int r = 0; r < table.Rows.Count; r++)
                {
                    for (int c = 0; c < table.Columns.Count; c++)
                    {
                        var val = table.Rows[r][c];
                        var cell = ws.Cell(5 + r, c + 1);
                        if (val == null) { cell.Value = string.Empty; continue; }
                        switch (table.Columns[c].Kind)
                        {
                            case ColKind.Int: cell.Value = Convert.ToInt64(val, CultureInfo.InvariantCulture); break;
                            case ColKind.Currency:
                            case ColKind.Percent:
                                cell.Value = Convert.ToDecimal(val, CultureInfo.InvariantCulture);
                                cell.Style.NumberFormat.Format = "#,##0.00";
                                break;
                            case ColKind.Date when val is DateTime dt:
                                cell.Value = dt;
                                cell.Style.DateFormat.Format = "yyyy-mm-dd";
                                break;
                            default:
                                cell.Value = SanitizeSpreadsheetText(val.ToString());
                                break;
                        }
                    }
                }
            }

            ws.Columns().AdjustToContents(10, 45);
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return new ExpenseExportResult
            {
                Content = ms.ToArray(),
                ContentType = ExcelMime,
                FileName = $"{table.FileKey}-{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx"
            };
        }

        private static ExpenseExportResult RenderCsv(ReportTable table)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", table.Columns.Select(c => EscapeCsv(c.Header))));
            foreach (var r in table.Rows)
            {
                var cells = new string[table.Columns.Count];
                for (int i = 0; i < table.Columns.Count; i++)
                {
                    cells[i] = EscapeCsv(FormatText(r[i], table.Columns[i].Kind));
                }
                sb.AppendLine(string.Join(",", cells));
            }
            var preamble = Encoding.UTF8.GetPreamble();
            var body = Encoding.UTF8.GetBytes(sb.ToString());
            var result = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);

            return new ExpenseExportResult
            {
                Content = result,
                ContentType = CsvMime,
                FileName = $"{table.FileKey}-{DateTime.UtcNow:yyyyMMddHHmmss}.csv"
            };
        }

        private static ExpenseExportResult RenderPdf(ReportTable table)
        {
            var capped = table.Rows.Take(MaxPdfRows).ToList();
            var bytes = Document.Create(c =>
            {
                c.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(20);
                    page.DefaultTextStyle(x => x.FontSize(8));

                    page.Header().Column(col =>
                    {
                        col.Item().Text(table.Title).FontSize(13).Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Text($"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}  |  Records: {table.TotalRecords}").FontSize(8);
                        col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    });

                    page.Content().PaddingVertical(8).Table(t =>
                    {
                        t.ColumnsDefinition(cols => { foreach (var colDef in table.Columns) cols.RelativeColumn(colDef.Width); });
                        t.Header(h => { foreach (var colDef in table.Columns) h.Cell().Background("#1E3A5F").Padding(4).Text(colDef.Header).FontColor(Colors.White).Bold().FontSize(7.5f); });

                        if (capped.Count == 0)
                        {
                            t.Cell().ColumnSpan((uint)table.Columns.Count).Padding(8).Text("No records matched the filters.").Italic();
                        }
                        else
                        {
                            foreach (var r in capped)
                            {
                                for (int idx = 0; idx < table.Columns.Count; idx++)
                                {
                                    var kind = table.Columns[idx].Kind;
                                    var cell = t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3);
                                    var txt = FormatText(r[idx], kind);
                                    if (kind is ColKind.Int or ColKind.Currency or ColKind.Percent) cell.AlignRight().Text(txt);
                                    else cell.Text(txt);
                                }
                            }
                        }
                    });

                    page.Footer().AlignRight().Text(x => { x.Span("Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages(); });
                });
            }).GeneratePdf();

            return new ExpenseExportResult
            {
                Content = bytes,
                ContentType = PdfMime,
                FileName = $"{table.FileKey}-{DateTime.UtcNow:yyyyMMddHHmmss}.pdf"
            };
        }

        private static string FormatText(object? val, ColKind kind)
        {
            if (val == null) return "-";
            return kind switch
            {
                ColKind.Int => string.Format(CultureInfo.InvariantCulture, "{0:N0}", Convert.ToInt64(val, CultureInfo.InvariantCulture)),
                ColKind.Currency or ColKind.Percent => string.Format(CultureInfo.InvariantCulture, "{0:N2}", Convert.ToDecimal(val, CultureInfo.InvariantCulture)),
                ColKind.Date when val is DateTime dt => dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                _ => val.ToString() ?? "-"
            };
        }

        public static string SanitizeSpreadsheetText(string? input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            var trimmed = input.TrimStart();
            if (trimmed.Length > 0 && (trimmed[0] == '=' || trimmed[0] == '+' || trimmed[0] == '-' || trimmed[0] == '@' || trimmed[0] == '\t' || trimmed[0] == '\r'))
                return "'" + input;
            return input;
        }

        private static string EscapeCsv(string? val)
        {
            var safe = SanitizeSpreadsheetText(val);
            if (safe.Contains(',') || safe.Contains('"') || safe.Contains('\n') || safe.Contains('\r'))
                return $"\"{safe.Replace("\"", "\"\"")}\"";
            return safe;
        }

        private static LogisticsExpenseQueryDto CloneForExport(LogisticsExpenseQueryDto src, int cap) => new()
        {
            Page = 1, PageSize = cap, Search = src.Search, SortBy = src.SortBy, SortOrder = src.SortOrder,
            FromDate = src.FromDate, ToDate = src.ToDate, BranchId = src.BranchId, TripId = src.TripId,
            DriverId = src.DriverId, VehicleId = src.VehicleId, Status = src.Status, Category = src.Category, Export = src.Export
        };

        private static string SanitizeFileSegment(string value)
        {
            var cleaned = new string(value.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-').ToArray());
            return string.IsNullOrWhiteSpace(cleaned) ? "statement" : cleaned;
        }
    }
}
