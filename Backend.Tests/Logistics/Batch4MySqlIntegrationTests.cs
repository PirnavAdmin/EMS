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
    [Trait("Category", "MySqlIntegration")]
    public class Batch4MySqlIntegrationTests
    {
        private static (
            LogisticsTestFixture.StubConnectionResolver Resolver,
            LogisticsTestFixture.StubFeatureFlagService Flag,
            IHttpContextAccessor Accessor) CreateDeps(int orgId, string orgCode)
        {
            return (
                new LogisticsTestFixture.StubConnectionResolver(orgId, orgCode),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(
                    LogisticsTestFixture.CreateAuthenticatedUser(orgId, orgCode, "Admin")));
        }

        [Fact]
        public async Task K_MySql_ConcurrentGrnReceiptsAndReversal_PreservesExactBalanceAndLedger()
        {
            const int orgId = 9301;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9301");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);

            try
            {
                var (r, f, a) = CreateDeps(orgId, "ORG9301");
                var whSvc = new WarehouseInboundService(setupDb, r, f, a);
                var wh = await whSvc.CreateWarehouseAsync(new CreateWarehouseDto { WarehouseCode = "WH9301", WarehouseName = "WH 9301" });
                var z = await whSvc.CreateZoneAsync(wh.Id, new CreateWarehouseZoneDto { ZoneCode = "Z1", ZoneName = "Zone 1" });
                var rack = await whSvc.CreateRackAsync(z.Id, new CreateWarehouseRackDto { RackCode = "R1" });
                var bin = await whSvc.CreateBinAsync(rack.Id, new CreateWarehouseBinDto { BinCode = "B1" });
                var item = await whSvc.CreateItemAsync(new CreateLogisticsItemDto { ItemCode = "SKU9301", ItemName = "Item", UnitOfMeasure = "PCS" });

                var grn1 = await whSvc.CreateGrnDraftAsync(new CreateGrnDto
                {
                    WarehouseId = wh.Id,
                    Lines = new List<GrnLineInputDto> { new() { ItemId = item.Id, BinId = bin.Id, ReceivedQuantity = 10m, AcceptedQuantity = 10m } }
                });
                var grn2 = await whSvc.CreateGrnDraftAsync(new CreateGrnDto
                {
                    WarehouseId = wh.Id,
                    Lines = new List<GrnLineInputDto> { new() { ItemId = item.Id, BinId = bin.Id, ReceivedQuantity = 15m, AcceptedQuantity = 15m } }
                });

                async Task PostAsync(int grnId)
                {
                    using var db = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9301");
                    var (res, flg, acc) = CreateDeps(orgId, "ORG9301");
                    await new WarehouseInboundService(db, res, flg, acc).PostGrnAsync(grnId);
                }

                // Concurrent receipts against the SAME (Warehouse, Bin, Item) stock identity
                await Task.WhenAll(PostAsync(grn1.Id), PostAsync(grn2.Id));

                var bal = await setupDb.StockBalances.AsNoTracking().FirstAsync(b => b.OrganizationId == orgId && b.ItemId == item.Id);
                Assert.Equal(25m, bal.AvailableQuantity);

                await whSvc.ReverseGrnAsync(grn1.Id, new ReverseDocumentDto { Reason = "Shortage check" });
                bal = await setupDb.StockBalances.AsNoTracking().FirstAsync(b => b.OrganizationId == orgId && b.ItemId == item.Id);
                Assert.Equal(15m, bal.AvailableQuantity);
                Assert.Equal(3, await setupDb.StockLedgerEntries.CountAsync(l => l.OrganizationId == orgId && l.ItemId == item.Id));
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            }
        }

        [Fact]
        public async Task L_MySql_ConcurrentTransferAllocationAndInTransitAndAudit()
        {
            const int orgId = 9302;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9302");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);

            try
            {
                var (r, f, a) = CreateDeps(orgId, "ORG9302");
                var whSvc = new WarehouseInboundService(setupDb, r, f, a);
                var invSvc = new InventoryControlService(setupDb, r, f, a);

                var wh1 = await whSvc.CreateWarehouseAsync(new CreateWarehouseDto { WarehouseCode = "WH1", WarehouseName = "Src" });
                var z1 = await whSvc.CreateZoneAsync(wh1.Id, new CreateWarehouseZoneDto { ZoneCode = "Z1", ZoneName = "Z1" });
                var r1 = await whSvc.CreateRackAsync(z1.Id, new CreateWarehouseRackDto { RackCode = "R1" });
                var b1 = await whSvc.CreateBinAsync(r1.Id, new CreateWarehouseBinDto { BinCode = "B1" });

                var wh2 = await whSvc.CreateWarehouseAsync(new CreateWarehouseDto { WarehouseCode = "WH2", WarehouseName = "Dst" });
                var z2 = await whSvc.CreateZoneAsync(wh2.Id, new CreateWarehouseZoneDto { ZoneCode = "Z2", ZoneName = "Z2" });
                var r2 = await whSvc.CreateRackAsync(z2.Id, new CreateWarehouseRackDto { RackCode = "R2" });
                var b2 = await whSvc.CreateBinAsync(r2.Id, new CreateWarehouseBinDto { BinCode = "B2" });

                var item = await whSvc.CreateItemAsync(new CreateLogisticsItemDto { ItemCode = "SKU9302", ItemName = "Item", UnitOfMeasure = "PCS" });

                var grn = await whSvc.CreateGrnDraftAsync(new CreateGrnDto
                {
                    WarehouseId = wh1.Id,
                    Lines = new List<GrnLineInputDto> { new() { ItemId = item.Id, BinId = b1.Id, ReceivedQuantity = 10m, AcceptedQuantity = 10m } }
                });
                await whSvc.PostGrnAsync(grn.Id);

                var trf1 = await invSvc.CreateTransferDraftAsync(new CreateStockTransferDto
                {
                    SourceWarehouseId = wh1.Id,
                    DestinationWarehouseId = wh2.Id,
                    Lines = new List<StockTransferLineInputDto> { new() { ItemId = item.Id, SourceBinId = b1.Id, DestinationBinId = b2.Id, Quantity = 8m } }
                });
                var trf2 = await invSvc.CreateTransferDraftAsync(new CreateStockTransferDto
                {
                    SourceWarehouseId = wh1.Id,
                    DestinationWarehouseId = wh2.Id,
                    Lines = new List<StockTransferLineInputDto> { new() { ItemId = item.Id, SourceBinId = b1.Id, DestinationBinId = b2.Id, Quantity = 8m } }
                });

                async Task<bool> TryDispatchAsync(int trfId)
                {
                    using var db = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9302");
                    var (res, flg, acc) = CreateDeps(orgId, "ORG9302");
                    try
                    {
                        await new InventoryControlService(db, res, flg, acc).DispatchTransferAsync(trfId);
                        return true;
                    }
                    catch (InvalidOperationException)
                    {
                        return false;
                    }
                }

                // Concurrent dispatch of two 8-unit transfers against 10 available units -> exactly 1 succeeds
                var results = await Task.WhenAll(TryDispatchAsync(trf1.Id), TryDispatchAsync(trf2.Id));
                Assert.Equal(1, results.Count(x => x));
                Assert.Equal(1, results.Count(x => !x));

                var winnerId = results[0] ? trf1.Id : trf2.Id;
                await invSvc.ReceiveTransferAsync(winnerId);

                var dstBal = await setupDb.StockBalances.AsNoTracking().FirstAsync(b => b.OrganizationId == orgId && b.WarehouseId == wh2.Id && b.ItemId == item.Id);
                Assert.Equal(8m, dstBal.AvailableQuantity);

                // Stock audit at WH2: counted 6 -> variance -2
                var audit = await invSvc.CreateStockAuditDraftAsync(new CreateStockAuditDto
                {
                    WarehouseId = wh2.Id,
                    Lines = new List<StockAuditLineInputDto> { new() { ItemId = item.Id, BinId = b2.Id, CountedQuantity = 6m } }
                });
                await invSvc.PostStockAuditAsync(audit.Id);
                dstBal = await setupDb.StockBalances.AsNoTracking().FirstAsync(b => b.OrganizationId == orgId && b.WarehouseId == wh2.Id && b.ItemId == item.Id);
                Assert.Equal(6m, dstBal.AvailableQuantity);
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            }
        }

        [Fact]
        public async Task M_MySql_PickPackOutwardDocumentsQueryAndCompositeFkIsolation()
        {
            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
            const int orgA = 9303;
            const int orgB = 9304;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgA, "ORG9303");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgA);
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgB);

            try
            {
                var (r, f, a) = CreateDeps(orgA, "ORG9303");
                var whSvc = new WarehouseInboundService(setupDb, r, f, a);
                var invSvc = new InventoryControlService(setupDb, r, f, a);
                var docSvc = new LogisticsDocumentService(setupDb, new ConsignmentService(setupDb, r, f, a), r, f, a);
                var querySvc = new OpsQueryService(setupDb, r, f, a);

                var wh = await whSvc.CreateWarehouseAsync(new CreateWarehouseDto { WarehouseCode = "WH9303", WarehouseName = "WH" });
                var z = await whSvc.CreateZoneAsync(wh.Id, new CreateWarehouseZoneDto { ZoneCode = "Z1", ZoneName = "Z1" });
                var rack = await whSvc.CreateRackAsync(z.Id, new CreateWarehouseRackDto { RackCode = "R1" });
                var bin = await whSvc.CreateBinAsync(rack.Id, new CreateWarehouseBinDto { BinCode = "B1" });
                var item = await whSvc.CreateItemAsync(new CreateLogisticsItemDto { ItemCode = "SKU9303", ItemName = "Item", UnitOfMeasure = "PCS" });

                var grn = await whSvc.CreateGrnDraftAsync(new CreateGrnDto
                {
                    WarehouseId = wh.Id,
                    Lines = new List<GrnLineInputDto> { new() { ItemId = item.Id, BinId = bin.Id, ReceivedQuantity = 12m, AcceptedQuantity = 12m } }
                });
                await whSvc.PostGrnAsync(grn.Id);

                var pick = await invSvc.CreatePickListDraftAsync(new CreatePickListDto
                {
                    WarehouseId = wh.Id,
                    Lines = new List<PickListLineInputDto> { new() { ItemId = item.Id, BinId = bin.Id, RequestedQuantity = 5m } }
                });
                await invSvc.CompletePickListAsync(pick.Id, new CompletePickListDto
                {
                    Lines = new List<CompletePickLineDto> { new() { PickListLineId = pick.Lines.First().Id, PickedQuantity = 5m } }
                });

                var pack = await invSvc.CreatePackingAsync(new CreatePackingDto { PickListId = pick.Id, PackageCount = 1 });
                var outward = await invSvc.PostOutwardAsync(new CreateOutwardDto { PackingRecordId = pack.Id, ClientOperationId = "out-9303" });

                // Duplicate outward without matching ClientOperationId rejected
                await Assert.ThrowsAsync<InvalidOperationException>(() => invSvc.PostOutwardAsync(new CreateOutwardDto { PackingRecordId = pack.Id }));

                // QuestPDF documents generated from MySQL records
                var gatePass = await docSvc.GenerateGatePassPdfAsync(outward.Id);
                Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(gatePass.Content, 0, 5));

                // OpsQueryService pagination
                var ledgerPage = await querySvc.GetStockLedgerAsync(1, 10, wh.Id, item.Id);
                Assert.Equal(3, ledgerPage.TotalCount);

                // Composite FK prevents OrgB StockBalance referencing OrgA Warehouse/Bin/Item
                setupDb.StockBalances.Add(new StockBalance
                {
                    OrganizationId = orgB,
                    WarehouseId = wh.Id,
                    BinId = bin.Id,
                    ItemId = item.Id,
                    AvailableQuantity = 1m,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                await Assert.ThrowsAsync<DbUpdateException>(() => setupDb.SaveChangesAsync());
                setupDb.ChangeTracker.Clear();

                // OrgB OpsQueryService sees 0 balances
                using var dbB = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgB, "ORG9304");
                var (rB, fB, aB) = CreateDeps(orgB, "ORG9304");
                Assert.Empty((await new OpsQueryService(dbB, rB, fB, aB).GetStockBalancesAsync()).Items);
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgA);
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgB);
            }
        }
    }
}
