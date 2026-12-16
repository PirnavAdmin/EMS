using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class WarehouseAndInventoryTests
    {
        private static (
            LogisticsOpsDbContext Db,
            LogisticsTestFixture.StubConnectionResolver Resolver,
            LogisticsTestFixture.StubFeatureFlagService Flag,
            IHttpContextAccessor Accessor) CreateEnv(int orgId = 601, string orgCode = "ORG601", bool flagEnabled = true)
        {
            var db = LogisticsTestFixture.CreateLogisticsDbContext();
            var resolver = new LogisticsTestFixture.StubConnectionResolver(orgId, orgCode);
            var flag = new LogisticsTestFixture.StubFeatureFlagService(flagEnabled);
            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(
                LogisticsTestFixture.CreateAuthenticatedUser(orgId, orgCode, "Admin"));
            return (db, resolver, flag, accessor);
        }

        private static async Task<(LogisticsWarehouse Wh1, WarehouseBin Bin1, LogisticsWarehouse Wh2, WarehouseBin Bin2, LogisticsItemMaster Item)> SeedWarehouseSetupAsync(
            WarehouseInboundService whSvc)
        {
            var wh1 = await whSvc.CreateWarehouseAsync(new CreateWarehouseDto { WarehouseCode = "WH1", WarehouseName = "Main WH" });
            var z1 = await whSvc.CreateZoneAsync(wh1.Id, new CreateWarehouseZoneDto { ZoneCode = "Z1", ZoneName = "Zone 1" });
            var r1 = await whSvc.CreateRackAsync(z1.Id, new CreateWarehouseRackDto { RackCode = "R1" });
            var bin1 = await whSvc.CreateBinAsync(r1.Id, new CreateWarehouseBinDto { BinCode = "B1" });

            var wh2 = await whSvc.CreateWarehouseAsync(new CreateWarehouseDto { WarehouseCode = "WH2", WarehouseName = "Dest WH" });
            var z2 = await whSvc.CreateZoneAsync(wh2.Id, new CreateWarehouseZoneDto { ZoneCode = "Z2", ZoneName = "Zone 2" });
            var r2 = await whSvc.CreateRackAsync(z2.Id, new CreateWarehouseRackDto { RackCode = "R2" });
            var bin2 = await whSvc.CreateBinAsync(r2.Id, new CreateWarehouseBinDto { BinCode = "B2" });

            var item = await whSvc.CreateItemAsync(new CreateLogisticsItemDto { ItemCode = "SKU-1", ItemName = "Widget", UnitOfMeasure = "PCS" });
            return (wh1, bin1, wh2, bin2, item);
        }

        [Fact]
        public async Task GrnWorkflow_PostReverseAndDeactivationGuard_WorkCorrectly()
        {
            var (db, res, flg, acc) = CreateEnv();
            var whSvc = new WarehouseInboundService(db, res, flg, acc);
            var (wh1, bin1, _, _, item) = await SeedWarehouseSetupAsync(whSvc);

            // Invalid line sum rejected
            await Assert.ThrowsAsync<ArgumentException>(() => whSvc.CreateGrnDraftAsync(new CreateGrnDto
            {
                WarehouseId = wh1.Id,
                Lines = new List<GrnLineInputDto>
                {
                    new() { ItemId = item.Id, BinId = bin1.Id, ReceivedQuantity = 10m, AcceptedQuantity = 5m, DamagedQuantity = 1m, RejectedQuantity = 1m }
                }
            }));

            var grn = await whSvc.CreateGrnDraftAsync(new CreateGrnDto
            {
                WarehouseId = wh1.Id,
                ClientOperationId = "grn-op-1",
                Lines = new List<GrnLineInputDto>
                {
                    new() { ItemId = item.Id, BinId = bin1.Id, ReceivedQuantity = 10m, AcceptedQuantity = 8m, DamagedQuantity = 2m, RejectedQuantity = 0m }
                }
            });

            var posted = await whSvc.PostGrnAsync(grn.Id);
            Assert.Equal("Posted", posted.Status);

            // Duplicate posting rejected
            await Assert.ThrowsAsync<InvalidOperationException>(() => whSvc.PostGrnAsync(grn.Id));

            // Warehouse cannot be deactivated while stock > 0
            await Assert.ThrowsAsync<InvalidOperationException>(() => whSvc.SetWarehouseActiveAsync(wh1.Id, false));

            var bal = await db.StockBalances.FirstAsync(b => b.WarehouseId == wh1.Id && b.BinId == bin1.Id && b.ItemId == item.Id);
            Assert.Equal(8m, bal.AvailableQuantity);

            // Reversal creates compensating entry and returns balance to 0
            var reversed = await whSvc.ReverseGrnAsync(grn.Id, new ReverseDocumentDto { Reason = "Entry error" });
            Assert.Equal("Reversed", reversed.Status);
            Assert.Equal(0m, bal.AvailableQuantity);
            Assert.Equal(2, await db.StockLedgerEntries.CountAsync(l => l.SourceDocumentId == grn.Id));

            // Now deactivation succeeds
            var deactivated = await whSvc.SetWarehouseActiveAsync(wh1.Id, false);
            Assert.False(deactivated.IsActive);
        }

        [Fact]
        public async Task InventoryControl_AdjustmentTransferPickPackOutwardAndAudit_ReconcileWithoutDoubleDeduction()
        {
            var (db, res, flg, acc) = CreateEnv();
            var whSvc = new WarehouseInboundService(db, res, flg, acc);
            var invSvc = new InventoryControlService(db, res, flg, acc);
            var (wh1, bin1, wh2, bin2, item) = await SeedWarehouseSetupAsync(whSvc);

            // Seed 20 units via GRN
            var grn = await whSvc.CreateGrnDraftAsync(new CreateGrnDto
            {
                WarehouseId = wh1.Id,
                Lines = new List<GrnLineInputDto> { new() { ItemId = item.Id, BinId = bin1.Id, ReceivedQuantity = 20m, AcceptedQuantity = 20m } }
            });
            await whSvc.PostGrnAsync(grn.Id);

            // Negative adjustment exceeding stock fails
            var badAdj = await invSvc.CreateAdjustmentDraftAsync(new CreateStockAdjustmentDto
            {
                WarehouseId = wh1.Id,
                ReasonCode = "Shrinkage",
                Lines = new List<StockAdjustmentLineInputDto> { new() { ItemId = item.Id, BinId = bin1.Id, QuantityDelta = -25m } }
            });
            await Assert.ThrowsAsync<InvalidOperationException>(() => invSvc.PostAdjustmentAsync(badAdj.Id));

            // Positive adjustment +5 -> Available = 25
            var goodAdj = await invSvc.CreateAdjustmentDraftAsync(new CreateStockAdjustmentDto
            {
                WarehouseId = wh1.Id,
                ReasonCode = "Found",
                Lines = new List<StockAdjustmentLineInputDto> { new() { ItemId = item.Id, BinId = bin1.Id, QuantityDelta = 5m } }
            });
            await invSvc.PostAdjustmentAsync(goodAdj.Id);

            // Transfer 10 from WH1->WH2: InTransit = 10, WH1 Available = 15
            var trf = await invSvc.CreateTransferDraftAsync(new CreateStockTransferDto
            {
                SourceWarehouseId = wh1.Id,
                DestinationWarehouseId = wh2.Id,
                Lines = new List<StockTransferLineInputDto> { new() { ItemId = item.Id, SourceBinId = bin1.Id, DestinationBinId = bin2.Id, Quantity = 10m } }
            });
            await invSvc.DispatchTransferAsync(trf.Id);
            var srcBal = await db.StockBalances.FirstAsync(b => b.WarehouseId == wh1.Id && b.BinId == bin1.Id && b.ItemId == item.Id);
            Assert.Equal(15m, srcBal.AvailableQuantity);
            Assert.Equal(10m, srcBal.InTransitQuantity);

            // Receive transfer -> WH1 InTransit = 0, WH2 Available = 10
            await invSvc.ReceiveTransferAsync(trf.Id);
            var dstBal = await db.StockBalances.FirstAsync(b => b.WarehouseId == wh2.Id && b.BinId == bin2.Id && b.ItemId == item.Id);
            Assert.Equal(0m, srcBal.InTransitQuantity);
            Assert.Equal(10m, dstBal.AvailableQuantity);

            // Pick 6 from WH1 -> Available = 9, Reserved = 6
            var pick = await invSvc.CreatePickListDraftAsync(new CreatePickListDto
            {
                WarehouseId = wh1.Id,
                Lines = new List<PickListLineInputDto> { new() { ItemId = item.Id, BinId = bin1.Id, RequestedQuantity = 6m } }
            });
            await invSvc.CompletePickListAsync(pick.Id, new CompletePickListDto
            {
                Lines = new List<CompletePickLineDto> { new() { PickListLineId = pick.Lines.First().Id, PickedQuantity = 6m } }
            });
            Assert.Equal(9m, srcBal.AvailableQuantity);
            Assert.Equal(6m, srcBal.ReservedQuantity);

            // Pack & Outward -> Reserved = 0, Available still 9 (no double deduction!)
            var pack = await invSvc.CreatePackingAsync(new CreatePackingDto { PickListId = pick.Id, PackageCount = 2, PackageReference = "BOX-A" });
            var outward = await invSvc.PostOutwardAsync(new CreateOutwardDto { PackingRecordId = pack.Id, ClientOperationId = "out-op-1" });
            Assert.Equal(0m, srcBal.ReservedQuantity);
            Assert.Equal(9m, srcBal.AvailableQuantity);

            // Idempotent outward retry returns same OutwardDispatch
            var outwardRetry = await invSvc.PostOutwardAsync(new CreateOutwardDto { PackingRecordId = pack.Id, ClientOperationId = "out-op-1" });
            Assert.Equal(outward.Id, outwardRetry.Id);

            // Stock Audit at WH1: Counted = 11 -> Variance = +2 -> Available = 11
            var audit = await invSvc.CreateStockAuditDraftAsync(new CreateStockAuditDto
            {
                WarehouseId = wh1.Id,
                Lines = new List<StockAuditLineInputDto> { new() { ItemId = item.Id, BinId = bin1.Id, CountedQuantity = 11m } }
            });
            await invSvc.PostStockAuditAsync(audit.Id);
            Assert.Equal(11m, srcBal.AvailableQuantity);
            await Assert.ThrowsAsync<InvalidOperationException>(() => invSvc.PostStockAuditAsync(audit.Id));
        }

        [Fact]
        public async Task DocumentsAndOpsQuery_GenerateValidPdfsAndEnforceTenantIsolation()
        {
            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
            var (db, res, flg, acc) = CreateEnv(601, "ORG601");
            var whSvc = new WarehouseInboundService(db, res, flg, acc);
            var invSvc = new InventoryControlService(db, res, flg, acc);
            var consSvc = new ConsignmentService(db, res, flg, acc);
            var docSvc = new LogisticsDocumentService(db, consSvc, res, flg, acc);
            var querySvc = new OpsQueryService(db, res, flg, acc);

            var (wh1, bin1, _, _, item) = await SeedWarehouseSetupAsync(whSvc);
            var grn = await whSvc.CreateGrnDraftAsync(new CreateGrnDto
            {
                WarehouseId = wh1.Id,
                Lines = new List<GrnLineInputDto> { new() { ItemId = item.Id, BinId = bin1.Id, ReceivedQuantity = 5m, AcceptedQuantity = 5m } }
            });
            await whSvc.PostGrnAsync(grn.Id);

            var pick = await invSvc.CreatePickListDraftAsync(new CreatePickListDto
            {
                WarehouseId = wh1.Id,
                Lines = new List<PickListLineInputDto> { new() { ItemId = item.Id, BinId = bin1.Id, RequestedQuantity = 3m } }
            });
            await invSvc.CompletePickListAsync(pick.Id, new CompletePickListDto
            {
                Lines = new List<CompletePickLineDto> { new() { PickListLineId = pick.Lines.First().Id, PickedQuantity = 3m } }
            });
            var pack = await invSvc.CreatePackingAsync(new CreatePackingDto { PickListId = pick.Id, PackageCount = 1 });
            var outward = await invSvc.PostOutwardAsync(new CreateOutwardDto { PackingRecordId = pack.Id });

            var grnPdf = await docSvc.GenerateGrnPdfAsync(grn.Id);
            var labelPdf = await docSvc.GeneratePackingLabelPdfAsync(pack.Id);
            var gatePassPdf = await docSvc.GenerateGatePassPdfAsync(outward.Id);

            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(grnPdf.Content, 0, 5));
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(labelPdf.Content, 0, 5));
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(gatePassPdf.Content, 0, 5));

            var balances = await querySvc.GetStockBalancesAsync(1, 10, wh1.Id, item.Id);
            Assert.Single(balances.Items);
            Assert.Equal(2m, balances.Items[0].AvailableQuantity);

            // Cross-tenant query isolation
            var resOther = new LogisticsTestFixture.StubConnectionResolver(602, "ORG602");
            var accOther = LogisticsTestFixture.CreateHttpContextAccessor(
                LogisticsTestFixture.CreateAuthenticatedUser(602, "ORG602", "Admin"));
            var queryOther = new OpsQueryService(db, resOther, flg, accOther);
            var docOther = new LogisticsDocumentService(db, consSvc, resOther, flg, accOther);

            Assert.Empty((await queryOther.GetStockBalancesAsync()).Items);
            await Assert.ThrowsAsync<InvalidOperationException>(() => docOther.GenerateGrnPdfAsync(grn.Id));
        }
    }
}
