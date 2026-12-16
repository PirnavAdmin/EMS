using System;
using System.Collections.Generic;
using EmployeeManagementSystem.Models.Logistics;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace EmployeeManagementSystem.Documents.Logistics
{
    public sealed class LorryReceiptDocument : IDocument
    {
        private readonly Consignment _consignment;
        private readonly Booking _booking;
        private readonly string _organizationCode;

        public LorryReceiptDocument(
            Consignment consignment,
            Booking booking,
            string organizationCode)
        {
            _consignment = consignment;
            _booking = booking;
            _organizationCode = organizationCode;
        }

        public DocumentMetadata GetMetadata() => new()
        {
            Title = $"Lorry Receipt {_consignment.LrNumber}",
            Subject = "Logistics Lorry Receipt (LR)"
        };

        public void Compose(IDocumentContainer container)
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("LORRY RECEIPT (LR)").FontSize(18).Bold();
                            left.Item().Text($"Organization: {_organizationCode}").FontSize(10);
                        });
                        row.ConstantItem(200).AlignRight().Column(right =>
                        {
                            right.Item().Text($"LR No: {_consignment.LrNumber}").Bold();
                            right.Item().Text($"Booking: {_booking.BookingNumber}");
                            right.Item().Text($"Date (UTC): {_consignment.CreatedAtUtc:yyyy-MM-dd HH:mm}");
                        });
                    });
                    col.Item().PaddingTop(8).LineHorizontal(1);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn();
                            columns.RelativeColumn();
                        });

                        table.Cell().Border(1).Padding(6).Column(c =>
                        {
                            c.Item().Text("Consignor").Bold();
                            c.Item().Text(_consignment.ConsignorNameSnapshot);
                            c.Item().Text($"Origin: {_consignment.OriginCitySnapshot}");
                        });

                        table.Cell().Border(1).Padding(6).Column(c =>
                        {
                            c.Item().Text("Delivery / Consignee Location").Bold();
                            c.Item().Text(_consignment.ConsigneeLocationSnapshot);
                            c.Item().Text($"Destination: {_consignment.DestinationCitySnapshot}");
                        });
                    });

                    col.Item().Text("Cargo Summary").Bold().FontSize(11);

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(35);
                            columns.RelativeColumn(3);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("#").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Description").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Pkg Type").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(4).AlignRight().Text("Qty").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(4).AlignRight().Text("Weight (kg)").Bold();
                        });

                        foreach (var item in _booking.Items ?? (IEnumerable<BookingItem>)Array.Empty<BookingItem>())
                        {
                            table.Cell().BorderBottom(0.5f).Padding(4).Text(item.LineNumber.ToString());
                            table.Cell().BorderBottom(0.5f).Padding(4).Text(item.ItemDescription);
                            table.Cell().BorderBottom(0.5f).Padding(4).Text(item.PackageType ?? "-");
                            table.Cell().BorderBottom(0.5f).Padding(4).AlignRight().Text(item.Quantity.ToString());
                            table.Cell().BorderBottom(0.5f).Padding(4).AlignRight().Text(item.WeightKg.ToString("N3"));
                        }
                    });

                    col.Item().PaddingTop(8).AlignRight().Column(totals =>
                    {
                        totals.Item().Text($"Total Packages: {_consignment.TotalPackages}");
                        totals.Item().Text($"Total Weight: {_consignment.TotalWeightKg:N3} kg");
                        totals.Item().Text($"Freight Amount: {_consignment.CurrencyCode} {_consignment.FreightAmount:N2}").Bold();
                    });
                });

                page.Footer().AlignCenter().Text("System-generated Lorry Receipt — PeopleHRSync Logistics").FontSize(8);
            });
        }
    }
}
