using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services
{
    // ================================================================
    // APPLICATION ALLOWLIST
    // Effective list for a company = platform defaults ('global') with that
    // company's rows laid over them by AppKey (override or custom app).
    // Being on the list only makes an app *eligible* as work context; the
    // classifier still needs fresh evidence (input, file or build activity).
    // ================================================================

    public static class AppCategories
    {
        public const string Development = "Development";
        public const string AIAssistant = "AIAssistant";
        public const string Communication = "Communication";
        public const string Other = "Other";

        public static readonly string[] All = { Development, AIAssistant, Communication, Other };
    }

    public static class DetectionMethods
    {
        // Foreground window belongs to one of ProcessNames.
        public const string ForegroundWindow = "ForegroundWindow";

        // ProcessNames runs inside a foreground host (HostProcessNames), e.g. Claude Code
        // inside Windows Terminal or VS Code.
        public const string ForegroundHostedProcess = "ForegroundHostedProcess";

        // Windows audio sessions of ProcessNames (meeting evidence; no audio is recorded).
        public const string AudioSession = "AudioSession";

        public static readonly string[] All = { ForegroundWindow, ForegroundHostedProcess, AudioSession };
    }

    public static class AppSources
    {
        public const string Default = "Default";        // platform default, unchanged
        public const string Customized = "Customized";  // platform default changed for this company
        public const string Custom = "Custom";          // added by this company
    }

    public sealed record CompanyScope(string ScopeKey, int? OrganizationId, int? AdminId)
    {
        public static readonly CompanyScope Global = new("global", null, null);

        public static CompanyScope ForOrganization(int id) => new($"org:{id}", id, null);

        public static CompanyScope ForAdmin(int id) => new($"admin:{id}", null, id);
    }

    public sealed record EffectiveApp(
        string AppKey,
        string Name,
        IReadOnlyList<string> ProcessNames,
        IReadOnlyList<string> HostProcessNames,
        string Category,
        string DetectionMethod,
        bool IsEnabled,
        int SignalFreshnessSeconds,
        string Source,
        DateTime UpdatedAt,
        string? UpdatedBy);

    public sealed class AppInput
    {
        public string? AppKey { get; set; }
        public string? Name { get; set; }
        public string? ProcessNames { get; set; }
        public string? HostProcessNames { get; set; }
        public string? Category { get; set; }
        public string? DetectionMethod { get; set; }
        public bool? IsEnabled { get; set; }
        public int? SignalFreshnessSeconds { get; set; }
    }

    public static class ActivityApplicationRules
    {
        public const int MinFreshnessSeconds = 30;
        public const int MaxFreshnessSeconds = 3600;
        public const int MaxProcessNames = 10;

        private static readonly Regex ExeName = new(@"^[A-Za-z0-9][A-Za-z0-9 ._()+\-]{0,95}\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex KeyPattern = new(@"^[a-z0-9][a-z0-9\-]{1,49}$", RegexOptions.CultureInvariant);

        // "a.exe, B.exe ,a.exe" -> ["a.exe","B.exe"]; null when any entry is invalid.
        public static List<string>? ParseProcessNames(string? value) => ParseProcessNames(value, MaxProcessNames);

        public static List<string>? ParseProcessNames(string? value, int maxCount)
        {
            var parts = (value ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (parts.Count == 0 || parts.Count > maxCount || parts.Any(p => !ExeName.IsMatch(p)))
            {
                return null;
            }

            return parts;
        }

        public static string SlugFromName(string name)
        {
            var slug = Regex.Replace(name.Trim().ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
            if (slug.Length > 50) slug = slug[..50].Trim('-');
            return slug.Length >= 2 ? slug : "app-" + slug;
        }

        public static bool IsValidKey(string? key) => key != null && KeyPattern.IsMatch(key);

        // Validates a complete definition (create, or an update merged onto the current row).
        public static string? Validate(ActivityApplication app)
        {
            if (!IsValidKey(app.AppKey))
                return "appKey must be 2-50 lowercase letters, digits or '-'.";
            if (string.IsNullOrWhiteSpace(app.Name) || app.Name.Trim().Length > 100)
                return "name is required (max 100 characters).";
            if (ParseProcessNames(app.ProcessNames) == null)
                return $"processNames must be 1-{MaxProcessNames} comma-separated executable names ending in .exe (e.g. Code.exe).";
            if (!AppCategories.All.Contains(app.Category))
                return "category must be one of: " + string.Join(", ", AppCategories.All) + ".";
            if (!DetectionMethods.All.Contains(app.DetectionMethod))
                return "detectionMethod must be one of: " + string.Join(", ", DetectionMethods.All) + ".";
            if (app.DetectionMethod == DetectionMethods.ForegroundHostedProcess && ParseProcessNames(app.HostProcessNames) == null)
                return "hostProcessNames (the foreground apps it runs inside, ending in .exe) are required for ForegroundHostedProcess.";
            if (app.DetectionMethod != DetectionMethods.ForegroundHostedProcess && !string.IsNullOrWhiteSpace(app.HostProcessNames) &&
                ParseProcessNames(app.HostProcessNames) == null)
                return "hostProcessNames must be executable names ending in .exe.";
            if (app.SignalFreshnessSeconds < MinFreshnessSeconds || app.SignalFreshnessSeconds > MaxFreshnessSeconds)
                return $"signalFreshnessSeconds must be between {MinFreshnessSeconds} and {MaxFreshnessSeconds}.";
            return null;
        }

        // Apply only the fields present in the input; normalise lists.
        public static void Apply(ActivityApplication target, AppInput input)
        {
            if (input.Name != null) target.Name = input.Name.Trim();
            if (input.ProcessNames != null) target.ProcessNames = Normalise(input.ProcessNames);
            if (input.HostProcessNames != null) target.HostProcessNames = string.IsNullOrWhiteSpace(input.HostProcessNames) ? null : Normalise(input.HostProcessNames);
            if (input.Category != null) target.Category = input.Category.Trim();
            if (input.DetectionMethod != null) target.DetectionMethod = input.DetectionMethod.Trim();
            if (input.IsEnabled.HasValue) target.IsEnabled = input.IsEnabled.Value;
            if (input.SignalFreshnessSeconds.HasValue) target.SignalFreshnessSeconds = input.SignalFreshnessSeconds.Value;
        }

        private static string Normalise(string value) => string.Join(",", ParseProcessNames(value) ?? new List<string> { value.Trim() });

        // Platform defaults overlaid by company rows (by AppKey, case-insensitive).
        public static List<EffectiveApp> Merge(
            IEnumerable<ActivityApplication> globalRows,
            IEnumerable<ActivityApplication> companyRows)
        {
            var result = new Dictionary<string, EffectiveApp>(StringComparer.OrdinalIgnoreCase);

            foreach (var g in globalRows)
            {
                result[g.AppKey] = ToEffective(g, AppSources.Default);
            }

            foreach (var c in companyRows)
            {
                result[c.AppKey] = ToEffective(c, result.ContainsKey(c.AppKey) ? AppSources.Customized : AppSources.Custom);
            }

            return result.Values.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static EffectiveApp ToEffective(ActivityApplication a, string source) => new(
            a.AppKey,
            a.Name,
            ParseProcessNames(a.ProcessNames) ?? new List<string>(),
            ParseProcessNames(a.HostProcessNames) ?? new List<string>(),
            a.Category,
            a.DetectionMethod,
            a.IsEnabled,
            a.SignalFreshnessSeconds,
            source,
            a.UpdatedAt,
            a.UpdatedBy);

        // Stable fingerprint of what the agent receives, so it only re-applies on change.
        public static string Version(IEnumerable<EffectiveApp> apps)
        {
            var text = string.Join("\n", apps
                .OrderBy(a => a.AppKey, StringComparer.Ordinal)
                .Select(a => string.Join("|", a.AppKey, a.Name, string.Join(",", a.ProcessNames), string.Join(",", a.HostProcessNames),
                    a.Category, a.DetectionMethod, a.IsEnabled, a.SignalFreshnessSeconds)));

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
        }
    }

    public interface IActivityApplicationService
    {
        Task<List<EffectiveApp>> GetEffectiveAsync(CompanyScope scope);

        Task<CompanyScope> ScopeForEmployeeAsync(string employeeId);

        // Company folders if it has any, else the platform default. Source: Default | Company.
        Task<(List<string> Folders, string Source)> GetWorkFoldersAsync(CompanyScope scope);

        // Company settings row if any, else platform default row, else code defaults.
        Task<(ActivityClassificationSetting Settings, string Source)> GetSettingsAsync(CompanyScope scope);
    }

    public class ActivityApplicationService : IActivityApplicationService
    {
        private readonly AppDbContext _context;

        public ActivityApplicationService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<EffectiveApp>> GetEffectiveAsync(CompanyScope scope)
        {
            var rows = await _context.ActivityApplications
                .AsNoTracking()
                .Where(a => a.ScopeKey == "global" || a.ScopeKey == scope.ScopeKey)
                .ToListAsync();

            return ActivityApplicationRules.Merge(
                rows.Where(r => r.ScopeKey == "global"),
                scope.ScopeKey == "global" ? Enumerable.Empty<ActivityApplication>() : rows.Where(r => r.ScopeKey == scope.ScopeKey));
        }

        public async Task<(List<string> Folders, string Source)> GetWorkFoldersAsync(CompanyScope scope)
        {
            var rows = await _context.ActivityWorkFolders
                .AsNoTracking()
                .Where(f => f.ScopeKey == "global" || f.ScopeKey == scope.ScopeKey)
                .Select(f => new { f.ScopeKey, f.FolderPath })
                .ToListAsync();

            var company = rows.Where(r => r.ScopeKey == scope.ScopeKey && scope.ScopeKey != "global").Select(r => r.FolderPath).ToList();

            return company.Count > 0
                ? (company.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(), "Company")
                : (rows.Where(r => r.ScopeKey == "global").Select(r => r.FolderPath).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(), "Default");
        }

        public async Task<(ActivityClassificationSetting Settings, string Source)> GetSettingsAsync(CompanyScope scope)
        {
            var rows = await _context.ActivityClassificationSettings
                .AsNoTracking()
                .Where(s => s.ScopeKey == "global" || s.ScopeKey == scope.ScopeKey)
                .ToListAsync();

            var company = scope.ScopeKey == "global" ? null : rows.FirstOrDefault(r => r.ScopeKey == scope.ScopeKey);

            if (company != null) return (company, "Company");

            return (rows.FirstOrDefault(r => r.ScopeKey == "global") ?? ActivitySettingsRules.Defaults(), "Default");
        }

        // Company of an employee, using the same rules as the admin company scope:
        // employee's OrganizationId, else its Admin's OrganizationId, else its AdminId.
        public async Task<CompanyScope> ScopeForEmployeeAsync(string employeeId)
        {
            var emp = await _context.Employees
                .AsNoTracking()
                .Where(e => e.Employee_Id == employeeId)
                .Select(e => new { e.OrganizationId, e.AdminId })
                .FirstOrDefaultAsync();

            if (emp == null)
            {
                return CompanyScope.Global;
            }

            if (emp.OrganizationId.HasValue && emp.OrganizationId.Value > 0)
            {
                return CompanyScope.ForOrganization(emp.OrganizationId.Value);
            }

            if (emp.AdminId.HasValue && emp.AdminId.Value > 0)
            {
                var adminOrg = await _context.Admins
                    .AsNoTracking()
                    .Where(a => a.Id == emp.AdminId.Value)
                    .Select(a => a.OrganizationId)
                    .FirstOrDefaultAsync();

                return adminOrg.HasValue && adminOrg.Value > 0
                    ? CompanyScope.ForOrganization(adminOrg.Value)
                    : CompanyScope.ForAdmin(emp.AdminId.Value);
            }

            return CompanyScope.Global;
        }
    }
}
