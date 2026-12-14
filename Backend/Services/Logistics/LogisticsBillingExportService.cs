using System.Globalization;
using System.Security.Claims;
using ClosedXML.Excel;
using EmployeeManagementSystem.DTOs.Logistics;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class LogisticsBillingExportService : ILogisticsBillingExportService
    {
        public const int MaxExcelExportRows = 10_000;
        public const int MaxPdfExportRows = 2_500;

        private const string ExcelMimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string PdfMimeType = "application/pdf";

        private enum ExportColKind { Text, Int, Decimal, Currency, Date }
        private sealed record ExportCol(string Header, ExportColKind Kind, float Width = 1f);

        private sealed class BillingTableDataset
        {
            public string FileKey { get; init; } = string.Empty;
            public string Title { get; init; } = string.Empty;
            public string Currency { get; init; } = "INR";
            public List<ExportCol> Columns { get; init; } = new();
            public List<object?[]> Rows { get; init; } = new();
            public int TotalRecords { get; init; }
        }

        private readonly ILogisticsBillingService _billingService;

        public LogisticsBillingExportService(ILogisticsBillingService billingService)
        {
            _billingService = billingService;
        }

        // ================= DOCUMENT PDFS =================

        public async Task<LogisticsBillingExportResult> ExportInvoicePdfAsync(ClaimsPrincipal user, int invoiceId, CancellationToken ct = default)
        {
            var inv = await _billingService.GetInvoiceByIdAsync(user, invoiceId, ct);

            var pdfBytes = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(left =>
                            {
                                left.Item().Text("TAX INVOICE / FREIGHT BILL").FontSize(15).Bold().FontColor(Colors.Blue.Darken3);
                                left.Item().Text($"Invoice #: {inv.InvoiceNumber}").FontSize(10).SemiBold();
                                left.Item().Text($"Status: {inv.InvoiceStatus} | Payment: {inv.PaymentStatus}");
                            });
                            row.ConstantItem(200).AlignRight().Column(right =>
                            {
                                right.Item().Text($"Invoice Date: {inv.InvoiceDate:yyyy-MM-dd}");
                                right.Item().Text($"Due Date: {(inv.DueDate.HasValue ? inv.DueDate.Value.ToString("yyyy-MM-dd") : "-")}");
                                right.Item().Text($"Currency: {inv.Currency}");
                            });
                        });
                        col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    });

                    page.Content().PaddingVertical(10).Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Bill To:").Bold();
                                c.Item().Text(inv.CustomerName).SemiBold();
                                if (!string.IsNullOrWhiteSpace(inv.BillingAddress)) c.Item().Text(inv.BillingAddress);
                                if (!string.IsNullOrWhiteSpace(inv.GSTIN)) c.Item().Text($"Customer GSTIN: {inv.GSTIN}");
                            });
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Shipment / Dispatch Details:").Bold();
                                c.Item().Text($"Branch: {inv.BranchName ?? "-"}");
                                c.Item().Text($"LR Number: {inv.LRNumber ?? "-"} | PO #: {inv.PurchaseOrderNumber ?? "-"}");
                                c.Item().Text($"Shipment: {inv.ShipmentNumber ?? "-"} | Trip: {inv.TripNumber ?? "-"}");
                                c.Item().Text($"Supply Type: {inv.GstSupplyType}");
                            });
                        });

                        col.Item().PaddingTop(12).Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(3f);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(0.8f);
                                cols.RelativeColumn(1f);
                                cols.RelativeColumn(1.1f);
                                cols.RelativeColumn(1f);
                                cols.RelativeColumn(1.2f);
                            });

                            string[] headers = { "Description", "Charge Type", "Qty", "Rate", "Taxable", "Tax", "Total" };
                            table.Header(h =>
                            {
                                foreach (var hdr in headers)
                                {
                                    h.Cell().Background("#1E3A5F").Padding(4).Text(hdr).FontColor(Colors.White).Bold().FontSize(8);
                                }
                            });

                            if (inv.Items.Count == 0)
                            {
                                table.Cell().ColumnSpan(7).Padding(6).Text("No line items recorded.").Italic();
                            }
                            else
                            {
                                foreach (var item in inv.Items)
                                {
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(item.Description);
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(item.ChargeType);
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text($"{item.Quantity:0.##} {item.Unit}");
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text($"{item.Rate:N2}");
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text($"{item.TaxableAmount:N2}");
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text($"{item.TaxAmount:N2} ({item.TaxRate:0.##}%)");
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text($"{item.TotalAmount:N2}");
                                }
                            }
                        });

                        col.Item().PaddingTop(12).AlignRight().Width(240).Table(summary =>
                        {
                            summary.ColumnsDefinition(c => { c.RelativeColumn(); c.ConstantColumn(95); });
                            void AddSummaryRow(string label, decimal val, bool bold = false)
                            {
                                var lbl = summary.Cell().Padding(3).Text(label);
                                var amt = summary.Cell().Padding(3).AlignRight().Text($"{inv.Currency} {val:N2}");
                                if (bold) { lbl.Bold(); amt.Bold(); }
                            }

                            AddSummaryRow("SubTotal:", inv.SubTotal);
                            AddSummaryRow("Discount:", inv.DiscountAmount);
                            AddSummaryRow("Taxable Amount:", inv.TaxableAmount);
                            if (inv.CGST > 0m) AddSummaryRow("CGST:", inv.CGST);
                            if (inv.SGST > 0m) AddSummaryRow("SGST:", inv.SGST);
                            if (inv.IGST > 0m) AddSummaryRow("IGST:", inv.IGST);
                            AddSummaryRow("Total Tax:", inv.TotalTax);
                            AddSummaryRow("Grand Total:", inv.GrandTotal, true);
                            if (inv.CreditAdjustmentAmount > 0m) AddSummaryRow("Credit Adjustments:", -inv.CreditAdjustmentAmount);
                            if (inv.DebitAdjustmentAmount > 0m) AddSummaryRow("Debit Adjustments:", inv.DebitAdjustmentAmount);
                            AddSummaryRow("Paid Amount:", inv.PaidAmount);
                            AddSummaryRow("Outstanding Balance:", inv.OutstandingAmount, true);
                        });

                        if (!string.IsNullOrWhiteSpace(inv.Remarks))
                        {
                            col.Item().PaddingTop(10).Text($"Remarks: {inv.Remarks}");
                        }
                    });

                    page.Footer().AlignRight().Text(x =>
                    {
                        x.Span("Generated UTC ").FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                        x.Span($"{DateTime.UtcNow:yyyy-MM-dd HH:mm}  |  Page ").FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                        x.CurrentPageNumber().FontSize(7.5f);
                        x.Span(" of ").FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                        x.TotalPages().FontSize(7.5f);
                    });
                });
            }).GeneratePdf();

            return new LogisticsBillingExportResult
            {
                Content = pdfBytes,
                ContentType = PdfMimeType,
                FileName = $"invoice-{SanitizeFileSegment(inv.InvoiceNumber)}.pdf"
            };
        }

        public async Task<LogisticsBillingExportResult> ExportCustomerPaymentReceiptPdfAsync(ClaimsPrincipal user, int paymentId, CancellationToken ct = default)
        {
            var pay = await _billingService.GetCustomerPaymentByIdAsync(user, paymentId, ct);

            var bytes = Document.Create(c =>
            {
                c.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Text("CUSTOMER PAYMENT RECEIPT").FontSize(15).Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Text($"Receipt #: {pay.ReceiptNumber}  |  Status: {pay.Status}  |  Date: {pay.PaymentDate:yyyy-MM-dd}");
                        col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    });

                    page.Content().PaddingVertical(12).Column(col =>
                    {
                        col.Item().Text($"Received From: {pay.CustomerName}").SemiBold();
                        col.Item().Text($"Branch: {pay.BranchName ?? "-"}");
                        col.Item().Text($"Method: {pay.PaymentMethod}  |  Ref #: {pay.TransactionReference ?? "-"}  |  Bank: {pay.BankName ?? "-"}");
                        col.Item().PaddingTop(8).Text($"Amount Received: {pay.AmountReceived:N2}  |  Allocated: {pay.AllocatedAmount:N2}  |  Unallocated: {pay.UnallocatedAmount:N2}").Bold();

                        col.Item().PaddingTop(12).Table(t =>
                        {
                            t.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(1.5f);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(1.5f);
                            });
                            string[] headers = { "Invoice #", "Invoice Date", "Invoice Total", "Allocated", "Status" };
                            t.Header(h =>
                            {
                                foreach (var hdr in headers) h.Cell().Background("#1E3A5F").Padding(4).Text(hdr).FontColor(Colors.White).Bold();
                            });

                            if (pay.Allocations.Count == 0)
                            {
                                t.Cell().ColumnSpan(5).Padding(6).Text("No invoice allocations (unallocated advance receipt).").Italic();
                            }
                            else
                            {
                                foreach (var al in pay.Allocations)
                                {
                                    t.Cell().BorderBottom(0.5f).Padding(4).Text(al.InvoiceNumber);
                                    t.Cell().BorderBottom(0.5f).Padding(4).Text($"{al.InvoiceDate:yyyy-MM-dd}");
                                    t.Cell().BorderBottom(0.5f).Padding(4).AlignRight().Text($"{al.InvoiceGrandTotal:N2}");
                                    t.Cell().BorderBottom(0.5f).Padding(4).AlignRight().Text($"{al.AllocatedAmount:N2}");
                                    t.Cell().BorderBottom(0.5f).Padding(4).Text(al.IsReversed ? "REVERSED" : "ACTIVE");
                                }
                            }
                        });
                    });

                    page.Footer().AlignRight().Text(x =>
                    {
                        x.Span("Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages();
                    });
                });
            }).GeneratePdf();

            return new LogisticsBillingExportResult
            {
                Content = bytes,
                ContentType = PdfMimeType,
                FileName = $"receipt-{SanitizeFileSegment(pay.ReceiptNumber)}.pdf"
            };
        }

        public async Task<LogisticsBillingExportResult> ExportTransporterBillPdfAsync(ClaimsPrincipal user, int billId, CancellationToken ct = default)
        {
            var bill = await _billingService.GetTransporterBillByIdAsync(user, billId, ct);

            var bytes = Document.Create(c =>
            {
                c.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Text("TRANSPORTER FREIGHT BILL").FontSize(15).Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Text($"Bill #: {bill.BillNumber}  |  Status: {bill.Status}  |  Bill Date: {bill.BillDate:yyyy-MM-dd}");
                        col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    });

                    page.Content().PaddingVertical(12).Column(col =>
                    {
                        col.Item().Text($"Transporter: {bill.TransporterName}").SemiBold();
                        col.Item().Text($"Branch: {bill.BranchName ?? "-"}  |  Trip: {bill.TripNumber ?? "-"}  |  Vehicle: {bill.VehicleNumber ?? "-"}  |  Driver: {bill.DriverName ?? "-"}");
                        col.Item().Text($"LR #: {bill.LRNumber ?? "-"}  |  Due Date: {(bill.DueDate.HasValue ? bill.DueDate.Value.ToString("yyyy-MM-dd") : "-")}");

                        col.Item().PaddingTop(12).Width(260).Table(t =>
                        {
                            t.ColumnsDefinition(cols => { cols.RelativeColumn(); cols.ConstantColumn(100); });
                            void Row(string lbl, decimal val, bool bold = false)
                            {
                                var a = t.Cell().BorderBottom(0.5f).Padding(4).Text(lbl);
                                var b = t.Cell().BorderBottom(0.5f).Padding(4).AlignRight().Text($"{val:N2}");
                                if (bold) { a.Bold(); b.Bold(); }
                            }
                            Row("Freight Amount:", bill.FreightAmount);
                            Row("Additional Charges:", bill.AdditionalCharges);
                            Row("Deductions:", -bill.Deductions);
                            Row("Tax Amount:", bill.TaxAmount);
                            Row("Total Payable:", bill.TotalPayable, true);
                            Row("Paid Amount:", bill.PaidAmount);
                            Row("Outstanding Amount:", bill.OutstandingAmount, true);
                        });
                    });

                    page.Footer().AlignRight().Text(x =>
                    {
                        x.Span("Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages();
                    });
                });
            }).GeneratePdf();

            return new LogisticsBillingExportResult
            {
                Content = bytes,
                ContentType = PdfMimeType,
                FileName = $"transporter-bill-{SanitizeFileSegment(bill.BillNumber)}.pdf"
            };
        }

        public async Task<LogisticsBillingExportResult> ExportTransporterPaymentVoucherPdfAsync(ClaimsPrincipal user, int paymentId, CancellationToken ct = default)
        {
            var pay = await _billingService.GetTransporterPaymentByIdAsync(user, paymentId, ct);

            var bytes = Document.Create(c =>
            {
                c.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Text("TRANSPORTER PAYMENT VOUCHER").FontSize(15).Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Text($"Voucher #: {pay.VoucherNumber}  |  Status: {pay.Status}  |  Date: {pay.PaymentDate:yyyy-MM-dd}");
                        col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    });

                    page.Content().PaddingVertical(12).Column(col =>
                    {
                        col.Item().Text($"Paid To Transporter: {pay.TransporterName}").SemiBold();
                        col.Item().Text($"Branch: {pay.BranchName ?? "-"}  |  Method: {pay.PaymentMethod}  |  Ref #: {pay.TransactionReference ?? "-"}");
                        col.Item().PaddingTop(8).Text($"Amount Paid: {pay.AmountPaid:N2}  |  Allocated: {pay.AllocatedAmount:N2}  |  Unallocated: {pay.UnallocatedAmount:N2}").Bold();

                        col.Item().PaddingTop(12).Table(t =>
                        {
                            t.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(1.5f);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(1.2f);
                            });
                            string[] headers = { "Bill #", "Bill Date", "Total Payable", "Allocated", "Status" };
                            t.Header(h =>
                            {
                                foreach (var hdr in headers) h.Cell().Background("#1E3A5F").Padding(4).Text(hdr).FontColor(Colors.White).Bold();
                            });

                            if (pay.Allocations.Count == 0)
                            {
                                t.Cell().ColumnSpan(5).Padding(6).Text("No bill allocations recorded.").Italic();
                            }
                            else
                            {
                                foreach (var al in pay.Allocations)
                                {
                                    t.Cell().BorderBottom(0.5f).Padding(4).Text(al.BillNumber);
                                    t.Cell().BorderBottom(0.5f).Padding(4).Text($"{al.BillDate:yyyy-MM-dd}");
                                    t.Cell().BorderBottom(0.5f).Padding(4).AlignRight().Text($"{al.BillTotalPayable:N2}");
                                    t.Cell().BorderBottom(0.5f).Padding(4).AlignRight().Text($"{al.AllocatedAmount:N2}");
                                    t.Cell().BorderBottom(0.5f).Padding(4).Text(al.IsReversed ? "REVERSED" : "ACTIVE");
                                }
                            }
                        });
                    });

                    page.Footer().AlignRight().Text(x =>
                    {
                        x.Span("Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages();
                    });
                });
            }).GeneratePdf();

            return new LogisticsBillingExportResult
            {
                Content = bytes,
                ContentType = PdfMimeType,
                FileName = $"voucher-{SanitizeFileSegment(pay.VoucherNumber)}.pdf"
            };
        }

        public async Task<LogisticsBillingExportResult> ExportBillingNotePdfAsync(ClaimsPrincipal user, string noteType, int noteId, CancellationToken ct = default)
        {
            var note = await _billingService.GetNoteByIdAsync(user, noteType, noteId, ct);
            var title = note.NoteType == "CREDIT_NOTE" ? "CREDIT NOTE" : "DEBIT NOTE";

            var bytes = Document.Create(c =>
            {
                c.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Text(title).FontSize(15).Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Text($"Note #: {note.NoteNumber}  |  Status: {note.WorkflowStatus}  |  Date: {note.NoteDate:yyyy-MM-dd}");
                        col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    });

                    page.Content().PaddingVertical(12).Column(col =>
                    {
                        col.Item().Text($"Customer: {note.CustomerName}").SemiBold();
                        col.Item().Text($"Against Invoice #: {note.InvoiceNumber}");
                        col.Item().Text($"Reason: {note.Reason ?? "-"}");

                        col.Item().PaddingTop(12).Width(240).Table(t =>
                        {
                            t.ColumnsDefinition(cols => { cols.RelativeColumn(); cols.ConstantColumn(100); });
                            void Row(string lbl, decimal val, bool bold = false)
                            {
                                var a = t.Cell().BorderBottom(0.5f).Padding(4).Text(lbl);
                                var b = t.Cell().BorderBottom(0.5f).Padding(4).AlignRight().Text($"{val:N2}");
                                if (bold) { a.Bold(); b.Bold(); }
                            }
                            Row("SubTotal:", note.SubTotal);
                            Row($"Tax Rate ({note.TaxRate:0.##}%):", note.TaxAmount);
                            if (note.CgstAmount > 0m) Row("CGST:", note.CgstAmount);
                            if (note.SgstAmount > 0m) Row("SGST:", note.SgstAmount);
                            if (note.IgstAmount > 0m) Row("IGST:", note.IgstAmount);
                            Row("Total Adjustment:", note.TotalAmount, true);
                        });
                    });

                    page.Footer().AlignRight().Text(x =>
                    {
                        x.Span("Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages();
                    });
                });
            }).GeneratePdf();

            return new LogisticsBillingExportResult
            {
                Content = bytes,
                ContentType = PdfMimeType,
                FileName = $"{SanitizeFileSegment(note.NoteType.ToLowerInvariant())}-{SanitizeFileSegment(note.NoteNumber)}.pdf"
            };
        }

        // ================= REGISTER & REPORT EXPORTS =================

        public async Task<LogisticsBillingExportResult> ExportInvoicesAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var fullQuery = CloneForExport(query, MaxExcelExportRows);
            var paged = await _billingService.GetInvoicesAsync(user, fullQuery, ct);

            var dataset = new BillingTableDataset
            {
                FileKey = "invoice-register",
                Title = "Logistics Invoice Register",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new List<ExportCol>
                {
                    new("Invoice #", ExportColKind.Text, 1.3f),
                    new("Invoice Date", ExportColKind.Date, 1f),
                    new("Customer", ExportColKind.Text, 1.8f),
                    new("Branch", ExportColKind.Text, 1.2f),
                    new("Taxable", ExportColKind.Currency, 1f),
                    new("Total Tax", ExportColKind.Currency, 0.9f),
                    new("Grand Total", ExportColKind.Currency, 1.1f),
                    new("Paid", ExportColKind.Currency, 1f),
                    new("Outstanding", ExportColKind.Currency, 1.1f),
                    new("Status", ExportColKind.Text, 1f),
                    new("Payment Status", ExportColKind.Text, 1f)
                },
                Rows = paged.Data.Select(i => new object?[]
                {
                    i.InvoiceNumber, i.InvoiceDate, i.CustomerName, i.BranchName ?? "-",
                    i.TaxableAmount, i.TotalTax, i.GrandTotal, i.PaidAmount, i.OutstandingAmount,
                    i.InvoiceStatus, i.PaymentStatus
                }).ToList()
            };

            return RenderTableExport(dataset, query);
        }

        public async Task<LogisticsBillingExportResult> ExportCustomerPaymentsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var fullQuery = CloneForExport(query, MaxExcelExportRows);
            var paged = await _billingService.GetCustomerPaymentsAsync(user, fullQuery, ct);

            var dataset = new BillingTableDataset
            {
                FileKey = "customer-payments",
                Title = "Customer Payment Register",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new List<ExportCol>
                {
                    new("Receipt #", ExportColKind.Text, 1.3f),
                    new("Date", ExportColKind.Date, 1f),
                    new("Customer", ExportColKind.Text, 1.8f),
                    new("Method", ExportColKind.Text, 1f),
                    new("Reference", ExportColKind.Text, 1.3f),
                    new("Received", ExportColKind.Currency, 1.1f),
                    new("Allocated", ExportColKind.Currency, 1.1f),
                    new("Unallocated", ExportColKind.Currency, 1.1f),
                    new("Status", ExportColKind.Text, 1f)
                },
                Rows = paged.Data.Select(p => new object?[]
                {
                    p.ReceiptNumber, p.PaymentDate, p.CustomerName, p.PaymentMethod,
                    p.TransactionReference ?? "-", p.AmountReceived, p.AllocatedAmount, p.UnallocatedAmount, p.Status
                }).ToList()
            };

            return RenderTableExport(dataset, query);
        }

        public async Task<LogisticsBillingExportResult> ExportTransporterBillsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var fullQuery = CloneForExport(query, MaxExcelExportRows);
            var paged = await _billingService.GetTransporterBillsAsync(user, fullQuery, ct);

            var dataset = new BillingTableDataset
            {
                FileKey = "transporter-bills",
                Title = "Transporter Bills Register",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new List<ExportCol>
                {
                    new("Bill #", ExportColKind.Text, 1.3f),
                    new("Bill Date", ExportColKind.Date, 1f),
                    new("Transporter", ExportColKind.Text, 1.8f),
                    new("Trip #", ExportColKind.Text, 1.1f),
                    new("Freight", ExportColKind.Currency, 1f),
                    new("Charges", ExportColKind.Currency, 0.9f),
                    new("Deductions", ExportColKind.Currency, 0.9f),
                    new("Tax", ExportColKind.Currency, 0.9f),
                    new("Total Payable", ExportColKind.Currency, 1.1f),
                    new("Paid", ExportColKind.Currency, 1f),
                    new("Outstanding", ExportColKind.Currency, 1.1f),
                    new("Status", ExportColKind.Text, 1f)
                },
                Rows = paged.Data.Select(b => new object?[]
                {
                    b.BillNumber, b.BillDate, b.TransporterName, b.TripNumber ?? "-",
                    b.FreightAmount, b.AdditionalCharges, b.Deductions, b.TaxAmount, b.TotalPayable,
                    b.PaidAmount, b.OutstandingAmount, b.Status
                }).ToList()
            };

            return RenderTableExport(dataset, query);
        }

        public async Task<LogisticsBillingExportResult> ExportTransporterPaymentsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var fullQuery = CloneForExport(query, MaxExcelExportRows);
            var paged = await _billingService.GetTransporterPaymentsAsync(user, fullQuery, ct);

            var dataset = new BillingTableDataset
            {
                FileKey = "transporter-payments",
                Title = "Transporter Payments Register",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new List<ExportCol>
                {
                    new("Voucher #", ExportColKind.Text, 1.3f),
                    new("Date", ExportColKind.Date, 1f),
                    new("Transporter", ExportColKind.Text, 1.8f),
                    new("Method", ExportColKind.Text, 1f),
                    new("Reference", ExportColKind.Text, 1.3f),
                    new("Amount Paid", ExportColKind.Currency, 1.1f),
                    new("Allocated", ExportColKind.Currency, 1.1f),
                    new("Unallocated", ExportColKind.Currency, 1.1f),
                    new("Status", ExportColKind.Text, 1f)
                },
                Rows = paged.Data.Select(p => new object?[]
                {
                    p.VoucherNumber, p.PaymentDate, p.TransporterName, p.PaymentMethod,
                    p.TransactionReference ?? "-", p.AmountPaid, p.AllocatedAmount, p.UnallocatedAmount, p.Status
                }).ToList()
            };

            return RenderTableExport(dataset, query);
        }

        public async Task<LogisticsBillingExportResult> ExportTaxReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var fullQuery = CloneForExport(query, MaxExcelExportRows);
            var paged = await _billingService.GetInvoiceWiseTaxAsync(user, fullQuery, ct);

            var dataset = new BillingTableDataset
            {
                FileKey = "gst-tax-report",
                Title = "GST & Tax Summary Report",
                TotalRecords = paged.Pagination.TotalRecords,
                Columns = new List<ExportCol>
                {
                    new("Invoice #", ExportColKind.Text, 1.3f),
                    new("Invoice Date", ExportColKind.Date, 1f),
                    new("Customer", ExportColKind.Text, 1.8f),
                    new("GSTIN", ExportColKind.Text, 1.2f),
                    new("Supply Type", ExportColKind.Text, 1f),
                    new("Taxable", ExportColKind.Currency, 1f),
                    new("CGST", ExportColKind.Currency, 0.9f),
                    new("SGST", ExportColKind.Currency, 0.9f),
                    new("IGST", ExportColKind.Currency, 0.9f),
                    new("Total Tax", ExportColKind.Currency, 1f),
                    new("Grand Total", ExportColKind.Currency, 1.1f)
                },
                Rows = paged.Data.Select(t => new object?[]
                {
                    t.InvoiceNumber, t.InvoiceDate, t.CustomerName, t.CustomerGstin ?? "-", t.GstSupplyType,
                    t.TaxableAmount, t.CgstAmount, t.SgstAmount, t.IgstAmount, t.TotalTax, t.GrandTotal
                }).ToList()
            };

            return RenderTableExport(dataset, query);
        }

        public async Task<LogisticsBillingExportResult> ExportBillingReportAsync(
            ClaimsPrincipal user,
            string reportKey,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var fullQuery = CloneForExport(query, MaxExcelExportRows);
            var key = reportKey.Trim().ToLowerInvariant();

            switch (key)
            {
                case "invoice-register":
                    return await ExportInvoicesAsync(user, query, ct);
                case "collection":
                    return await ExportCustomerPaymentsAsync(user, query, ct);
                case "transporter-bills":
                    return await ExportTransporterBillsAsync(user, query, ct);
                case "transporter-payments":
                    return await ExportTransporterPaymentsAsync(user, query, ct);
                case "gst":
                    return await ExportTaxReportAsync(user, query, ct);
                case "customer-wise":
                {
                    var p = await _billingService.GetCustomerWiseReportAsync(user, fullQuery, ct);
                    return RenderTableExport(new BillingTableDataset
                    {
                        FileKey = "customer-wise-billing",
                        Title = "Customer-Wise Billing Report",
                        TotalRecords = p.Pagination.TotalRecords,
                        Columns = new() { new("Customer Code", ExportColKind.Text), new("Customer Name", ExportColKind.Text, 1.8f), new("Invoices", ExportColKind.Int), new("Total Billed", ExportColKind.Currency), new("Paid", ExportColKind.Currency), new("Outstanding", ExportColKind.Currency), new("Overdue", ExportColKind.Currency) },
                        Rows = p.Data.Select(x => new object?[] { x.CustomerCode, x.CustomerName, x.InvoiceCount, x.TotalBilled, x.PaidAmount, x.OutstandingAmount, x.OverdueAmount }).ToList()
                    }, query);
                }
                case "monthly":
                {
                    var p = await _billingService.GetMonthlyReportAsync(user, fullQuery, ct);
                    return RenderTableExport(new BillingTableDataset
                    {
                        FileKey = "monthly-billing",
                        Title = "Monthly Billing & Collection Report",
                        TotalRecords = p.Pagination.TotalRecords,
                        Columns = new() { new("Period", ExportColKind.Text), new("Invoices", ExportColKind.Int), new("Billed", ExportColKind.Currency), new("Collected", ExportColKind.Currency), new("Transporter Billed", ExportColKind.Currency), new("Transporter Paid", ExportColKind.Currency), new("Total Tax", ExportColKind.Currency) },
                        Rows = p.Data.Select(x => new object?[] { x.Period, x.InvoiceCount, x.TotalBilled, x.TotalCollected, x.TransporterBilled, x.TransporterPaid, x.TotalTax }).ToList()
                    }, query);
                }
                case "outstanding":
                case "overdue":
                {
                    var p = key == "overdue"
                        ? await _billingService.GetOverdueReportAsync(user, fullQuery, ct)
                        : await _billingService.GetOutstandingReportAsync(user, fullQuery, ct);
                    return RenderTableExport(new BillingTableDataset
                    {
                        FileKey = $"{key}-receivables",
                        Title = key == "overdue" ? "Overdue Invoices Report" : "Outstanding Receivables Report",
                        TotalRecords = p.Pagination.TotalRecords,
                        Columns = new() { new("Invoice #", ExportColKind.Text), new("Customer", ExportColKind.Text, 1.8f), new("Invoice Date", ExportColKind.Date), new("Due Date", ExportColKind.Date), new("Net Amount", ExportColKind.Currency), new("Paid", ExportColKind.Currency), new("Outstanding", ExportColKind.Currency), new("Overdue Days", ExportColKind.Int), new("Bucket", ExportColKind.Text) },
                        Rows = p.Data.Select(x => new object?[] { x.InvoiceNumber, x.CustomerName, x.InvoiceDate, x.DueDate, x.NetAmount, x.PaidAmount, x.OutstandingAmount, x.OverdueDays, x.AgeingBucket }).ToList()
                    }, query);
                }
                case "credit-debit-notes":
                {
                    var p = await _billingService.GetAdjustmentRegisterReportAsync(user, fullQuery, ct);
                    return RenderTableExport(new BillingTableDataset
                    {
                        FileKey = "credit-debit-notes",
                        Title = "Credit & Debit Note Register",
                        TotalRecords = p.Pagination.TotalRecords,
                        Columns = new() { new("Note #", ExportColKind.Text), new("Type", ExportColKind.Text), new("Invoice #", ExportColKind.Text), new("Customer", ExportColKind.Text, 1.6f), new("Date", ExportColKind.Date), new("SubTotal", ExportColKind.Currency), new("Tax", ExportColKind.Currency), new("Total", ExportColKind.Currency), new("Status", ExportColKind.Text) },
                        Rows = p.Data.Select(x => new object?[] { x.NoteNumber, x.NoteType, x.InvoiceNumber, x.CustomerName, x.NoteDate, x.SubTotal, x.TaxAmount, x.TotalAmount, x.WorkflowStatus }).ToList()
                    }, query);
                }
                case "shipment-revenue":
                {
                    var p = await _billingService.GetShipmentRevenueReportAsync(user, fullQuery, ct);
                    return RenderTableExport(new BillingTableDataset
                    {
                        FileKey = "shipment-revenue",
                        Title = "Shipment-Wise Revenue Report",
                        TotalRecords = p.Pagination.TotalRecords,
                        Columns = new() { new("Shipment #", ExportColKind.Text), new("Booking Date", ExportColKind.Date), new("Customer", ExportColKind.Text, 1.6f), new("Origin", ExportColKind.Text), new("Destination", ExportColKind.Text), new("Quoted", ExportColKind.Currency), new("Invoiced", ExportColKind.Currency), new("Paid", ExportColKind.Currency), new("Outstanding", ExportColKind.Currency) },
                        Rows = p.Data.Select(x => new object?[] { x.ShipmentNumber, x.BookingDate, x.CustomerName, x.Origin, x.Destination, x.QuotedFreight, x.InvoicedAmount, x.PaidAmount, x.OutstandingAmount }).ToList()
                    }, query);
                }
                case "trip-revenue":
                {
                    var p = await _billingService.GetTripRevenueReportAsync(user, fullQuery, ct);
                    return RenderTableExport(new BillingTableDataset
                    {
                        FileKey = "trip-revenue",
                        Title = "Trip-Wise Revenue Report",
                        TotalRecords = p.Pagination.TotalRecords,
                        Columns = new() { new("Trip #", ExportColKind.Text), new("Trip Date", ExportColKind.Date), new("Vehicle", ExportColKind.Text), new("Transporter", ExportColKind.Text, 1.5f), new("Invoiced Revenue", ExportColKind.Currency), new("Transporter Cost", ExportColKind.Currency), new("Net Margin", ExportColKind.Currency) },
                        Rows = p.Data.Select(x => new object?[] { x.TripNumber, x.TripDate, x.VehicleNumber ?? "-", x.TransporterName ?? "-", x.InvoicedRevenue, x.TransporterCost, x.NetMargin }).ToList()
                    }, query);
                }
                default:
                    throw new InvalidOperationException($"Unsupported billing report export key '{reportKey}'.");
            }
        }

        // ================= RENDERING HELPERS =================

        private LogisticsBillingExportResult RenderTableExport(BillingTableDataset dataset, LogisticsBillingQueryDto query)
        {
            bool isPdf = string.Equals(query.Export?.Trim(), "pdf", StringComparison.OrdinalIgnoreCase);
            return isPdf ? RenderPdfTable(dataset, query) : RenderExcelTable(dataset, query);
        }

        private static LogisticsBillingExportResult RenderExcelTable(BillingTableDataset dataset, LogisticsBillingQueryDto query)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add(SanitizeSheetName(dataset.Title));
            int colCount = Math.Max(1, dataset.Columns.Count);

            ws.Cell(1, 1).Value = dataset.Title;
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Range(1, 1, 1, colCount).Merge();

            ws.Cell(2, 1).Value = SanitizeSpreadsheetText($"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} | Records: {dataset.TotalRecords}");
            ws.Range(2, 1, 2, colCount).Merge();

            const int headerRow = 4;
            for (int c = 0; c < dataset.Columns.Count; c++)
            {
                var cell = ws.Cell(headerRow, c + 1);
                cell.Value = dataset.Columns[c].Header;
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A5F");
            }

            if (dataset.Rows.Count == 0)
            {
                ws.Cell(headerRow + 1, 1).Value = "No records found.";
                ws.Range(headerRow + 1, 1, headerRow + 1, colCount).Merge();
            }
            else
            {
                for (int r = 0; r < dataset.Rows.Count; r++)
                {
                    for (int c = 0; c < dataset.Columns.Count; c++)
                    {
                        WriteExcelCell(ws.Cell(headerRow + 1 + r, c + 1), dataset.Rows[r][c], dataset.Columns[c].Kind);
                    }
                }
            }

            ws.Columns().AdjustToContents(10, 45);
            using var ms = new MemoryStream();
            wb.SaveAs(ms);

            return new LogisticsBillingExportResult
            {
                Content = ms.ToArray(),
                ContentType = ExcelMimeType,
                FileName = $"{dataset.FileKey}-{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx"
            };
        }

        private static LogisticsBillingExportResult RenderPdfTable(BillingTableDataset dataset, LogisticsBillingQueryDto query)
        {
            var cappedRows = dataset.Rows.Take(MaxPdfExportRows).ToList();

            var bytes = Document.Create(c =>
            {
                c.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(20);
                    page.DefaultTextStyle(x => x.FontSize(8));

                    page.Header().Column(col =>
                    {
                        col.Item().Text(dataset.Title).FontSize(13).Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Text($"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}  |  Records: {dataset.TotalRecords}").FontSize(8);
                        col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    });

                    page.Content().PaddingVertical(8).Table(t =>
                    {
                        t.ColumnsDefinition(cols =>
                        {
                            foreach (var colDef in dataset.Columns) cols.RelativeColumn(colDef.Width);
                        });

                        t.Header(h =>
                        {
                            foreach (var colDef in dataset.Columns)
                                h.Cell().Background("#1E3A5F").Padding(4).Text(colDef.Header).FontColor(Colors.White).Bold().FontSize(7.5f);
                        });

                        if (cappedRows.Count == 0)
                        {
                            t.Cell().ColumnSpan((uint)dataset.Columns.Count).Padding(8).Text("No records matched the filters.").Italic();
                        }
                        else
                        {
                            foreach (var r in cappedRows)
                            {
                                for (int idx = 0; idx < dataset.Columns.Count; idx++)
                                {
                                    var colDef = dataset.Columns[idx];
                                    var text = FormatPdfCell(r[idx], colDef.Kind);
                                    var cell = t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3);
                                    if (colDef.Kind is ExportColKind.Int or ExportColKind.Decimal or ExportColKind.Currency)
                                        cell.AlignRight().Text(text);
                                    else
                                        cell.Text(text);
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

            return new LogisticsBillingExportResult
            {
                Content = bytes,
                ContentType = PdfMimeType,
                FileName = $"{dataset.FileKey}-{DateTime.UtcNow:yyyyMMddHHmmss}.pdf"
            };
        }

        private static LogisticsBillingQueryDto CloneForExport(LogisticsBillingQueryDto src, int cap)
        {
            return new LogisticsBillingQueryDto
            {
                Page = 1,
                PageSize = cap,
                Search = src.Search,
                SortBy = src.SortBy,
                SortOrder = src.SortOrder,
                FromDate = src.FromDate,
                ToDate = src.ToDate,
                Status = src.Status,
                PaymentStatus = src.PaymentStatus,
                BranchId = src.BranchId,
                CustomerId = src.CustomerId,
                TransporterId = src.TransporterId,
                FinancialYear = src.FinancialYear,
                Export = src.Export
            };
        }

        public static string SanitizeSpreadsheetText(string? input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            var trimmed = input.TrimStart();
            if (trimmed.Length > 0 && (trimmed[0] == '=' || trimmed[0] == '+' || trimmed[0] == '-' || trimmed[0] == '@' || trimmed[0] == '\t' || trimmed[0] == '\r'))
            {
                return "'" + input;
            }
            return input;
        }

        private static void WriteExcelCell(IXLCell cell, object? value, ExportColKind kind)
        {
            if (value == null) { cell.Value = string.Empty; return; }
            switch (kind)
            {
                case ExportColKind.Int:
                    cell.Value = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    break;
                case ExportColKind.Decimal:
                case ExportColKind.Currency:
                    cell.Value = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                    cell.Style.NumberFormat.Format = "#,##0.00";
                    break;
                case ExportColKind.Date:
                    if (value is DateTime dt) { cell.Value = dt; cell.Style.DateFormat.Format = "yyyy-mm-dd"; }
                    else cell.Value = SanitizeSpreadsheetText(value.ToString());
                    break;
                default:
                    var safe = SanitizeSpreadsheetText(value.ToString());
                    cell.SetValue(safe);
                    if (safe.StartsWith("'", StringComparison.Ordinal)) cell.Style.IncludeQuotePrefix = true;
                    break;
            }
        }

        private static string FormatPdfCell(object? value, ExportColKind kind)
        {
            if (value == null) return "-";
            return kind switch
            {
                ExportColKind.Currency or ExportColKind.Decimal => string.Format(CultureInfo.InvariantCulture, "{0:N2}", Convert.ToDecimal(value, CultureInfo.InvariantCulture)),
                ExportColKind.Int => string.Format(CultureInfo.InvariantCulture, "{0:N0}", Convert.ToInt64(value, CultureInfo.InvariantCulture)),
                ExportColKind.Date when value is DateTime dt => dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                _ => value.ToString() ?? "-"
            };
        }

        private static string SanitizeSheetName(string title)
        {
            var cleaned = new string(title.Where(c => !"[]:*?/\\".Contains(c)).ToArray()).Trim();
            return cleaned.Length > 31 ? cleaned[..31] : (cleaned.Length == 0 ? "Billing" : cleaned);
        }

        private static string SanitizeFileSegment(string value)
        {
            var cleaned = new string(value.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-').ToArray());
            return string.IsNullOrWhiteSpace(cleaned) ? "document" : cleaned;
        }
    }
}
