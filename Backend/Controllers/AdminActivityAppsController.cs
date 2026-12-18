using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers
{
    // =========================================
    // ACTIVITY APPLICATION ALLOWLIST (admin)
    // api/admin/activity-apps
    //   GET    ?organizationId=        effective list for the caller's company
    //   POST                           add a company app
    //   PUT    {appKey}                edit (a platform default is copied into a company override)
    //   PUT    {appKey}/status         enable / disable
    //   DELETE {appKey}                remove a company app, or reset an override to the default
    // Permission: "Device Management" Access (same as device management).
    // Company: from the JWT. Platform SuperAdmin manages the platform defaults, or a
    // company via ?organizationId=. Changes reach agents through device/config,
    // no agent rebuild needed.
    // =========================================
    [ApiController]
    [Route("api/admin/activity-apps")]
    [Authorize]
    public class AdminActivityAppsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IEmployeeScopeService _scope;
        private readonly IActivityApplicationService _apps;
        private readonly ILogger<AdminActivityAppsController> _logger;

        public AdminActivityAppsController(
            AppDbContext context,
            IEmployeeScopeService scope,
            IActivityApplicationService apps,
            ILogger<AdminActivityAppsController> logger)
        {
            _context = context;
            _scope = scope;
            _apps = apps;
            _logger = logger;
        }

        public sealed class StatusInput
        {
            public bool? IsEnabled { get; set; }
        }

        public sealed class FoldersInput
        {
            public List<string>? Folders { get; set; }
        }

        public sealed class SettingsInput
        {
            public int? IdleThresholdSeconds { get; set; }
            public int? WorkInputWindowSeconds { get; set; }
            public int? FileFreshnessSeconds { get; set; }
            public int? BuildFreshnessSeconds { get; set; }
            public int? MeetingMinPercent { get; set; }
            public int? MeetingAudioInputWindowSeconds { get; set; }
            public string? BuildProcessNames { get; set; }
        }

        private static readonly string[] ReservedKeys = { "folders", "settings" };

        // =========================================
        // APPROVED WORK FOLDERS (per company; default %USERPROFILE%\source\repos)
        //   GET / PUT { folders: [...] } / DELETE (reset to platform default)
        // =========================================
        [HttpGet("folders")]
        public async Task<IActionResult> GetFolders([FromQuery] int? organizationId)
        {
            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;

            var (folders, source) = await _apps.GetWorkFoldersAsync(company!);
            return Ok(new { success = true, scope = Describe(company!), source, folders, maxFolders = ActivitySettingsRules.MaxFolders });
        }

        [HttpPut("folders")]
        public async Task<IActionResult> SetFolders([FromQuery] int? organizationId, [FromBody] FoldersInput? input)
        {
            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;

            var requested = (input?.Folders ?? new List<string>()).Where(f => !string.IsNullOrWhiteSpace(f)).ToList();

            if (requested.Count == 0)
                return Bad("Add at least one folder, or reset to the platform default.");
            if (requested.Count > ActivitySettingsRules.MaxFolders)
                return Bad($"At most {ActivitySettingsRules.MaxFolders} folders are allowed.");

            var normalised = new List<string>();

            foreach (var f in requested)
            {
                var n = ActivitySettingsRules.NormaliseFolder(f);
                if (n == null)
                    return Bad($"'{f}' is not allowed. Use %USERPROFILE%\\... or a local folder such as D:\\Projects (no network paths, drive roots, system folders, wildcards or '..').");
                if (!normalised.Contains(n, StringComparer.OrdinalIgnoreCase)) normalised.Add(n);
            }

            var existing = await _context.ActivityWorkFolders.Where(x => x.ScopeKey == company!.ScopeKey).ToListAsync();
            _context.ActivityWorkFolders.RemoveRange(existing);

            foreach (var path in normalised)
            {
                _context.ActivityWorkFolders.Add(new ActivityWorkFolder
                {
                    ScopeKey = company!.ScopeKey,
                    OrganizationId = company.OrganizationId,
                    AdminId = company.AdminId,
                    FolderPath = path,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedBy = Actor()
                });
            }

            if (!await SaveAsync()) return Conflict(new { success = false, message = "The folders were changed at the same time. Reload and try again." });

            var (folders, source) = await _apps.GetWorkFoldersAsync(company!);
            return Ok(new { success = true, source, folders });
        }

        [HttpDelete("folders")]
        public async Task<IActionResult> ResetFolders([FromQuery] int? organizationId)
        {
            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;
            if (company!.ScopeKey == "global") return Bad("The platform default folders cannot be removed; replace them instead.");

            _context.ActivityWorkFolders.RemoveRange(await _context.ActivityWorkFolders.Where(x => x.ScopeKey == company.ScopeKey).ToListAsync());
            await _context.SaveChangesAsync();

            var (folders, source) = await _apps.GetWorkFoldersAsync(company);
            return Ok(new { success = true, source, folders });
        }

        // =========================================
        // CLASSIFICATION SETTINGS (thresholds / freshness / build tools)
        //   GET / PUT (partial) / DELETE (reset to platform default)
        // =========================================
        [HttpGet("settings")]
        public async Task<IActionResult> GetSettings([FromQuery] int? organizationId)
        {
            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;

            var (s, source) = await _apps.GetSettingsAsync(company!);
            return Ok(new { success = true, scope = Describe(company!), source, settings = SettingsResponse(s) });
        }

        [HttpPut("settings")]
        public async Task<IActionResult> SetSettings([FromQuery] int? organizationId, [FromBody] SettingsInput? input)
        {
            if (input == null) return Bad("Invalid settings.");

            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;

            var row = await _context.ActivityClassificationSettings.FirstOrDefaultAsync(x => x.ScopeKey == company!.ScopeKey);

            if (row == null)
            {
                var (current, _) = await _apps.GetSettingsAsync(company!);
                row = new ActivityClassificationSetting
                {
                    ScopeKey = company!.ScopeKey,
                    OrganizationId = company.OrganizationId,
                    AdminId = company.AdminId,
                    IdleThresholdSeconds = current.IdleThresholdSeconds,
                    WorkInputWindowSeconds = current.WorkInputWindowSeconds,
                    FileFreshnessSeconds = current.FileFreshnessSeconds,
                    BuildFreshnessSeconds = current.BuildFreshnessSeconds,
                    MeetingMinPercent = current.MeetingMinPercent,
                    MeetingAudioInputWindowSeconds = current.MeetingAudioInputWindowSeconds,
                    BuildProcessNames = current.BuildProcessNames
                };
                _context.ActivityClassificationSettings.Add(row);
            }

            if (input.IdleThresholdSeconds.HasValue) row.IdleThresholdSeconds = input.IdleThresholdSeconds.Value;
            if (input.WorkInputWindowSeconds.HasValue) row.WorkInputWindowSeconds = input.WorkInputWindowSeconds.Value;
            if (input.FileFreshnessSeconds.HasValue) row.FileFreshnessSeconds = input.FileFreshnessSeconds.Value;
            if (input.BuildFreshnessSeconds.HasValue) row.BuildFreshnessSeconds = input.BuildFreshnessSeconds.Value;
            if (input.MeetingMinPercent.HasValue) row.MeetingMinPercent = input.MeetingMinPercent.Value;
            if (input.MeetingAudioInputWindowSeconds.HasValue) row.MeetingAudioInputWindowSeconds = input.MeetingAudioInputWindowSeconds.Value;
            if (input.BuildProcessNames != null)
                row.BuildProcessNames = string.Join(",", ActivityApplicationRules.ParseProcessNames(input.BuildProcessNames, 20) ?? new List<string> { input.BuildProcessNames });

            var error = ActivitySettingsRules.Validate(row);

            if (error != null)
            {
                _context.ChangeTracker.Clear();
                return Bad(error);
            }

            row.UpdatedAt = DateTime.UtcNow;
            row.UpdatedBy = Actor();

            if (!await SaveAsync()) return Conflict(new { success = false, message = "The settings were changed at the same time. Reload and try again." });

            return Ok(new { success = true, source = "Company", settings = SettingsResponse(row) });
        }

        [HttpDelete("settings")]
        public async Task<IActionResult> ResetSettings([FromQuery] int? organizationId)
        {
            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;
            if (company!.ScopeKey == "global") return Bad("The platform default settings cannot be removed; change them instead.");

            _context.ActivityClassificationSettings.RemoveRange(
                await _context.ActivityClassificationSettings.Where(x => x.ScopeKey == company.ScopeKey).ToListAsync());
            await _context.SaveChangesAsync();

            var (s, source) = await _apps.GetSettingsAsync(company);
            return Ok(new { success = true, source, settings = SettingsResponse(s) });
        }

        private static object SettingsResponse(ActivityClassificationSetting s) => new
        {
            idleThresholdSeconds = s.IdleThresholdSeconds,
            workInputWindowSeconds = s.WorkInputWindowSeconds,
            fileFreshnessSeconds = s.FileFreshnessSeconds,
            buildFreshnessSeconds = s.BuildFreshnessSeconds,
            meetingMinPercent = s.MeetingMinPercent,
            meetingAudioInputWindowSeconds = s.MeetingAudioInputWindowSeconds,
            buildProcessNames = ActivityApplicationRules.ParseProcessNames(s.BuildProcessNames, 20) ?? new List<string>()
        };

        [HttpGet]
        public async Task<IActionResult> GetApps([FromQuery] int? organizationId)
        {
            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;

            var items = await _apps.GetEffectiveAsync(company!);

            return Ok(new
            {
                success = true,
                scope = Describe(company!),
                configVersion = ActivityApplicationRules.Version(items.Where(a => a.IsEnabled)),
                categories = AppCategories.All,
                detectionMethods = DetectionMethods.All,
                items = items.Select(ToResponse)
            });
        }

        [HttpPost]
        public async Task<IActionResult> AddApp([FromQuery] int? organizationId, [FromBody] AppInput? input)
        {
            if (input == null) return Bad("Invalid application.");

            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;

            var app = new ActivityApplication
            {
                AppKey = string.IsNullOrWhiteSpace(input.AppKey)
                    ? ActivityApplicationRules.SlugFromName(input.Name ?? string.Empty)
                    : input.AppKey.Trim().ToLowerInvariant(),
                Category = AppCategories.Development,
                DetectionMethod = DetectionMethods.ForegroundWindow,
                IsEnabled = true,
                SignalFreshnessSeconds = 300
            };

            ActivityApplicationRules.Apply(app, input);
            var error = ReservedKeys.Contains(app.AppKey) ? $"'{app.AppKey}' is a reserved key." : ActivityApplicationRules.Validate(app);
            if (error != null) return Bad(error);

            var existing = await _apps.GetEffectiveAsync(company!);

            if (existing.Any(a => string.Equals(a.AppKey, app.AppKey, StringComparison.OrdinalIgnoreCase)))
            {
                return Conflict(new { success = false, message = $"An application with key '{app.AppKey}' already exists. Edit it instead." });
            }

            SetScope(app, company!);
            app.CreatedAt = app.UpdatedAt = DateTime.UtcNow;
            app.UpdatedBy = Actor();

            _context.ActivityApplications.Add(app);

            if (!await SaveAsync()) return Conflict(new { success = false, message = $"An application with key '{app.AppKey}' already exists." });

            return Ok(new { success = true, item = ToResponse((await _apps.GetEffectiveAsync(company!)).First(a => a.AppKey == app.AppKey)) });
        }

        [HttpPut("{appKey}")]
        public async Task<IActionResult> UpdateApp(string appKey, [FromQuery] int? organizationId, [FromBody] AppInput? input)
        {
            if (input == null) return Bad("Invalid application.");
            return await UpsertCompanyRowAsync(appKey, organizationId, input);
        }

        [HttpPut("{appKey}/status")]
        public async Task<IActionResult> SetStatus(string appKey, [FromQuery] int? organizationId, [FromBody] StatusInput? input)
        {
            if (input?.IsEnabled == null) return Bad("isEnabled is required.");
            return await UpsertCompanyRowAsync(appKey, organizationId, new AppInput { IsEnabled = input.IsEnabled });
        }

        [HttpDelete("{appKey}")]
        public async Task<IActionResult> RemoveApp(string appKey, [FromQuery] int? organizationId)
        {
            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;

            var key = (appKey ?? string.Empty).Trim().ToLowerInvariant();

            if (company!.ScopeKey == "global")
            {
                // Platform defaults are disabled, never deleted (companies may override them).
                return Bad("Platform default applications cannot be deleted. Disable them instead.");
            }

            var row = await _context.ActivityApplications
                .FirstOrDefaultAsync(a => a.ScopeKey == company.ScopeKey && a.AppKey == key);

            if (row == null) return NotFoundApp(key);

            _context.ActivityApplications.Remove(row);
            await _context.SaveChangesAsync();

            var isDefault = await _context.ActivityApplications.AnyAsync(a => a.ScopeKey == "global" && a.AppKey == key);

            return Ok(new
            {
                success = true,
                message = isDefault ? "Company changes removed; the platform default applies again." : "Application removed.",
                appKey = key
            });
        }

        // Edit or enable/disable: changes always go to the caller's own company row.
        // Editing a platform default as a company creates an override for that company only.
        private async Task<IActionResult> UpsertCompanyRowAsync(string appKey, int? organizationId, AppInput input)
        {
            var (company, denied) = await ResolveAsync(organizationId);
            if (denied != null) return denied;

            var key = (appKey ?? string.Empty).Trim().ToLowerInvariant();

            var row = await _context.ActivityApplications
                .FirstOrDefaultAsync(a => a.ScopeKey == company!.ScopeKey && a.AppKey == key);

            if (row == null)
            {
                var platform = company!.ScopeKey == "global"
                    ? null
                    : await _context.ActivityApplications.AsNoTracking()
                        .FirstOrDefaultAsync(a => a.ScopeKey == "global" && a.AppKey == key);

                if (platform == null) return NotFoundApp(key);

                row = new ActivityApplication
                {
                    AppKey = platform.AppKey,
                    Name = platform.Name,
                    ProcessNames = platform.ProcessNames,
                    HostProcessNames = platform.HostProcessNames,
                    Category = platform.Category,
                    DetectionMethod = platform.DetectionMethod,
                    IsEnabled = platform.IsEnabled,
                    SignalFreshnessSeconds = platform.SignalFreshnessSeconds,
                    CreatedAt = DateTime.UtcNow
                };

                SetScope(row, company);
                _context.ActivityApplications.Add(row);
            }

            ActivityApplicationRules.Apply(row, input);
            var error = ActivityApplicationRules.Validate(row);

            if (error != null)
            {
                _context.ChangeTracker.Clear();
                return Bad(error);
            }

            row.UpdatedAt = DateTime.UtcNow;
            row.UpdatedBy = Actor();

            if (!await SaveAsync()) return Conflict(new { success = false, message = "The application was changed at the same time. Reload and try again." });

            return Ok(new { success = true, item = ToResponse((await _apps.GetEffectiveAsync(company!)).First(a => a.AppKey == key)) });
        }

        private async Task<(CompanyScope? Company, IActionResult? Denied)> ResolveAsync(int? organizationId)
        {
            var caller = await _scope.ResolveCompanyAsync(User, ModuleNames.DeviceManagement);

            if (caller.DeniedStatus.HasValue)
            {
                return (null, StatusCode(caller.DeniedStatus.Value, new { success = false, message = caller.DeniedMessage }));
            }

            if (caller.IsPlatform)
            {
                if (!organizationId.HasValue) return (CompanyScope.Global, null);

                var exists = await _context.Organizations.AsNoTracking().AnyAsync(o => o.Id == organizationId.Value);
                return exists
                    ? (CompanyScope.ForOrganization(organizationId.Value), null)
                    : (null, NotFound(new { success = false, message = "Organization not found." }));
            }

            // A company user can never choose another company.
            if (organizationId.HasValue && caller.Company!.OrganizationId != organizationId.Value)
            {
                return (null, StatusCode(403, new { success = false, message = "You can only manage your own company's applications." }));
            }

            return (caller.Company, null);
        }

        private static void SetScope(ActivityApplication app, CompanyScope company)
        {
            app.ScopeKey = company.ScopeKey;
            app.OrganizationId = company.OrganizationId;
            app.AdminId = company.AdminId;
        }

        private async Task<bool> SaveAsync()
        {
            try
            {
                await _context.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateException ex)
            {
                // Unique (ScopeKey, AppKey): concurrent create of the same key.
                _logger.LogWarning(ex, "Activity application not saved (duplicate key).");
                _context.ChangeTracker.Clear();
                return false;
            }
        }

        private string Actor() =>
            User.FindFirst("email")?.Value
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
            ?? User.FindFirst("EmployeeId")?.Value
            ?? "admin";

        private static object Describe(CompanyScope c) => new
        {
            scopeKey = c.ScopeKey,
            isPlatformDefaults = c.ScopeKey == "global",
            organizationId = c.OrganizationId,
            adminId = c.AdminId
        };

        private static object ToResponse(EffectiveApp a) => new
        {
            appKey = a.AppKey,
            name = a.Name,
            processNames = a.ProcessNames,
            hostProcessNames = a.HostProcessNames,
            category = a.Category,
            detectionMethod = a.DetectionMethod,
            isEnabled = a.IsEnabled,
            signalFreshnessSeconds = a.SignalFreshnessSeconds,
            configurationStatus = a.Source,
            updatedAt = a.UpdatedAt,
            updatedBy = a.UpdatedBy
        };

        private IActionResult Bad(string message) => BadRequest(new { success = false, message });

        private IActionResult NotFoundApp(string key) => NotFound(new { success = false, message = $"Application '{key}' not found." });
    }
}
