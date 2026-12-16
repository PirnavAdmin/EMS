using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsRateCardServiceTests
    {
        [Fact]
        public async Task CalculateQuoteAsync_EnforcesSlabBoundariesAndMinChargeFloor()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            db.RateCards.Add(new LogisticsRateCard
            {
                Id = 1,
                OrganizationId = 1,
                RateCardCode = "RC-BASE",
                RateCardName = "Base Card",
                MinCharge = 500m,
                CurrencyCode = "INR",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                IsActive = true,
                Slabs = new List<LogisticsRateCardSlab>
                {
                    new() { OrganizationId = 1, MinWeightKg = 0m, MaxWeightKg = 10m, FlatAmount = 300m },
                    new() { OrganizationId = 1, MinWeightKg = 10m, MaxWeightKg = null, FlatAmount = 900m }
                }
            });
            await db.SaveChangesAsync();

            var service = new LogisticsRateCardService(
                db,
                new LogisticsTestFixture.StubConnectionResolver(1, "ORG1"),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1")));

            // 5 kg hits [0, 10) -> Flat 300, MinCharge 500 -> Final 500
            var lowQuote = await service.CalculateQuoteAsync(new CalculateRateQuoteRequestDto { WeightKg = 5m });
            Assert.Equal(300m, lowQuote.TierFlatAmount);
            Assert.Equal(500m, lowQuote.FinalCharge);

            // 10 kg is exclusive on [0, 10), so it hits [10, null) -> Flat 900
            var boundaryQuote = await service.CalculateQuoteAsync(new CalculateRateQuoteRequestDto { WeightKg = 10m });
            Assert.Equal(10m, boundaryQuote.MatchedMinWeightKg);
            Assert.Equal(900m, boundaryQuote.FinalCharge);
        }

        [Fact]
        public async Task CalculateQuoteAsync_SelectsMostSpecificAndRejectsAmbiguousTie()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            db.RateCards.AddRange(
                new LogisticsRateCard
                {
                    Id = 1,
                    OrganizationId = 1,
                    RateCardCode = "RC-GEN",
                    RateCardName = "General",
                    MinCharge = 100m,
                    EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                    IsActive = true,
                    Slabs = new List<LogisticsRateCardSlab>
                    {
                        new() { OrganizationId = 1, MinWeightKg = 0m, MaxWeightKg = null, FlatAmount = 200m }
                    }
                },
                new LogisticsRateCard
                {
                    Id = 2,
                    OrganizationId = 1,
                    RateCardCode = "RC-CUST",
                    RateCardName = "Customer Specific",
                    CustomerId = 55,
                    MinCharge = 100m,
                    EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                    IsActive = true,
                    Slabs = new List<LogisticsRateCardSlab>
                    {
                        new() { OrganizationId = 1, MinWeightKg = 0m, MaxWeightKg = null, FlatAmount = 450m }
                    }
                });
            await db.SaveChangesAsync();

            var service = new LogisticsRateCardService(
                db,
                new LogisticsTestFixture.StubConnectionResolver(1, "ORG1"),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1")));

            var specific = await service.CalculateQuoteAsync(new CalculateRateQuoteRequestDto
            {
                CustomerId = 55,
                WeightKg = 12m
            });
            Assert.Equal("RC-CUST", specific.RateCardCode);

            // Add another customer-specific card with identical specificity -> must reject
            db.RateCards.Add(new LogisticsRateCard
            {
                Id = 3,
                OrganizationId = 1,
                RateCardCode = "RC-CUST-DUP",
                RateCardName = "Duplicate Specificity",
                CustomerId = 55,
                MinCharge = 100m,
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                IsActive = true,
                Slabs = new List<LogisticsRateCardSlab>
                {
                    new() { OrganizationId = 1, MinWeightKg = 0m, MaxWeightKg = null, FlatAmount = 460m }
                }
            });
            await db.SaveChangesAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.CalculateQuoteAsync(new CalculateRateQuoteRequestDto
                {
                    CustomerId = 55,
                    WeightKg = 12m
                }));
        }

        [Fact]
        public void ValidateSlabs_RejectsOverlappingSlabs()
        {
            var slabs = new List<LogisticsRateCardSlabDto>
            {
                new() { MinWeightKg = 0m, MaxWeightKg = 15m, FlatAmount = 100m },
                new() { MinWeightKg = 10m, MaxWeightKg = 20m, FlatAmount = 200m }
            };

            Assert.Throws<ArgumentException>(() => LogisticsRateCardService.ValidateSlabs(slabs));
        }
    }
}
