using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/masters")]
    public class LogisticsMastersController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IBasicMastersService _basicMastersService;
        private readonly ILocationRouteService _locationRouteService;
        private readonly IGeofenceService _geofenceService;
        private readonly ICommercialMastersService _commercialMastersService;
        private readonly IRateCalculationService _rateCalculationService;

        public LogisticsMastersController(
            AppDbContext context,
            IBasicMastersService basicMastersService,
            ILocationRouteService locationRouteService,
            IGeofenceService geofenceService,
            ICommercialMastersService commercialMastersService,
            IRateCalculationService rateCalculationService)
        {
            _context = context;
            _basicMastersService = basicMastersService;
            _locationRouteService = locationRouteService;
            _geofenceService = geofenceService;
            _commercialMastersService = commercialMastersService;
            _rateCalculationService = rateCalculationService;
        }

        // ================= VEHICLE TYPES =================
        [HttpGet("vehicle-types")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetVehicleTypes()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _basicMastersService.GetVehicleTypesAsync(orgId));
        }

        [HttpGet("vehicle-types/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetVehicleTypeById(int id)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var item = await _basicMastersService.GetVehicleTypeByIdAsync(orgId, id);
            return item == null ? NotFound() : Ok(item);
        }

        [HttpPost("vehicle-types")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Add)]
        public async Task<IActionResult> CreateVehicleType([FromBody] SaveVehicleTypeDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _basicMastersService.CreateVehicleTypeAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("vehicle-types/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateVehicleType(int id, [FromBody] SaveVehicleTypeDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _basicMastersService.UpdateVehicleTypeAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("vehicle-types/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteVehicleType(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _basicMastersService.DeleteVehicleTypeAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        // ================= MATERIAL CATEGORIES =================
        [HttpGet("material-categories")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetMaterialCategories()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _basicMastersService.GetMaterialCategoriesAsync(orgId));
        }

        [HttpGet("material-categories/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetMaterialCategoryById(int id)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var item = await _basicMastersService.GetMaterialCategoryByIdAsync(orgId, id);
            return item == null ? NotFound() : Ok(item);
        }

        [HttpPost("material-categories")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Add)]
        public async Task<IActionResult> CreateMaterialCategory([FromBody] SaveMaterialCategoryDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _basicMastersService.CreateMaterialCategoryAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("material-categories/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateMaterialCategory(int id, [FromBody] SaveMaterialCategoryDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _basicMastersService.UpdateMaterialCategoryAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("material-categories/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteMaterialCategory(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _basicMastersService.DeleteMaterialCategoryAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        // ================= CUSTOMERS & ADDRESSES =================
        [HttpGet("customers")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetCustomers()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _basicMastersService.GetCustomersAsync(orgId));
        }

        [HttpGet("customers/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetCustomerById(int id)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var customer = await _basicMastersService.GetCustomerByIdAsync(orgId, id);
            return customer == null ? NotFound() : Ok(customer);
        }

        [HttpPost("customers")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Add)]
        public async Task<IActionResult> CreateCustomer([FromBody] SaveCustomerDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _basicMastersService.CreateCustomerAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("customers/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateCustomer(int id, [FromBody] SaveCustomerDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _basicMastersService.UpdateCustomerAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("customers/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteCustomer(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _basicMastersService.DeleteCustomerAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpGet("customers/{customerId:int}/addresses")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetCustomerAddresses(int customerId)
        {
            try
            {
                var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _basicMastersService.GetCustomerAddressesAsync(orgId, customerId));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("customers/{customerId:int}/addresses")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Add)]
        public async Task<IActionResult> CreateCustomerAddress(int customerId, [FromBody] SaveCustomerAddressDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _basicMastersService.CreateCustomerAddressAsync(orgId, customerId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPut("customers/{customerId:int}/addresses/{addressId:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateCustomerAddress(int customerId, int addressId, [FromBody] SaveCustomerAddressDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _basicMastersService.UpdateCustomerAddressAsync(orgId, customerId, addressId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpDelete("customers/{customerId:int}/addresses/{addressId:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteCustomerAddress(int customerId, int addressId)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _basicMastersService.DeleteCustomerAddressAsync(orgId, customerId, addressId, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        // ================= BRANCHES, LOCATIONS & ROUTES =================
        [HttpGet("branches")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetBranchesLookup()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _locationRouteService.GetBranchesLookupAsync(orgId));
        }

        [HttpGet("locations")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetLocations()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _locationRouteService.GetLocationsAsync(orgId));
        }

        [HttpGet("locations/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetLocationById(int id)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var item = await _locationRouteService.GetLocationByIdAsync(orgId, id);
            return item == null ? NotFound() : Ok(item);
        }

        [HttpPost("locations")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Add)]
        public async Task<IActionResult> CreateLocation([FromBody] SaveLocationDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _locationRouteService.CreateLocationAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("locations/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateLocation(int id, [FromBody] SaveLocationDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _locationRouteService.UpdateLocationAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("locations/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteLocation(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _locationRouteService.DeleteLocationAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("locations/{id:int}/check-geofence")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> CheckGeofence(int id, [FromBody] GeofenceCheckRequestDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _geofenceService.CheckGeofenceAsync(orgId, id, dto.Latitude, dto.Longitude));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpGet("routes")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetRoutes()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _locationRouteService.GetRoutesAsync(orgId));
        }

        [HttpGet("routes/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetRouteById(int id)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var item = await _locationRouteService.GetRouteByIdAsync(orgId, id);
            return item == null ? NotFound() : Ok(item);
        }

        [HttpPost("routes")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Add)]
        public async Task<IActionResult> CreateRoute([FromBody] SaveRouteDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _locationRouteService.CreateRouteAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("routes/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateRoute(int id, [FromBody] SaveRouteDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _locationRouteService.UpdateRouteAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("routes/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteRoute(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _locationRouteService.DeleteRouteAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        // ================= COMMERCIAL MASTERS =================
        [HttpGet("rate-cards")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetRateCards()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _commercialMastersService.GetRateCardsAsync(orgId));
        }

        [HttpGet("rate-cards/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetRateCardById(int id)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var item = await _commercialMastersService.GetRateCardByIdAsync(orgId, id);
            return item == null ? NotFound() : Ok(item);
        }

        [HttpPost("rate-cards")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Add)]
        public async Task<IActionResult> CreateRateCard([FromBody] SaveRateCardDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _commercialMastersService.CreateRateCardAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("rate-cards/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateRateCard(int id, [FromBody] SaveRateCardDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _commercialMastersService.UpdateRateCardAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("rate-cards/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteRateCard(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _commercialMastersService.DeleteRateCardAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpGet("tax-charges")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetTaxCharges()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _commercialMastersService.GetTaxChargesAsync(orgId));
        }

        [HttpGet("tax-charges/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetTaxChargeById(int id)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var item = await _commercialMastersService.GetTaxChargeByIdAsync(orgId, id);
            return item == null ? NotFound() : Ok(item);
        }

        [HttpPost("tax-charges")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Add)]
        public async Task<IActionResult> CreateTaxCharge([FromBody] SaveTaxChargeConfigDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _commercialMastersService.CreateTaxChargeAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("tax-charges/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateTaxCharge(int id, [FromBody] SaveTaxChargeConfigDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _commercialMastersService.UpdateTaxChargeAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("tax-charges/{id:int}")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteTaxCharge(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _commercialMastersService.DeleteTaxChargeAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("rate-cards/calculate-quote")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> CalculateQuote([FromBody] QuoteCalculationRequestDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _rateCalculationService.CalculateQuoteAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpGet("rate-override-audits")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.View)]
        public async Task<IActionResult> GetRateOverrideAudits()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _commercialMastersService.GetRateOverrideAuditsAsync(orgId));
        }

        [HttpPost("rate-override-audits")]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Edit)]
        public async Task<IActionResult> CreateRateOverrideAudit([FromBody] CreateRateOverrideAuditDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _commercialMastersService.RecordRateOverrideAuditAsync(orgId, actor, dto, User));
        }
    }
}
