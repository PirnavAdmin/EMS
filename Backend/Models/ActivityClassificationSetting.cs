

namespace EmployeeManagementSystem.Models

{

    public class ActivityClassificationSetting

    {

        public long SettingsId { get; set; }

        public string ScopeKey { get; set; } = "global";

        public int? OrganizationId { get; set; }

        public int? AdminId { get; set; }

        public int IdleThresholdSeconds { get; set; } = 300;

        public int WorkInputWindowSeconds { get; set; } = 900;

        public int FileFreshnessSeconds { get; set; } = 300;

        public int BuildFreshnessSeconds { get; set; } = 600;

        public int MeetingMinPercent { get; set; } = 50;

        public int MeetingAudioInputWindowSeconds { get; set; } = 900;

        public string BuildProcessNames { get; set; } =

            "MSBuild.exe,dotnet.exe,VBCSCompiler.exe,csc.exe,cl.exe,link.exe,vsdbg.exe,VsDebugConsole.exe,msvsmon.exe,cargo.exe,rustc.exe,go.exe,javac.exe";

        public DateTime UpdatedAt { get; set; }

        public string? UpdatedBy { get; set; }

    }

}

