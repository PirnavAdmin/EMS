namespace EmployeeManagementSystem.Models

{

    // One allowlisted application for the Activity Agent. Table: ActivityApplications

    // (Scripts/AddActivityApplications.sql). ScopeKey: 'global' (platform default),

    // 'org:<id>' or 'admin:<id>' (a company). Company rows override global rows

    // with the same AppKey for that company only.

    public class ActivityApplication

    {

        public long ApplicationId { get; set; }

        public string ScopeKey { get; set; } = "global";

        public int? OrganizationId { get; set; }

        public int? AdminId { get; set; }

        // Stable identifier, e.g. "vscode". Lowercase letters, digits and '-'.

        public string AppKey { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        // Comma-separated executable names, e.g. "ms-teams.exe,Teams.exe".

        public string ProcessNames { get; set; } = string.Empty;

        // ForegroundHostedProcess only: foreground hosts the process runs inside

        // (e.g. Claude Code inside Windows Terminal or VS Code).

        public string? HostProcessNames { get; set; }

        // Development | AIAssistant | Communication | Other

        public string Category { get; set; } = "Development";

        // ForegroundWindow | ForegroundHostedProcess | AudioSession

        public string DetectionMethod { get; set; } = "ForegroundWindow";

        public bool IsEnabled { get; set; } = true;

        // How long one observation of this app counts as fresh evidence.

        public int SignalFreshnessSeconds { get; set; } = 300;

        public DateTime CreatedAt { get; set; }

        public DateTime UpdatedAt { get; set; }

        public string? UpdatedBy { get; set; }

    }

}

