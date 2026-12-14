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
    public class LogisticsDashboardExportService : ILogisticsDashboardExportService
    {
        public const int MaxExcelOrCsvRows = 10_000;
        public const int MaxPdfRows = 2_500;

        private const string ExcelMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string CsvMime = "text/csv; charset=utf-8";
        private const string PdfMime = "application/pdf";

        private enum ColKind { Text, Int, Decimal, Percent, DateTime }
        private sealed record ExportCol(string Header, ColKind Kind, float Width = 1f);

        private sealed class ExportTable
        {
            public string FileKey { get; init; } = string.Empty;
            public string Title { get; init; } = string.Empty;
            public List<ExportCol> Columns { get; init; } = new();
            public List<object?[]> Rows { get; init; } = new();
            public int TotalRecords { get; init; }
        }

        private readonly ILogisticsDashboardService _dashboardService;

        public LogisticsDashboardExportService(ILogisticsDashboardService dashboardService)
        {
            _dashboardService = dashboardService;
        }

        public async Task<DashboardExportResult> ExportAsync(
            ClaimsPrincipal user,
            string reportType,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(reportType))
                throw new ArgumentException("reportType is required.");

            var fmt = (filter.Format ?? "excel").Trim().ToLowerInvariant();
            int rowCap = fmt == "pdf" ? MaxPdfRows : MaxExcelOrCsvRows;
            var exportFilter = CloneForExport(filter, rowCap);

            var key = reportType.Trim().ToLowerInvariant();
            ExportTable table = key switch
            {
                "kpis" or "kpi-summary" => await BuildKpiTableAsync(user, exportFilter, ct),
                "trips" or "trip-summary" => await BuildTripsTableAsync(user, exportFilter, ct),
                "dispatches" or "dispatch-summary" => await BuildDispatchesTableAsync(user, exportFilter, ct),
                "fleet" or "fleet-utilization" => await BuildFleetTableAsync(user, exportFilter, ct),
                "drivers" or "driver-utilization" => await BuildDriversTableAsync(user, exportFilter, ct),
                "deliveries" or "delivery-performance" => await BuildDeliveriesTableAsync(user, exportFilter, ct),
                "branches" or "branch-performance" => await BuildBranchesTableAsync(user, exportFilter, ct),
                "alerts" or "operational-alerts" => await BuildAlertsTableAsync(user, exportFilter, ct),
                _ => throw new ArgumentException($"Unsupported dashboard export reportType '{reportType}'. Supported: kpis, trips, dispatches, fleet, drivers, deliveries, branches, alerts.")
            };

            string periodText = BuildPeriodSummary(filter);
            return fmt switch
            {
                "excel" or "xlsx" => RenderExcel(table, periodText),
                "csv" => RenderCsv(table),
                "pdf" => RenderPdf(table, periodText),
                _ => throw new ArgumentException($"Unsupported export format '{filter.Format}'. Supported: excel, csv, pdf.")
            };
        }

        private async Task<ExportTable> BuildKpiTableAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct)
        {
            var k = await _dashboardService.GetAllKpisAsync(user, filter, ct);
            var rows = new List<object?[]>();

            void Add(string category, string name, DashboardKpiMetricDto m) =>
                rows.Add(new object?[]
                {
                    category,
                    name,
                    m.IsAvailable ? m.Value : null,
                    m.PreviousValue,
                    m.ChangePercentage,
                    m.Unit,
                    m.IsAvailable ? "Available" : (m.UnavailableReason ?? "Unavailable"),
                    m.Formula ?? string.Empty
                });

            Add("Trips", "Total Trips", k.Trips.TotalTrips);
            Add("Trips", "Trips Created Today", k.Trips.TripsCreatedToday);
            Add("Trips", "Active Trips", k.Trips.ActiveTrips);
            Add("Trips", "Pending Trips", k.Trips.PendingTrips);
            Add("Trips", "Completed Trips", k.Trips.CompletedTrips);
            Add("Trips", "Delayed Trips", k.Trips.DelayedTrips);
            Add("Dispatches", "Total Dispatches", k.Dispatches.TotalDispatches);
            Add("Dispatches", "Pending Dispatches", k.Dispatches.PendingDispatches);
            Add("Dispatches", "Active Dispatches", k.Dispatches.ActiveDispatches);
            Add("Dispatches", "Completed Dispatches", k.Dispatches.DispatchesCompleted);
            Add("Fleet", "Total Vehicles", k.Fleet.TotalVehicles);
            Add("Fleet", "Available Vehicles", k.Fleet.AvailableVehicles);
            Add("Fleet", "Vehicle Utilization %", k.Fleet.VehicleUtilizationPercentage);
            Add("Drivers", "Total Drivers", k.Drivers.TotalDrivers);
            Add("Drivers", "Available Drivers", k.Drivers.AvailableDrivers);
            Add("Deliveries", "Delivered Successfully", k.Deliveries.DeliveredSuccessfully);
            Add("Deliveries", "Delayed Deliveries", k.Deliveries.DelayedDeliveries);
            Add("Performance", "On-Time Dispatch %", k.Performance.OnTimeDispatchPercentage);
            Add("Performance", "On-Time Delivery %", k.Performance.OnTimeDeliveryPercentage);
            Add("Performance", "Average Trip Duration (Hrs)", k.Performance.AverageTripDurationHours);
            Add("Performance", "Average Delivery Delay (Min)", k.Performance.AverageDeliveryDelayMinutes);
            Add("Performance", "Trip Completion %", k.Performance.TripCompletionPercentage);
            Add("Performance", "Delivery Success %", k.Performance.DeliverySuccessPercentage);

            return new ExportTable
            {
                FileKey = "logistics-dashboard-kpis",
                Title = "Logistics Dashboard KPI Summary",
                TotalRecords = rows.Count,
                Columns = new()
                {
                    new("Category", ColKind.Text, 1f),
                    new("KPI", ColKind.Text, 1.5f),
                    new("Value", ColKind.Decimal, 0.9f),
                    new("Previous Value", ColKind.Decimal, 0.9f),
                    new("Change %", ColKind.Percent, 0.8f),
                    new("Unit", ColKind.Text, 0.7f),
                    new("Status", ColKind.Text, 1.2f),
                    new("Formula", ColKind.Text, 2.2f)
                },
                Rows = rows
            };
        }

        private async Task<ExportTable> BuildTripsTableAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct)
        {
            var paged = await _dashboardService.GetTripsListAsync(user, filter, "all", ct);
            return new ExportTable
            {
                FileKey = "logistics-dashboard-trips",
                Title = "Logistics Dashboard — Trip Summary",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new()
                {
                    new("Trip #", ColKind.Text),
                    new("Trip Date", ColKind.DateTime),
                    new("Branch", ColKind.Text),
                    new("Vehicle", ColKind.Text),
                    new("Driver", ColKind.Text),
                    new("Origin", ColKind.Text),
                    new("Destination", ColKind.Text),
                    new("Status", ColKind.Text),
                    new("Delayed", ColKind.Text),
                    new("Planned Km", ColKind.Decimal)
                },
                Rows = paged.Data.Select(x => new object?[]
                {
                    x.TripNumber, x.TripDate, x.BranchName ?? "-", x.VehicleNumber ?? "-",
                    x.DriverName ?? "-", x.OriginName ?? "-", x.DestinationName ?? "-",
                    x.TripStatus, x.IsDelayed ? "YES" : "NO", x.PlannedDistanceKm
                }).ToList()
            };
        }

        private async Task<ExportTable> BuildDispatchesTableAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct)
        {
            var paged = await _dashboardService.GetDispatchesListAsync(user, filter, "all", ct);
            return new ExportTable
            {
                FileKey = "logistics-dashboard-dispatches",
                Title = "Logistics Dashboard — Dispatch Summary",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new()
                {
                    new("Dispatch #", ColKind.Text),
                    new("Trip #", ColKind.Text),
                    new("Customer", ColKind.Text, 1.4f),
                    new("Branch", ColKind.Text),
                    new("Vehicle", ColKind.Text),
                    new("Driver", ColKind.Text),
                    new("Dispatch Status", ColKind.Text),
                    new("Delivery Status", ColKind.Text),
                    new("Dispatched At", ColKind.DateTime)
                },
                Rows = paged.Data.Select(x => new object?[]
                {
                    x.DispatchNumber, x.TripNumber ?? "-", x.CustomerName ?? "-", x.BranchName ?? "-",
                    x.VehicleNumber ?? "-", x.DriverName ?? "-", x.DispatchStatus, x.DeliveryStatus, x.DispatchedAt
                }).ToList()
            };
        }

        private async Task<ExportTable> BuildFleetTableAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct)
        {
            var paged = await _dashboardService.GetFleetUtilizationAsync(user, filter, ct);
            return new ExportTable
            {
                FileKey = "logistics-dashboard-fleet",
                Title = "Logistics Dashboard — Fleet Utilization",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new()
                {
                    new("Registration #", ColKind.Text, 1.2f),
                    new("Vehicle Type", ColKind.Text, 1.2f),
                    new("Current Status", ColKind.Text),
                    new("Trips In Period", ColKind.Int),
                    new("Completed Trips", ColKind.Int),
                    new("Distance (Km)", ColKind.Decimal),
                    new("Currently Utilized", ColKind.Text)
                },
                Rows = paged.Data.Select(x => new object?[]
                {
                    x.RegistrationNumber, x.VehicleTypeName ?? "-", x.CurrentStatus,
                    x.TotalTripsInPeriod, x.CompletedTripsInPeriod, x.TotalDistanceKm,
                    x.IsCurrentlyUtilized ? "YES" : "NO"
                }).ToList()
            };
        }

        private async Task<ExportTable> BuildDriversTableAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct)
        {
            var paged = await _dashboardService.GetDriversListAsync(user, filter, "all", ct);
            return new ExportTable
            {
                FileKey = "logistics-dashboard-drivers",
                Title = "Logistics Dashboard — Driver Utilization",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new()
                {
                    new("Driver Code", ColKind.Text),
                    new("Driver Name", ColKind.Text, 1.4f),
                    new("Employee ID", ColKind.Text),
                    new("Status", ColKind.Text),
                    new("Branch", ColKind.Text),
                    new("Assigned Vehicle", ColKind.Text),
                    new("Active Trip", ColKind.Text)
                },
                Rows = paged.Data.Select(x => new object?[]
                {
                    x.DriverCode, x.DriverName, x.EmployeeId, x.AvailabilityStatus,
                    x.BranchName ?? "-", x.AssignedVehicleNumber ?? "-", x.ActiveTripNumber ?? "-"
                }).ToList()
            };
        }

        private async Task<ExportTable> BuildDeliveriesTableAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct)
        {
            var paged = await _dashboardService.GetDeliveriesListAsync(user, filter, "all", ct);
            return new ExportTable
            {
                FileKey = "logistics-dashboard-deliveries",
                Title = "Logistics Dashboard — Delivery Performance",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new()
                {
                    new("Shipment #", ColKind.Text),
                    new("Customer", ColKind.Text, 1.3f),
                    new("Origin", ColKind.Text),
                    new("Destination", ColKind.Text),
                    new("Expected Delivery", ColKind.DateTime),
                    new("Actual Delivery", ColKind.DateTime),
                    new("Delivery Status", ColKind.Text),
                    new("Outcome", ColKind.Text),
                    new("Delay (Min)", ColKind.Int)
                },
                Rows = paged.Data.Select(x => new object?[]
                {
                    x.ShipmentNumber, x.CustomerName ?? "-", x.Origin ?? "-", x.Destination ?? "-",
                    x.ExpectedDeliveryDate, x.ActualDeliveryDate, x.DeliveryStatus,
                    x.DeliveryOutcome ?? "-", x.DelayMinutes
                }).ToList()
            };
        }

        private async Task<ExportTable> BuildBranchesTableAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct)
        {
            var items = await _dashboardService.GetBranchPerformanceAsync(user, filter, ct);
            return new ExportTable
            {
                FileKey = "logistics-dashboard-branches",
                Title = "Logistics Dashboard — Branch Performance",
                TotalRecords = items.Count,
                Columns = new()
                {
                    new("Branch", ColKind.Text, 1.3f),
                    new("Total Trips", ColKind.Int),
                    new("Active Trips", ColKind.Int),
                    new("Completed Trips", ColKind.Int),
                    new("Delayed Trips", ColKind.Int),
                    new("Dispatches", ColKind.Int),
                    new("Delivered", ColKind.Int),
                    new("On-Time %", ColKind.Percent),
                    new("Avail. Vehicles", ColKind.Int),
                    new("Avail. Drivers", ColKind.Int)
                },
                Rows = items.Select(x => new object?[]
                {
                    x.BranchName, x.TotalTrips, x.ActiveTrips, x.CompletedTrips, x.DelayedTrips,
                    x.TotalDispatches, x.DeliveredCount, x.OnTimeDeliveryPercentage,
                    x.AvailableVehicles, x.AvailableDrivers
                }).ToList()
            };
        }

        private async Task<ExportTable> BuildAlertsTableAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct)
        {
            var paged = await _dashboardService.GetOperationalAlertsAsync(user, filter, ct);
            return new ExportTable
            {
                FileKey = "logistics-dashboard-alerts",
                Title = "Logistics Dashboard — Operational Alerts",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new()
                {
                    new("Severity", ColKind.Text, 0.8f),
                    new("Alert Type", ColKind.Text, 1.2f),
                    new("Reference #", ColKind.Text),
                    new("Branch", ColKind.Text),
                    new("Description", ColKind.Text, 2.2f),
                    new("Created At", ColKind.DateTime),
                    new("Recommended Action", ColKind.Text, 1.8f)
                },
                Rows = paged.Data.Select(x => new object?[]
                {
                    x.Severity, x.AlertType, x.ReferenceNumber, x.BranchName ?? "-",
                    x.Description, x.CreatedDateTime, x.RecommendedAction ?? "-"
                }).ToList()
            };
        }

        private static DashboardExportResult RenderExcel(ExportTable table, string periodText)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("DashboardExport");

            ws.Cell(1, 1).Value = SanitizeFormula(table.Title);
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(2, 1).Value = $"Period / Filters: {periodText}";
            ws.Cell(3, 1).Value = $"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}  |  Records: {table.Rows.Count} of {table.TotalRecords}";

            int headerRow = 5;
            for (int c = 0; c < table.Columns.Count; c++)
            {
                var cell = ws.Cell(headerRow, c + 1);
                cell.Value = table.Columns[c].Header;
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A5F");
                cell.Style.Font.FontColor = XLColor.White;
            }

            for (int r = 0; r < table.Rows.Count; r++)
            {
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    var val = table.Rows[r][c];
                    var cell = ws.Cell(headerRow + 1 + r, c + 1);
                    if (val == null)
                    {
                        cell.Value = "-";
                        continue;
                    }

                    switch (table.Columns[c].Kind)
                    {
                        case ColKind.Int:
                            cell.Value = Convert.ToInt32(val, CultureInfo.InvariantCulture);
                            cell.Style.NumberFormat.Format = "#,##0";
                            break;
                        case ColKind.Decimal:
                            cell.Value = Convert.ToDecimal(val, CultureInfo.InvariantCulture);
                            cell.Style.NumberFormat.Format = "#,##0.00";
                            break;
                        case ColKind.Percent:
                            cell.Value = Convert.ToDecimal(val, CultureInfo.InvariantCulture) / 100m;
                            cell.Style.NumberFormat.Format = "0.00%";
                            break;
                        case ColKind.DateTime:
                            cell.Value = ((DateTime)val).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                            break;
                        default:
                            cell.Value = SanitizeFormula(val.ToString() ?? string.Empty);
                            break;
                    }
                }
            }

            if (table.Rows.Count == 0)
            {
                ws.Cell(headerRow + 1, 1).Value = "No records found matching the specified filters.";
            }

            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return new DashboardExportResult
            {
                Content = ms.ToArray(),
                ContentType = ExcelMime,
                FileName = $"{table.FileKey}-{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx"
            };
        }

        private static DashboardExportResult RenderCsv(ExportTable table)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", table.Columns.Select(c => CsvEscape(c.Header))));

            foreach (var row in table.Rows)
            {
                var fields = new List<string>(table.Columns.Count);
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    var formatted = FormatCellText(row[c], table.Columns[c].Kind);
                    fields.Add(CsvEscape(SanitizeFormula(formatted)));
                }
                sb.AppendLine(string.Join(",", fields));
            }

            return new DashboardExportResult
            {
                Content = Encoding.UTF8.GetBytes(sb.ToString()),
                ContentType = CsvMime,
                FileName = $"{table.FileKey}-{DateTime.UtcNow:yyyyMMddHHmmss}.csv"
            };
        }

        private static DashboardExportResult RenderPdf(ExportTable table, string periodText)
        {
            var bytes = Document.Create(doc =>
            {
                doc.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(22);
                    page.DefaultTextStyle(x => x.FontSize(8.5f));

                    page.Header().Column(col =>
                    {
                        col.Item().Text(table.Title).FontSize(13).Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Text($"Period / Filters: {periodText}  |  Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
                        col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    });

                    page.Content().PaddingVertical(8).Table(t =>
                    {
                        t.ColumnsDefinition(cols =>
                        {
                            foreach (var c in table.Columns) cols.RelativeColumn(c.Width);
                        });

                        t.Header(h =>
                        {
                            foreach (var c in table.Columns)
                                h.Cell().Background("#1E3A5F").Padding(4).Text(c.Header).FontColor(Colors.White).Bold();
                        });

                        if (table.Rows.Count == 0)
                        {
                            t.Cell().ColumnSpan((uint)table.Columns.Count).Padding(8).Text("No records matched the specified criteria.");
                        }
                        else
                        {
                            foreach (var row in table.Rows)
                            {
                                for (int c = 0; c < table.Columns.Count; c++)
                                {
                                    var text = FormatCellText(row[c], table.Columns[c].Kind);
                                    t.Cell().BorderBottom(0.5f).Padding(3).Text(text);
                                }
                            }
                        }
                    });

                    page.Footer().AlignRight().Text(x =>
                    {
                        x.Span("Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages();
                    });
                });
            }).GeneratePdf();

            return new DashboardExportResult
            {
                Content = bytes,
                ContentType = PdfMime,
                FileName = $"{table.FileKey}-{DateTime.UtcNow:yyyyMMddHHmmss}.pdf"
            };
        }

        private static string FormatCellText(object? val, ColKind kind)
        {
            if (val == null) return "-";
            return kind switch
            {
                ColKind.Int => Convert.ToInt32(val, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
                ColKind.Decimal => Convert.ToDecimal(val, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture),
                ColKind.Percent => $"{Convert.ToDecimal(val, CultureInfo.InvariantCulture):0.00}%",
                ColKind.DateTime => ((DateTime)val).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                _ => val.ToString() ?? "-"
            };
        }

        private static string CsvEscape(string s) =>
            $"\"{s.Replace("\"", "\"\"")}\"";

        private static string SanitizeFormula(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            char first = input[0];
            if (first == '=' || first == '+' || first == '-' || first == '@' || first == '\t' || first == '\r')
                return "'" + input;
            return input;
        }

        private static string BuildPeriodSummary(LogisticsDashboardFilterDto filter)
        {
            var from = filter.FromDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "All";
            var to = filter.ToDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "All";
            var br = filter.BranchId.HasValue ? $"Branch #{filter.BranchId}" : "All Branches";
            return $"From {from} To {to} | {br}";
        }

        private static LogisticsDashboardFilterDto CloneForExport(LogisticsDashboardFilterDto filter, int cap) => new()
        {
            FromDate = filter.FromDate,
            ToDate = filter.ToDate,
            BranchId = filter.BranchId,
            TripStatus = filter.TripStatus,
            DispatchStatus = filter.DispatchStatus,
            DeliveryStatus = filter.DeliveryStatus,
            DriverId = filter.DriverId,
            VehicleId = filter.VehicleId,
            CustomerId = filter.CustomerId,
            Search = filter.Search,
            PageNumber = 1,
            PageSize = cap,
            AllowExportPageSize = true,
            SortBy = filter.SortBy,
            SortDirection = filter.SortDirection,
            Format = filter.Format
        };
    }
}
