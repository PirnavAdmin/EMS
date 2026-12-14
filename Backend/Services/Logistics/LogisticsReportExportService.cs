using System.Globalization;
using System.Security.Claims;
using ClosedXML.Excel;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class LogisticsReportExportService : ILogisticsReportExportService
    {
        public const int MaxExcelExportRows = 10_000;
        public const int MaxPdfExportRows = 2_500;

        private const string ExcelMimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string PdfMimeType = "application/pdf";

        private enum ExportColumnKind
        {
            Text,
            Integer,
            Decimal,
            Currency,
            Percentage,
            DateTime
        }

        private sealed record ExportColumn(string Header, ExportColumnKind Kind, float RelativeWidth = 1f);

        private sealed class ExportDataset
        {
            public string ReportKey { get; init; } = string.Empty;
            public string Title { get; init; } = string.Empty;
            public string Currency { get; init; } = "INR";
            public bool Landscape { get; init; } = true;
            public List<ExportColumn> Columns { get; init; } = new();
            public List<object?[]> Rows { get; init; } = new();
            public int TotalMatchingRecords { get; init; }
            public int ExportLimit { get; init; }
        }

        private readonly ILogisticsReportRepository _repository;
        private readonly ILogisticsReportAccessResolver _accessResolver;

        public LogisticsReportExportService(
            ILogisticsReportRepository repository,
            ILogisticsReportAccessResolver accessResolver)
        {
            _repository = repository;
            _accessResolver = accessResolver;
        }

        public async Task<LogisticsReportExportResult> ExportExcelAsync(
            ClaimsPrincipal user,
            string reportType,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var dataset = await BuildExportDatasetAsync(user, reportType, filter, MaxExcelExportRows, cancellationToken);
            var timestamp = DateTime.UtcNow;
            var filterSummary = BuildAppliedFiltersSummary(filter);

            using var workbook = new XLWorkbook();
            var sheetName = SanitizeWorksheetName(dataset.Title);
            var ws = workbook.Worksheets.Add(sheetName);

            int colCount = Math.Max(1, dataset.Columns.Count);

            // Title & Metadata block
            ws.Cell(1, 1).Value = dataset.Title;
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Range(1, 1, 1, colCount).Merge();

            ws.Cell(2, 1).Value = $"Reporting Period: {FormatPeriodLabel(filter)}";
            ws.Range(2, 1, 2, colCount).Merge();

            ws.Cell(3, 1).Value = SanitizeSpreadsheetText($"Applied Filters: {filterSummary}");
            ws.Range(3, 1, 3, colCount).Merge();

            ws.Cell(4, 1).Value = $"Generated At (UTC): {timestamp:yyyy-MM-dd HH:mm:ss} | Currency: {dataset.Currency} | Matching Records: {dataset.TotalMatchingRecords}"
                + (dataset.TotalMatchingRecords > dataset.Rows.Count ? $" (Export capped at {dataset.ExportLimit:N0} rows)" : string.Empty);
            ws.Range(4, 1, 4, colCount).Merge();

            const int headerRow = 6;
            for (int c = 0; c < dataset.Columns.Count; c++)
            {
                var cell = ws.Cell(headerRow, c + 1);
                cell.Value = dataset.Columns[c].Header;
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A5F");
                cell.Style.Alignment.Horizontal = IsNumericKind(dataset.Columns[c].Kind)
                    ? XLAlignmentHorizontalValues.Right
                    : XLAlignmentHorizontalValues.Left;
            }

            if (dataset.Rows.Count == 0)
            {
                ws.Cell(headerRow + 1, 1).Value = "No records matched the applied filters.";
                ws.Range(headerRow + 1, 1, headerRow + 1, colCount).Merge();
                ws.Cell(headerRow + 1, 1).Style.Font.Italic = true;
            }
            else
            {
                for (int r = 0; r < dataset.Rows.Count; r++)
                {
                    int rowIndex = headerRow + 1 + r;
                    var rowValues = dataset.Rows[r];
                    for (int c = 0; c < dataset.Columns.Count; c++)
                    {
                        var col = dataset.Columns[c];
                        var cell = ws.Cell(rowIndex, c + 1);
                        WriteExcelCellValue(cell, rowValues[c], col.Kind);
                    }
                }
            }

            ws.Columns(1, colCount).AdjustToContents(8, 45);
            ws.SheetView.FreezeRows(headerRow);

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);

            return new LogisticsReportExportResult
            {
                Content = stream.ToArray(),
                ContentType = ExcelMimeType,
                FileName = $"logistics-{dataset.ReportKey}-report-{timestamp:yyyyMMddHHmmss}.xlsx"
            };
        }

        public async Task<LogisticsReportExportResult> ExportPdfAsync(
            ClaimsPrincipal user,
            string reportType,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var dataset = await BuildExportDatasetAsync(user, reportType, filter, MaxPdfExportRows, cancellationToken);
            var timestamp = DateTime.UtcNow;
            var filterSummary = BuildAppliedFiltersSummary(filter);

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(dataset.Landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
                    page.Margin(24);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(8.5f).FontColor(Colors.Grey.Darken4));

                    page.Header().Column(col =>
                    {
                        col.Spacing(3);
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Text(dataset.Title).FontSize(14).Bold().FontColor("#1E3A5F");
                            row.ConstantItem(180).AlignRight().Text($"Generated: {timestamp:yyyy-MM-dd HH:mm} UTC").FontSize(8).FontColor(Colors.Grey.Darken2);
                        });
                        col.Item().Text($"Period: {FormatPeriodLabel(filter)}   |   Currency: {dataset.Currency}   |   Records: {dataset.TotalMatchingRecords}"
                            + (dataset.TotalMatchingRecords > dataset.Rows.Count ? $" (showing first {dataset.ExportLimit:N0})" : string.Empty))
                            .FontSize(8).FontColor(Colors.Grey.Darken2);
                        col.Item().Text($"Applied Filters: {filterSummary}").FontSize(8).FontColor(Colors.Grey.Darken2);
                        col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                    });

                    page.Content().PaddingTop(8).Element(content =>
                    {
                        if (dataset.Rows.Count == 0)
                        {
                            content.PaddingVertical(20).AlignCenter().Text("No records matched the applied filters.").Italic().FontSize(10).FontColor(Colors.Grey.Darken1);
                            return;
                        }

                        content.Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                foreach (var colDef in dataset.Columns)
                                {
                                    columns.RelativeColumn(colDef.RelativeWidth);
                                }
                            });

                            table.Header(header =>
                            {
                                foreach (var colDef in dataset.Columns)
                                {
                                    var cell = header.Cell().Background("#1E3A5F").PaddingVertical(5).PaddingHorizontal(4);
                                    var txt = IsNumericKind(colDef.Kind)
                                        ? cell.AlignRight().Text(colDef.Header)
                                        : cell.AlignLeft().Text(colDef.Header);
                                    txt.FontSize(8).Bold().FontColor(Colors.White);
                                }
                            });

                            for (int r = 0; r < dataset.Rows.Count; r++)
                            {
                                var bg = r % 2 == 0 ? Colors.White : Colors.Grey.Lighten4;
                                var rowValues = dataset.Rows[r];
                                for (int c = 0; c < dataset.Columns.Count; c++)
                                {
                                    var colDef = dataset.Columns[c];
                                    var formatted = FormatDisplayValue(rowValues[c], colDef.Kind, dataset.Currency);
                                    var cell = table.Cell()
                                        .Background(bg)
                                        .BorderBottom(0.5f)
                                        .BorderColor(Colors.Grey.Lighten2)
                                        .PaddingVertical(4)
                                        .PaddingHorizontal(4);

                                    if (IsNumericKind(colDef.Kind))
                                    {
                                        cell.AlignRight().Text(formatted).FontSize(7.8f);
                                    }
                                    else
                                    {
                                        cell.AlignLeft().Text(formatted).FontSize(7.8f);
                                    }
                                }
                            }
                        });
                    });

                    page.Footer().PaddingTop(6).Row(row =>
                    {
                        row.RelativeItem().Text("PeopleHrsync Logistics Reports").FontSize(8).FontColor(Colors.Grey.Darken1);
                        row.RelativeItem().AlignRight().Text(text =>
                        {
                            text.Span("Page ").FontSize(8).FontColor(Colors.Grey.Darken1);
                            text.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Darken1);
                            text.Span(" of ").FontSize(8).FontColor(Colors.Grey.Darken1);
                            text.TotalPages().FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                    });
                });
            });

            var bytes = document.GeneratePdf();
            return new LogisticsReportExportResult
            {
                Content = bytes,
                ContentType = PdfMimeType,
                FileName = $"logistics-{dataset.ReportKey}-report-{timestamp:yyyyMMddHHmmss}.pdf"
            };
        }

        public static string SanitizeSpreadsheetText(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;

            var trimmedStart = value.TrimStart(' ');
            if (trimmedStart.Length > 0 &&
                (trimmedStart[0] == '=' ||
                 trimmedStart[0] == '+' ||
                 trimmedStart[0] == '-' ||
                 trimmedStart[0] == '@' ||
                 trimmedStart[0] == '\t' ||
                 trimmedStart[0] == '\r' ||
                 trimmedStart[0] == '\n'))
            {
                return "'" + value;
            }

            return value;
        }

        private async Task<ExportDataset> BuildExportDatasetAsync(
            ClaimsPrincipal user,
            string reportType,
            LogisticsReportFilterDto filter,
            int exportLimit,
            CancellationToken cancellationToken)
        {
            LogisticsReportService.ValidateFilter(filter);

            var normalizedType = NormalizeReportType(reportType);
            bool requiresFinancial = IsFinancialReportType(normalizedType);

            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requiresFinancial, cancellationToken);
            var currency = await _repository.GetDefaultCurrencyAsync(access.OrganizationId, cancellationToken);

            switch (normalizedType)
            {
                case "shipments":
                {
                    var (items, total) = await _repository.GetShipmentReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "shipments",
                        Title = "Logistics Shipment Summary Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Shipment #", ExportColumnKind.Text, 1.1f),
                            new("Booking Date", ExportColumnKind.DateTime, 1.1f),
                            new("Customer", ExportColumnKind.Text, 1.4f),
                            new("Origin", ExportColumnKind.Text, 1.2f),
                            new("Destination", ExportColumnKind.Text, 1.2f),
                            new("Vehicle #", ExportColumnKind.Text, 1.0f),
                            new("Driver", ExportColumnKind.Text, 1.1f),
                            new("Transporter", ExportColumnKind.Text, 1.2f),
                            new("Status", ExportColumnKind.Text, 0.9f),
                            new("Expected Delivery", ExportColumnKind.DateTime, 1.1f),
                            new("Actual Delivery", ExportColumnKind.DateTime, 1.1f),
                            new("Performance", ExportColumnKind.Text, 0.9f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.ShipmentNumber, x.BookingDate, x.CustomerName, x.Origin, x.Destination,
                            x.VehicleNumber, x.DriverName, x.TransporterName, x.ShipmentStatus,
                            x.ExpectedDeliveryDate, x.ActualDeliveryDate, x.DeliveryPerformance
                        }).ToList()
                    };
                }

                case "trip-expenses":
                {
                    var (items, total) = await _repository.GetTripExpenseReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "trip-expenses",
                        Title = "Logistics Trip Expense Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Trip #", ExportColumnKind.Text, 1.0f),
                            new("Trip Date", ExportColumnKind.DateTime, 1.1f),
                            new("Vehicle #", ExportColumnKind.Text, 1.1f),
                            new("Driver", ExportColumnKind.Text, 1.2f),
                            new("Fuel Expense", ExportColumnKind.Currency, 1.0f),
                            new("Toll Expense", ExportColumnKind.Currency, 1.0f),
                            new("Food Expense", ExportColumnKind.Currency, 1.0f),
                            new("Maintenance", ExportColumnKind.Currency, 1.0f),
                            new("Other Expenses", ExportColumnKind.Currency, 1.0f),
                            new("Total Expense", ExportColumnKind.Currency, 1.1f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.TripNumber, x.TripDate, x.VehicleNumber, x.DriverName,
                            x.FuelExpense, x.TollExpense, x.FoodExpense, x.MaintenanceExpense,
                            x.OtherExpenses, x.TotalExpense
                        }).ToList()
                    };
                }

                case "drivers":
                {
                    var (items, total) = await _repository.GetDriversReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "drivers",
                        Title = "Logistics Driver Performance Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Driver ID", ExportColumnKind.Integer, 0.7f),
                            new("Driver Name", ExportColumnKind.Text, 1.5f),
                            new("Total Trips", ExportColumnKind.Integer, 0.8f),
                            new("Completed", ExportColumnKind.Integer, 0.8f),
                            new("Delayed", ExportColumnKind.Integer, 0.8f),
                            new("Cancelled", ExportColumnKind.Integer, 0.8f),
                            new("Total Distance (km)", ExportColumnKind.Decimal, 1.1f),
                            new("On-Time Deliveries", ExportColumnKind.Integer, 1.0f),
                            new("On-Time %", ExportColumnKind.Percentage, 0.9f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.DriverId, x.DriverName, x.TotalTrips, x.CompletedTrips,
                            x.DelayedTrips, x.CancelledTrips, x.TotalDistance,
                            x.OnTimeDeliveries, x.OnTimeDeliveryPercentage
                        }).ToList()
                    };
                }

                case "vehicles":
                {
                    var (items, total) = await _repository.GetVehiclesReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "vehicles",
                        Title = "Logistics Vehicle Utilization Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Vehicle ID", ExportColumnKind.Integer, 0.7f),
                            new("Registration #", ExportColumnKind.Text, 1.2f),
                            new("Vehicle Type", ExportColumnKind.Text, 1.2f),
                            new("Total Trips", ExportColumnKind.Integer, 0.8f),
                            new("Total Distance (km)", ExportColumnKind.Decimal, 1.1f),
                            new("Active Days", ExportColumnKind.Integer, 0.8f),
                            new("Utilization %", ExportColumnKind.Percentage, 1.0f),
                            new("Status", ExportColumnKind.Text, 1.0f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.VehicleId, x.RegistrationNumber, x.VehicleType, x.TotalTrips,
                            x.TotalDistance, x.ActiveDays, x.UtilizationPercentage, x.VehicleStatus
                        }).ToList()
                    };
                }

                case "customers":
                {
                    var (items, total) = await _repository.GetCustomersReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "customers",
                        Title = "Logistics Customer Performance Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Customer ID", ExportColumnKind.Integer, 0.8f),
                            new("Customer Name", ExportColumnKind.Text, 1.8f),
                            new("Total Shipments", ExportColumnKind.Integer, 0.9f),
                            new("Completed", ExportColumnKind.Integer, 0.8f),
                            new("Pending", ExportColumnKind.Integer, 0.8f),
                            new("Cancelled", ExportColumnKind.Integer, 0.8f),
                            new("Total Revenue", ExportColumnKind.Currency, 1.1f),
                            new("Total Payments", ExportColumnKind.Currency, 1.1f),
                            new("Outstanding", ExportColumnKind.Currency, 1.1f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.CustomerId, x.CustomerName, x.TotalShipments, x.CompletedShipments,
                            x.PendingShipments, x.CancelledShipments, x.TotalRevenue,
                            x.TotalPayments, x.OutstandingAmount
                        }).ToList()
                    };
                }

                case "transporters":
                {
                    var (items, total) = await _repository.GetTransportersReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "transporters",
                        Title = "Logistics Transporter Performance Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Transporter ID", ExportColumnKind.Integer, 0.8f),
                            new("Transporter Name", ExportColumnKind.Text, 1.8f),
                            new("Total Trips", ExportColumnKind.Integer, 0.8f),
                            new("Completed", ExportColumnKind.Integer, 0.8f),
                            new("Pending", ExportColumnKind.Integer, 0.8f),
                            new("Delayed", ExportColumnKind.Integer, 0.8f),
                            new("Total Freight", ExportColumnKind.Currency, 1.1f),
                            new("Total Paid", ExportColumnKind.Currency, 1.1f),
                            new("Outstanding", ExportColumnKind.Currency, 1.1f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.TransporterId, x.TransporterName, x.TotalTrips, x.CompletedTrips,
                            x.PendingTrips, x.DelayedTrips, x.TotalFreight, x.TotalPaid, x.OutstandingAmount
                        }).ToList()
                    };
                }

                case "profitability":
                {
                    var (items, total) = await _repository.GetProfitabilityReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "profitability",
                        Title = "Logistics Profitability Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Period", ExportColumnKind.Text, 0.9f),
                            new("Shipments", ExportColumnKind.Integer, 0.8f),
                            new("Revenue", ExportColumnKind.Currency, 1.1f),
                            new("Fuel Expenses", ExportColumnKind.Currency, 1.0f),
                            new("Toll Expenses", ExportColumnKind.Currency, 1.0f),
                            new("Driver Expenses", ExportColumnKind.Currency, 1.0f),
                            new("Other Expenses", ExportColumnKind.Currency, 1.0f),
                            new("Total Expenses", ExportColumnKind.Currency, 1.1f),
                            new("Gross Profit", ExportColumnKind.Currency, 1.1f),
                            new("Margin %", ExportColumnKind.Percentage, 0.9f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.Period, x.TotalShipments, x.TotalRevenue, x.FuelExpenses, x.TollExpenses,
                            x.DriverExpenses, x.OtherExpenses, x.TotalExpenses, x.GrossProfit, x.ProfitMarginPercentage
                        }).ToList()
                    };
                }

                case "pending-deliveries":
                {
                    var (items, total) = await _repository.GetPendingDeliveriesReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "pending-deliveries",
                        Title = "Logistics Pending Delivery Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Shipment #", ExportColumnKind.Text, 1.0f),
                            new("Customer", ExportColumnKind.Text, 1.4f),
                            new("Origin", ExportColumnKind.Text, 1.1f),
                            new("Destination", ExportColumnKind.Text, 1.1f),
                            new("Vehicle #", ExportColumnKind.Text, 1.0f),
                            new("Driver", ExportColumnKind.Text, 1.1f),
                            new("Expected Delivery", ExportColumnKind.DateTime, 1.1f),
                            new("Status", ExportColumnKind.Text, 0.9f),
                            new("Delay (hrs)", ExportColumnKind.Decimal, 0.8f),
                            new("Last Updated", ExportColumnKind.DateTime, 1.1f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.ShipmentNumber, x.CustomerName, x.Origin, x.Destination,
                            x.VehicleNumber, x.DriverName, x.ExpectedDelivery, x.CurrentStatus,
                            x.DelayDuration, x.LastUpdated
                        }).ToList()
                    };
                }

                case "payments":
                {
                    var (items, total) = await _repository.GetPaymentsReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "payments",
                        Title = "Logistics Payment and Outstanding Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Invoice #", ExportColumnKind.Text, 1.1f),
                            new("Invoice Date", ExportColumnKind.DateTime, 1.0f),
                            new("Customer", ExportColumnKind.Text, 1.5f),
                            new("Shipment #", ExportColumnKind.Text, 1.0f),
                            new("Invoice Amount", ExportColumnKind.Currency, 1.1f),
                            new("Paid Amount", ExportColumnKind.Currency, 1.1f),
                            new("Outstanding", ExportColumnKind.Currency, 1.1f),
                            new("Due Date", ExportColumnKind.DateTime, 1.0f),
                            new("Status", ExportColumnKind.Text, 0.9f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.InvoiceNumber, x.InvoiceDate, x.CustomerName, x.ShipmentNumber,
                            x.InvoiceAmount, x.PaidAmount, x.OutstandingAmount, x.PaymentDueDate, x.PaymentStatus
                        }).ToList()
                    };
                }

                case "fuel-consumption":
                {
                    var (items, total) = await _repository.GetFuelConsumptionReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "fuel-consumption",
                        Title = "Logistics Fuel Consumption Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Vehicle #", ExportColumnKind.Text, 1.2f),
                            new("Trip #", ExportColumnKind.Text, 1.0f),
                            new("Fuel Date", ExportColumnKind.DateTime, 1.1f),
                            new("Fuel Qty (L)", ExportColumnKind.Decimal, 1.0f),
                            new("Fuel Amount", ExportColumnKind.Currency, 1.1f),
                            new("Distance (km)", ExportColumnKind.Decimal, 1.0f),
                            new("Efficiency (km/L)", ExportColumnKind.Decimal, 1.1f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.VehicleNumber, x.TripNumber, x.FuelDate,
                            x.FuelQuantity, x.FuelAmount, x.DistanceTravelled, x.FuelEfficiency
                        }).ToList()
                    };
                }

                case "branches":
                {
                    var (items, total) = await _repository.GetBranchPerformanceReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "branches",
                        Title = "Logistics Branch Performance Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Branch ID", ExportColumnKind.Integer, 0.8f),
                            new("Branch Name", ExportColumnKind.Text, 1.6f),
                            new("Total Shipments", ExportColumnKind.Integer, 1.0f),
                            new("Completed", ExportColumnKind.Integer, 0.9f),
                            new("Pending", ExportColumnKind.Integer, 0.9f),
                            new("Revenue", ExportColumnKind.Currency, 1.1f),
                            new("Expenses", ExportColumnKind.Currency, 1.1f),
                            new("Profit", ExportColumnKind.Currency, 1.1f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.BranchId, x.BranchName, x.TotalShipments, x.CompletedShipments,
                            x.PendingShipments, x.Revenue, x.Expenses, x.Profit
                        }).ToList()
                    };
                }

                case "delivery-delays":
                {
                    var (items, total) = await _repository.GetDeliveryDelaysReportAsync(access.OrganizationId, access.EffectiveBranchId, filter, false, exportLimit, cancellationToken);
                    return new ExportDataset
                    {
                        ReportKey = "delivery-delays",
                        Title = "Logistics Delivery Delay Report",
                        Currency = currency,
                        Landscape = true,
                        TotalMatchingRecords = total,
                        ExportLimit = exportLimit,
                        Columns = new()
                        {
                            new("Shipment #", ExportColumnKind.Text, 1.0f),
                            new("Customer", ExportColumnKind.Text, 1.4f),
                            new("Origin", ExportColumnKind.Text, 1.1f),
                            new("Destination", ExportColumnKind.Text, 1.1f),
                            new("Expected Date", ExportColumnKind.DateTime, 1.1f),
                            new("Actual Date", ExportColumnKind.DateTime, 1.1f),
                            new("Delay (hrs)", ExportColumnKind.Decimal, 0.9f),
                            new("Delay Reason", ExportColumnKind.Text, 1.5f),
                            new("Status", ExportColumnKind.Text, 0.9f)
                        },
                        Rows = items.Select(x => new object?[]
                        {
                            x.ShipmentNumber, x.CustomerName, x.Origin, x.Destination,
                            x.ExpectedDeliveryDate, x.ActualDeliveryDate,
                            x.DelayDuration, x.DelayReason, x.CurrentStatus
                        }).ToList()
                    };
                }

                default:
                    throw new ArgumentException($"Unsupported reportType '{reportType}'.");
            }
        }

        private static string NormalizeReportType(string? reportType)
        {
            if (string.IsNullOrWhiteSpace(reportType))
                throw new ArgumentException("reportType query parameter is required. Supported values: shipments, trip-expenses, drivers, vehicles, customers, transporters, profitability, pending-deliveries, payments, fuel-consumption, branches, delivery-delays.");

            return reportType.Trim().ToLowerInvariant();
        }

        public static bool IsFinancialReportType(string normalizedReportType)
        {
            return normalizedReportType is
                "trip-expenses" or
                "customers" or
                "transporters" or
                "profitability" or
                "payments" or
                "branches";
        }

        private static bool IsNumericKind(ExportColumnKind kind) =>
            kind is ExportColumnKind.Integer or ExportColumnKind.Decimal or ExportColumnKind.Currency or ExportColumnKind.Percentage;

        private static void WriteExcelCellValue(IXLCell cell, object? value, ExportColumnKind kind)
        {
            if (value == null)
            {
                cell.Value = string.Empty;
                return;
            }

            switch (kind)
            {
                case ExportColumnKind.Integer:
                    cell.Value = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    cell.Style.NumberFormat.Format = "#,##0";
                    break;

                case ExportColumnKind.Decimal:
                    cell.Value = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                    cell.Style.NumberFormat.Format = "#,##0.00";
                    break;

                case ExportColumnKind.Currency:
                    cell.Value = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                    cell.Style.NumberFormat.Format = "#,##0.00";
                    break;

                case ExportColumnKind.Percentage:
                    cell.Value = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                    cell.Style.NumberFormat.Format = "0.00\"%\"";
                    break;

                case ExportColumnKind.DateTime:
                    if (value is DateTime dt)
                    {
                        cell.Value = dt;
                        cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
                    }
                    else
                    {
                        cell.Value = SanitizeSpreadsheetText(value.ToString());
                    }
                    break;

                default:
                    cell.Value = SanitizeSpreadsheetText(value.ToString());
                    break;
            }
        }

        private static string FormatDisplayValue(object? value, ExportColumnKind kind, string currency)
        {
            if (value == null) return "-";

            return kind switch
            {
                ExportColumnKind.Integer => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString("N0", CultureInfo.InvariantCulture),
                ExportColumnKind.Decimal => Convert.ToDecimal(value, CultureInfo.InvariantCulture).ToString("N2", CultureInfo.InvariantCulture),
                ExportColumnKind.Currency => $"{currency} {Convert.ToDecimal(value, CultureInfo.InvariantCulture).ToString("N2", CultureInfo.InvariantCulture)}",
                ExportColumnKind.Percentage => $"{Convert.ToDecimal(value, CultureInfo.InvariantCulture).ToString("N2", CultureInfo.InvariantCulture)}%",
                ExportColumnKind.DateTime when value is DateTime dt => dt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                _ => string.IsNullOrWhiteSpace(value.ToString()) ? "-" : value.ToString()!
            };
        }

        private static string FormatPeriodLabel(LogisticsReportFilterDto filter)
        {
            if (filter.FromDate.HasValue && filter.ToDate.HasValue)
                return $"{filter.FromDate.Value:yyyy-MM-dd} to {filter.ToDate.Value:yyyy-MM-dd}";
            if (filter.FromDate.HasValue)
                return $"From {filter.FromDate.Value:yyyy-MM-dd}";
            if (filter.ToDate.HasValue)
                return $"Up to {filter.ToDate.Value:yyyy-MM-dd}";
            return "All Dates";
        }

        private static string BuildAppliedFiltersSummary(LogisticsReportFilterDto filter)
        {
            var parts = new List<string>();
            if (filter.BranchId.HasValue) parts.Add($"BranchId={filter.BranchId.Value}");
            if (filter.LocationId.HasValue) parts.Add($"LocationId={filter.LocationId.Value}");
            if (filter.TransporterId.HasValue) parts.Add($"TransporterId={filter.TransporterId.Value}");
            if (filter.VehicleId.HasValue) parts.Add($"VehicleId={filter.VehicleId.Value}");
            if (filter.DriverId.HasValue) parts.Add($"DriverId={filter.DriverId.Value}");
            if (filter.CustomerId.HasValue) parts.Add($"CustomerId={filter.CustomerId.Value}");
            if (!string.IsNullOrWhiteSpace(filter.ShipmentStatus)) parts.Add($"ShipmentStatus={filter.ShipmentStatus.Trim()}");
            if (!string.IsNullOrWhiteSpace(filter.PaymentStatus)) parts.Add($"PaymentStatus={filter.PaymentStatus.Trim()}");
            if (!string.IsNullOrWhiteSpace(filter.DeliveryStatus)) parts.Add($"DeliveryStatus={filter.DeliveryStatus.Trim()}");
            if (!string.IsNullOrWhiteSpace(filter.Search)) parts.Add($"Search=\"{filter.Search.Trim()}\"");
            return parts.Count > 0 ? string.Join(", ", parts) : "None";
        }

        private static string SanitizeWorksheetName(string title)
        {
            var invalid = new[] { '\\', '/', '?', '*', '[', ']', ':' };
            var cleaned = new string(title.Where(c => !invalid.Contains(c)).ToArray()).Trim();
            return cleaned.Length > 31 ? cleaned[..31] : (string.IsNullOrEmpty(cleaned) ? "Report" : cleaned);
        }
    }
}
