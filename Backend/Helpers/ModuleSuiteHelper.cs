using System;

namespace EmployeeManagementSystem.Helpers
{
    public static class ModuleSuiteHelper
    {
        public static string NormalizeModuleSuite(string? suite, int moduleId = 0)
        {
            var normalized = (suite ?? string.Empty).Trim().ToLowerInvariant();

            if (normalized == "logistics")
                return "Logistics";

            if (normalized == "shared" || normalized == "shared self-service" || normalized == "shared_self_service")
                return "Shared";

            if (normalized == "hrms" || normalized == "core hrms" || normalized == "core_hrms")
                return "HRMS";

            if (moduleId >= 1001 && moduleId <= 1099)
                return "Logistics";

            return "HRMS";
        }

        public static string NormalizeRoleSuite(string? suiteType)
        {
            var normalized = (suiteType ?? string.Empty).Trim().ToLowerInvariant();

            if (normalized == "logistics")
                return "Logistics";

            if (normalized == "shared" || normalized == "shared self-service" || normalized == "shared_self_service")
                return "Shared";

            return "HRMS";
        }

        public static bool IsModuleVisibleForRoleSuite(
            string? moduleSuite,
            int moduleId,
            string roleSuiteType,
            bool isLogisticsEnabledForTenant)
        {
            var normalizedModuleSuite = NormalizeModuleSuite(moduleSuite, moduleId);
            var normalizedRoleSuite = NormalizeRoleSuite(roleSuiteType);

            if (normalizedModuleSuite == "Logistics" && !isLogisticsEnabledForTenant)
                return false;

            return normalizedRoleSuite switch
            {
                "HRMS" => normalizedModuleSuite == "HRMS" || normalizedModuleSuite == "Shared",
                "Logistics" => normalizedModuleSuite == "Logistics" || normalizedModuleSuite == "Shared",
                "Shared" => normalizedModuleSuite == "Shared",
                _ => normalizedModuleSuite == "HRMS" || normalizedModuleSuite == "Shared"
            };
        }
    }
}
