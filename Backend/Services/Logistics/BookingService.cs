using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class BookingService : LogisticsServiceBase, IBookingService
    {
        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly ILogisticsRateCardService _rateCardService;

        public BookingService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsRateCardService rateCardService,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
            _rateCardService = rateCardService;
        }

        public async Task<LogisticsPagedResult<Booking>> GetAllAsync(
            int page = 1,
            int pageSize = 20,
            string? search = null,
            string? status = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.Bookings
                .AsNoTracking()
                .Include(b => b.Items.OrderBy(i => i.LineNumber))
                .Where(b => b.OrganizationId == tenant.OrganizationId && !b.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(b =>
                    b.BookingNumber.ToLower().Contains(term) ||
                    (b.ExternalReference != null && b.ExternalReference.ToLower().Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                query = query.Where(b => b.Status.ToLower() == s);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(b => b.CreatedAtUtc)
                .ThenByDescending(b => b.Id)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<Booking>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<Booking?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.Bookings
                .AsNoTracking()
                .Include(b => b.Items.OrderBy(i => i.LineNumber))
                .FirstOrDefaultAsync(b => b.OrganizationId == tenant.OrganizationId && b.Id == id && !b.IsDeleted, cancellationToken);
        }

        public async Task<Booking> CreateAsync(CreateBookingDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await CreateInternalAsync(tenant.OrganizationId, dto, bulkImportBatchId: null, cancellationToken);
        }

        internal async Task<Booking> CreateInternalAsync(
            int organizationId,
            CreateBookingDto dto,
            int? bulkImportBatchId,
            CancellationToken cancellationToken)
        {
            var extRef = string.IsNullOrWhiteSpace(dto.ExternalReference) ? null : dto.ExternalReference.Trim();
            if (extRef != null)
            {
                // Match DB unique constraint UX_logistics_bookings_Org_ExternalReference (soft-deleted references cannot be reused)
                var duplicateExt = await _logisticsDb.Bookings
                    .AsNoTracking()
                    .AnyAsync(b => b.OrganizationId == organizationId && b.ExternalReference == extRef, cancellationToken);
                if (duplicateExt)
                {
                    throw new InvalidOperationException($"Duplicate ExternalReference '{extRef}' already exists in this organization.");
                }
            }

            await ValidateBookingReferencesAsync(
                organizationId,
                dto.CustomerId,
                dto.RouteId,
                dto.PickupLocationId,
                dto.DeliveryLocationId,
                cancellationToken);

            var (totalWeightKg, totalVolumeCbm, totalPackages, items) = ValidateAndBuildItems(organizationId, dto.Items);

            var quote = await _rateCardService.CalculateQuoteAsync(new CalculateRateQuoteRequestDto
            {
                CustomerId = dto.CustomerId,
                RouteId = dto.RouteId,
                OriginLocationId = dto.PickupLocationId,
                DestinationLocationId = dto.DeliveryLocationId,
                VehicleType = dto.VehicleType,
                WeightKg = totalWeightKg,
                EffectiveAtUtc = DateTime.UtcNow
            }, cancellationToken);

            var booking = new Booking
            {
                OrganizationId = organizationId,
                BookingNumber = $"BK-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
                ExternalReference = extRef,
                CustomerId = dto.CustomerId,
                RouteId = dto.RouteId,
                PickupLocationId = dto.PickupLocationId,
                DeliveryLocationId = dto.DeliveryLocationId,
                VehicleType = string.IsNullOrWhiteSpace(dto.VehicleType) ? null : dto.VehicleType.Trim(),
                Status = "Confirmed",
                TotalWeightKg = totalWeightKg,
                TotalVolumeCbm = totalVolumeCbm,
                TotalPackages = totalPackages,
                RateCardId = quote.RateCardId,
                RateCardCodeSnapshot = quote.RateCardCode,
                RateCardNameSnapshot = quote.RateCardName,
                MatchedMinWeightKgSnapshot = quote.MatchedMinWeightKg,
                MatchedMaxWeightKgSnapshot = quote.MatchedMaxWeightKg,
                TierFlatAmountSnapshot = quote.TierFlatAmount,
                MinChargeSnapshot = quote.MinCharge,
                CalculatedFreightAmount = quote.FinalCharge,
                CurrencyCode = quote.CurrencyCode,
                PricedAtUtc = DateTime.UtcNow,
                BulkImportBatchId = bulkImportBatchId,
                Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim(),
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                Items = items
            };

            _logisticsDb.Bookings.Add(booking);
            try
            {
                await _logisticsDb.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                // Prevent failed Booking/BookingItem entries from poisoning subsequent saves on the same DbContext
                foreach (var item in booking.Items)
                {
                    _logisticsDb.Entry(item).State = EntityState.Detached;
                }
                _logisticsDb.Entry(booking).State = EntityState.Detached;
                throw;
            }
            return booking;
        }

        public async Task<Booking?> UpdateAsync(int id, UpdateBookingDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var booking = await _logisticsDb.Bookings
                .Include(b => b.Items)
                .FirstOrDefaultAsync(b => b.OrganizationId == tenant.OrganizationId && b.Id == id && !b.IsDeleted, cancellationToken);

            if (booking == null)
            {
                return null;
            }

            if (!string.Equals(booking.Status, "Draft", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(booking.Status, "Confirmed", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Booking '{booking.BookingNumber}' cannot be updated in status '{booking.Status}'.");
            }

            await ValidateBookingReferencesAsync(
                tenant.OrganizationId,
                booking.CustomerId,
                dto.RouteId,
                dto.PickupLocationId,
                dto.DeliveryLocationId,
                cancellationToken);

            var (totalWeightKg, totalVolumeCbm, totalPackages, newItems) = ValidateAndBuildItems(tenant.OrganizationId, dto.Items);

            var quote = await _rateCardService.CalculateQuoteAsync(new CalculateRateQuoteRequestDto
            {
                CustomerId = booking.CustomerId,
                RouteId = dto.RouteId,
                OriginLocationId = dto.PickupLocationId,
                DestinationLocationId = dto.DeliveryLocationId,
                VehicleType = dto.VehicleType,
                WeightKg = totalWeightKg,
                EffectiveAtUtc = DateTime.UtcNow
            }, cancellationToken);

            booking.RouteId = dto.RouteId;
            booking.PickupLocationId = dto.PickupLocationId;
            booking.DeliveryLocationId = dto.DeliveryLocationId;
            booking.VehicleType = string.IsNullOrWhiteSpace(dto.VehicleType) ? null : dto.VehicleType.Trim();
            booking.TotalWeightKg = totalWeightKg;
            booking.TotalVolumeCbm = totalVolumeCbm;
            booking.TotalPackages = totalPackages;
            booking.RateCardId = quote.RateCardId;
            booking.RateCardCodeSnapshot = quote.RateCardCode;
            booking.RateCardNameSnapshot = quote.RateCardName;
            booking.MatchedMinWeightKgSnapshot = quote.MatchedMinWeightKg;
            booking.MatchedMaxWeightKgSnapshot = quote.MatchedMaxWeightKg;
            booking.TierFlatAmountSnapshot = quote.TierFlatAmount;
            booking.MinChargeSnapshot = quote.MinCharge;
            booking.CalculatedFreightAmount = quote.FinalCharge;
            booking.CurrencyCode = quote.CurrencyCode;
            booking.PricedAtUtc = DateTime.UtcNow;
            booking.Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim();
            booking.UpdatedAtUtc = DateTime.UtcNow;
            booking.UpdatedBy = GetCurrentActorIdentifier();

            _logisticsDb.BookingItems.RemoveRange(booking.Items);
            booking.Items = newItems;

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return booking;
        }

        public async Task<bool> CancelAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var booking = await _logisticsDb.Bookings
                .FirstOrDefaultAsync(b => b.OrganizationId == tenant.OrganizationId && b.Id == id && !b.IsDeleted, cancellationToken);

            if (booking == null)
            {
                return false;
            }

            if (string.Equals(booking.Status, "Consigned", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Cannot cancel a booking that already has a consignment.");
            }

            booking.Status = "Cancelled";
            booking.UpdatedAtUtc = DateTime.UtcNow;
            booking.UpdatedBy = GetCurrentActorIdentifier();
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return true;
        }

        private async Task ValidateBookingReferencesAsync(
            int organizationId,
            int customerId,
            int? routeId,
            int pickupLocationId,
            int deliveryLocationId,
            CancellationToken cancellationToken)
        {
            if (pickupLocationId == deliveryLocationId)
            {
                throw new ArgumentException("PickupLocationId and DeliveryLocationId must be different.");
            }

            var customerOk = await _logisticsDb.Customers
                .AsNoTracking()
                .AnyAsync(c => c.OrganizationId == organizationId && c.Id == customerId && !c.IsDeleted && c.IsActive, cancellationToken);
            if (!customerOk)
            {
                throw new InvalidOperationException("Referenced CustomerId does not exist or is inactive in this organization.");
            }

            var locationIds = new[] { pickupLocationId, deliveryLocationId };
            var validLocationsCount = await _logisticsDb.Locations
                .AsNoTracking()
                .CountAsync(l =>
                    l.OrganizationId == organizationId &&
                    !l.IsDeleted &&
                    l.IsActive &&
                    locationIds.Contains(l.Id),
                    cancellationToken);

            if (validLocationsCount != 2)
            {
                throw new InvalidOperationException("Pickup or Delivery location does not exist or is inactive in this organization.");
            }

            if (routeId.HasValue)
            {
                var routeOk = await _logisticsDb.Routes
                    .AsNoTracking()
                    .AnyAsync(r => r.OrganizationId == organizationId && r.Id == routeId.Value && !r.IsDeleted && r.IsActive, cancellationToken);
                if (!routeOk)
                {
                    throw new InvalidOperationException("Referenced RouteId does not exist or is inactive in this organization.");
                }
            }
        }

        private static (decimal TotalWeightKg, decimal? TotalVolumeCbm, int TotalPackages, List<BookingItem> Items) ValidateAndBuildItems(
            int organizationId,
            List<BookingItemDto> itemDtos)
        {
            if (itemDtos == null || itemDtos.Count == 0)
            {
                throw new ArgumentException("At least one booking item is required.");
            }

            decimal totalWeight = 0m;
            decimal totalVolume = 0m;
            bool hasVolume = false;
            int totalPackages = 0;
            var items = new List<BookingItem>(itemDtos.Count);

            for (int i = 0; i < itemDtos.Count; i++)
            {
                var dto = itemDtos[i];
                if (string.IsNullOrWhiteSpace(dto.ItemDescription))
                {
                    throw new ArgumentException($"Item at index {i} is missing ItemDescription.");
                }

                if (dto.Quantity <= 0)
                {
                    throw new ArgumentException($"Item '{dto.ItemDescription}' Quantity must be greater than zero.");
                }

                if (dto.WeightKg <= 0)
                {
                    throw new ArgumentException($"Item '{dto.ItemDescription}' WeightKg must be greater than zero.");
                }

                if (dto.VolumeCbm.HasValue && dto.VolumeCbm.Value <= 0)
                {
                    throw new ArgumentException($"Item '{dto.ItemDescription}' VolumeCbm must be greater than zero when provided.");
                }

                totalWeight += dto.WeightKg;
                totalPackages += dto.Quantity;
                if (dto.VolumeCbm.HasValue)
                {
                    hasVolume = true;
                    totalVolume += dto.VolumeCbm.Value;
                }

                items.Add(new BookingItem
                {
                    OrganizationId = organizationId,
                    LineNumber = i + 1,
                    ItemDescription = dto.ItemDescription.Trim(),
                    SkuCode = string.IsNullOrWhiteSpace(dto.SkuCode) ? null : dto.SkuCode.Trim(),
                    Quantity = dto.Quantity,
                    WeightKg = dto.WeightKg,
                    VolumeCbm = dto.VolumeCbm,
                    PackageType = string.IsNullOrWhiteSpace(dto.PackageType) ? null : dto.PackageType.Trim(),
                    DeclaredValue = dto.DeclaredValue
                });
            }

            return (totalWeight, hasVolume ? totalVolume : null, totalPackages, items);
        }
    }
}
