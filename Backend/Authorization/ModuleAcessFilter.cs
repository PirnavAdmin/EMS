using System.Collections;
using System.Reflection;
using System.Text.Json;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Authorization
{
    // Central record-, company- and module-level authorization for controllers that had none
    // of their own. Runs after authentication (every request here is a signed-in staff user).
    //
    //   1. Record addressed by id (route or body, e.g. leave/{id}, ticketId): its owner is resolved
    //      (RecordOwnership). The owner themself may act on it (except approvals); anyone else needs
    //      the module permission AND the record must belong to their company. Outside = 404.
    //   2. An action that names an employee (route/query "employeeId", or Employee_Id/EmployeeId in
    //      the body): that employee themself, or the module permission within the same company.
    //   3. Any other write that is not self-service needs the module's Add/Edit/Delete permission.
    //   4. Reads stay available (screens use them for dropdowns), but list rows are trimmed to what
    //      the caller may see: rows of visible employees (own; company with permission), rows whose
    //      company columns match the caller's company, projects of the caller's company's clients.
    //   5. File downloads/exports from non-self-service actions need the module's View permission.
    // Records with no employee and no company link (e.g. unassigned assets) cannot be isolated in
    // the current data model; they stay visible to permission holders and are listed as a gap.
    public sealed class ModuleAccessFilter : IAsyncActionFilter
    {
        private sealed record Rule(
            string Module,
            HashSet<string> SelfActions,
            Dictionary<string, string> Ids,
            HashSet<string> Approvals);

        private static Rule R(string module, string[]? self = null, (string Param, string Kind)[]? ids = null, string[]? approvals = null) =>
            new(module,
                new HashSet<string>(self ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase),
                (ids ?? Array.Empty<(string, string)>()).GroupBy(i => i.Param, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Kind, StringComparer.OrdinalIgnoreCase),
                new HashSet<string>(approvals ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase));

        private static string[] S(params string[] a) => a;

        // Controller name -> admin module, self-service actions, id parameters/body properties -> owner kind,
        // approval actions (never allowed on one's own record).
        private static readonly Dictionary<string, Rule> Rules = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Attendance"] = R("Attendance", S("CheckIn", "CheckOut", "GetWeekly", "GetPreviousWeek", "GetCurrentMonth", "GetPreviousMonth", "GetMonth", "GetDashboardAttendance", "UpdateActivity", "GetMonthlySummary", "GetEmployeeWorkingHours")),
            ["EmployeeLeave"] = R("Leave Management", S("ApplyLeave", "GetMyLeaves", "CancelLeave", "ApplyWFH", "GetMyWFH", "CancelWFH", "DownloadAttachment", "DownloadWfhAttachment"),
                new[] { ("id", "leave") }, S("ApproveOrRejectLeave", "UpdateStatus", "UpdateWFHStatus")),
            ["LeaveBalance"] = R("Leave Management", S("GetMyLeaveBalance")),
            ["Ticket"] = R("All Tickets", S("CreateTicket", "GetTicketById", "GetMyTickets", "UpdateStatus", "Accept", "Reject", "GetTicketHistory", "StartWork", "StopWork", "GetWorkLogs", "DownloadAttachment"),
                new[] { ("id", "ticket"), ("ticketId", "ticket") }),
            ["Team"] = R("Teams", S("GetMyTeam")),
            ["TaskManagement"] = R("Task Management", S("GetMyTasks", "UpdateStatus", "UpdateStatusByUser", "CheckTaskDeadlines"), new[] { ("id", "task") }),
            ["Settings"] = R("Settings"),
            ["Footer"] = R("Settings"),
            ["Template"] = R("Settings"),
            ["TemplateModule"] = R("Settings"),
            ["Workflow"] = R("Settings"),
            ["Shift"] = R("Settings"),
            ["ShiftPlanner"] = R("Settings"),
            ["ShiftRoster"] = R("Settings", null, new[] { ("id", "roster") }),
            ["ShiftRotation"] = R("Settings", null, new[] { ("id", "rotation") }),
            ["EmployeeShift"] = R("Settings", null, new[] { ("assignmentId", "assignment") }),
            ["EmployeeWeeklyOff"] = R("Settings"),
            ["ShiftChangeRequest"] = R("Teams", S("Create"), new[] { ("id", "shiftchange"), ("RequestId", "shiftchange") }, S("Approve")),
            ["ShiftSwap"] = R("Teams", S("RequestSwap")),
            ["Departments"] = R("Departments"),
            ["Branches"] = R("Company Details", null, new[] { ("id", "branch") }),
            ["Company"] = R("Company Details"),
            ["Holidays"] = R("Holidays"),
            ["JobOpenings"] = R("Job Openings"),
            ["Projects"] = R("Projects", null, new[] { ("projectId", "project") }),
            ["Clients"] = R("Clients", null, new[] { ("clientId", "clientId"), ("clientName", "clientName") }),
            ["Assets"] = R("Assets", null, new[] { ("id", "asset") }),
            ["Document"] = R("Employees"),
            ["PerformanceCycle"] = R("Performance"),
            ["PerformanceDashboard"] = R("Performance"),
            ["GoalReview"] = R("Performance"),
            ["EmployeeGoal"] = R("Performance", null, new[] { ("id", "goal") }),
            ["Appraisal"] = R("Performance", null, new[] { ("id", "appraisal") }),
            ["OfferLetter"] = R("Offer Letters"),
            ["RelievingLetter"] = R("Offer Letters", null, new[] { ("id", "relieving") }),
            ["ExperienceLetter"] = R("Offer Letters", null, new[] { ("id", "experience") }),
            ["ExperienceOfferLetter"] = R("Offer Letters"),
            ["EmployeeResignation"] = R("EmployeeExit", S("Apply"), new[] { ("resignationId", "resignation") }, S("ExitApproval")),
            ["FullFinalSettlement"] = R("EmployeeExit", null, new[] { ("settlementId", "settlement") }, S("Approve")),
            ["ExitInterview"] = R("EmployeeExit", S("Create")),
            ["EmployeeClearance"] = R("EmployeeExit"),
            ["TaxDeclaration"] = R("Payroll", S("Create", "GetMyDeclarations", "Update", "Submit"), new[] { ("taxDeclarationId", "taxdecl") }, S("Review")),
            ["TaxDeclarationItem"] = R("Payroll", S("AddItem", "GetItems", "UpdateItem", "DeleteItem"), new[] { ("taxDeclarationId", "taxdecl"), ("itemId", "taxitem") }),
            ["TaxProof"] = R("Payroll", S("Upload", "GetByItem", "GetById", "Delete"), new[] { ("itemId", "taxitem"), ("proofId", "taxproof") }, S("Review")),
            ["ManualPaySlip"] = R("Payroll"),
            ["Reports"] = R("Reports"),
            ["Dashboard"] = R("Dashboard"),
        };

        // Employee links of a row (any of them visible -> row visible).
        private static readonly string[] EmployeeKeys = { "EmployeeId", "Employee_Id", "EmpId", "AssignedTo", "AssignedBy" };
        // Only these name the subject employee of a request (rule 2); AssignedTo/AssignedBy do not.
        private static readonly string[] SubjectKeys = { "EmployeeId", "Employee_Id", "EmpId" };

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var descriptor = context.ActionDescriptor as ControllerActionDescriptor;
            var user = context.HttpContext.User;

            if (descriptor == null ||
                !Rules.TryGetValue(descriptor.ControllerName, out var rule) ||
                context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any() ||
                user?.Identity?.IsAuthenticated != true ||
                AuthClaims.IsPlatformSuperAdmin(user))
            {
                await next();
                return;
            }

            var services = context.HttpContext.RequestServices;
            var access = services.GetRequiredService<IEmployeeAccessService>();
            string verb = context.HttpContext.Request.Method.ToUpperInvariant();
            bool isRead = verb == "GET" || verb == "HEAD";
            var action = verb switch
            {
                "POST" => PermissionAction.Add,
                "PUT" or "PATCH" => PermissionAction.Edit,
                "DELETE" => PermissionAction.Delete,
                _ => PermissionAction.View
            };
            bool selfService = rule.SelfActions.Contains(descriptor.ActionName);
            bool approval = rule.Approvals.Contains(descriptor.ActionName);
            bool decided = false;

            // 1. Record addressed by id.
            var (kind, key) = AddressedRecord(context, rule, descriptor.ActionName);

            if (kind != null && key != null)
            {
                var db = services.GetRequiredService<AppDbContext>();
                var owner = await RecordOwnership.ResolveAsync(db, kind, key);

                if (owner != null)
                {
                    var self = AuthClaims.SelfId(user);
                    bool isOwner = self != null && owner.EmployeeIds.Contains(self, StringComparer.OrdinalIgnoreCase);

                    if (isOwner && approval)
                    {
                        context.Result = Forbidden("You cannot approve your own request.");
                        return;
                    }

                    if (isOwner)
                    {
                        decided = true;
                    }
                    else if (owner.EmployeeIds.Count > 0)
                    {
                        var denied = await access.CheckAsync(user, owner.EmployeeIds[0], rule.Module, action, allowSelf: false);
                        if (denied != null) { context.Result = denied; return; }
                        decided = true;
                    }
                    else if (owner.HasCompany)
                    {
                        var scope = services.GetRequiredService<IEmployeeScopeService>();
                        if (!await access.HasAsync(user, rule.Module, action))
                        {
                            context.Result = Forbidden("You do not have permission to perform this action.");
                            return;
                        }

                        if (!await RecordOwnership.SameCompanyAsync(user, rule.Module, owner.AdminId, owner.OrganizationId, scope, db))
                        {
                            context.Result = new NotFoundObjectResult(new { success = false, message = "Record not found." });
                            return;
                        }

                        decided = true;
                    }
                    // else: record without employee or company link -> rules 2/3 below.
                }
            }

            // 2. An employee named in the request.
            var named = decided ? null : NamedEmployee(context);

            if (!decided && named != null)
            {
                var denied = await access.CheckAsync(user, named, rule.Module, action, allowSelf: !approval);
                if (denied != null) { context.Result = denied; return; }
            }
            else if (!decided && !isRead && !selfService)
            {
                // 3. Management write.
                if (!await access.HasAsync(user, rule.Module, action))
                {
                    context.Result = Forbidden("You do not have permission to perform this action.");
                    return;
                }
            }

            // Bulk exports/reports/dashboards built from whole tables: restrict the queries of this
            // request to the employees the caller may see (own; company with the permission).
            var template = descriptor.AttributeRouteInfo?.Template ?? string.Empty;
            if (isRead && !selfService &&
                System.Text.RegularExpressions.Regex.IsMatch(template, "export|download|report|overview|dashboard|summary", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                var visible = await access.VisibleIdsAsync(user, rule.Module);
                if (visible != null)
                {
                    services.GetRequiredService<AppDbContext>().RestrictToEmployees(visible);
                }
            }

            var executed = await next();

            if (!isRead || executed.Result == null || executed.Exception != null && !executed.ExceptionHandled)
            {
                return;
            }

            // 5. Downloads/exports from management screens.
            if (executed.Result is FileResult && !selfService && named == null && kind == null &&
                !await access.HasAsync(user, rule.Module, PermissionAction.View))
            {
                executed.Result = Forbidden("You do not have permission to download this report.");
                return;
            }

            // 4. Trim rows.
            if (!selfService && executed.Result is ObjectResult obj && obj.Value != null)
            {
                var view = await RowViewAsync(services, user, rule.Module);

                if (obj.Value is not IEnumerable && obj.Value is not string && IsRow(obj.Value) && !view.Visible(obj.Value))
                {
                    executed.Result = new NotFoundObjectResult(new { success = false, message = "Record not found." });
                    return;
                }

                if (descriptor.ControllerName.Equals("Clients", StringComparison.OrdinalIgnoreCase))
                {
                    view.RowIds = await ClientRowIdsAsync(services, view);
                }

                obj.Value = Trim(obj.Value, view);
            }
        }

        private static ObjectResult Forbidden(string message) =>
            new(new { success = false, message }) { StatusCode = 403 };

        private static (string? Kind, string? Key) AddressedRecord(ActionExecutingContext context, Rule rule, string actionName)
        {
            foreach (var (name, value) in context.ActionArguments)
            {
                if (value == null) continue;

                if (rule.Ids.TryGetValue(name, out var kind) && (value is int || value is long || value is string))
                {
                    return (WfhAware(kind, actionName), Convert.ToString(value));
                }

                if (value is string || value.GetType().IsPrimitive) continue;

                foreach (var (prop, propKind) in rule.Ids)
                {
                    var p = value.GetType().GetProperty(prop, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                    var v = p?.GetValue(value);
                    if (v is int i && i > 0) return (propKind, i.ToString());
                    if (v is string s && !string.IsNullOrWhiteSpace(s) && p!.Name.EndsWith("Id", StringComparison.OrdinalIgnoreCase) == false) return (propKind, s);
                }
            }

            return (null, null);
        }

        // EmployeeLeave's {id} is a WFH request on the WFH actions.
        private static string WfhAware(string kind, string actionName) =>
            kind == "leave" && actionName.Contains("WFH", StringComparison.OrdinalIgnoreCase) ? "wfh" : kind;

        private static string? NamedEmployee(ActionExecutingContext context)
        {
            foreach (var (name, value) in context.ActionArguments)
            {
                if (value is string s && SubjectKeys.Any(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) && !string.IsNullOrWhiteSpace(s))
                {
                    return s.Trim();
                }
            }

            foreach (var value in context.ActionArguments.Values)
            {
                if (value == null || value is string || value.GetType().IsPrimitive) continue;
                var id = Prop(value, SubjectKeys).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(id)) return id.Trim();
            }

            return null;
        }

        // ---------------- row visibility ----------------

        private sealed class RowView
        {
            public HashSet<string>? Employees;          // null = all
            public bool HasPermission;
            public Func<int?, int?, bool> CompanyMatch = (_, _) => true;
            public HashSet<int>? CompanyClientIds;      // null = all
            public HashSet<int>? RowIds;                // rows addressed by "Id" only (e.g. client DTOs)
            public HashSet<int> UnownedClientIds = new(); // legacy clients without a company

            public bool Visible(object row)
            {
                if (RowIds != null && IntProp(row, "Id") is int rowId)
                {
                    return RowIds.Contains(rowId);
                }
                var emps = Prop(row, EmployeeKeys).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
                if (emps.Count > 0)
                {
                    return Employees == null || emps.Any(e => Employees.Contains(e!));
                }

                var adminId = IntProp(row, "AdminId");
                var orgId = IntProp(row, "OrganizationId");
                if (adminId.HasValue || orgId.HasValue)
                {
                    return HasPermission && CompanyMatch(adminId, orgId);
                }

                var clientId = IntProp(row, "ClientId");
                if (clientId.HasValue && CompanyClientIds != null)
                {
                    return HasPermission && (CompanyClientIds.Contains(clientId.Value) || UnownedClientIds.Contains(clientId.Value));
                }

                // No employee or company link: only permission holders see it.
                return HasPermission;
            }
        }

        private static async Task<RowView> RowViewAsync(IServiceProvider services, System.Security.Claims.ClaimsPrincipal user, string module)
        {
            var access = services.GetRequiredService<IEmployeeAccessService>();
            var view = new RowView
            {
                Employees = await access.VisibleIdsAsync(user, module),
                HasPermission = await access.HasAsync(user, module, PermissionAction.View)
            };

            if (!view.HasPermission || AuthClaims.IsPlatformSuperAdmin(user)) return view;

            var scope = services.GetRequiredService<IEmployeeScopeService>();
            var db = services.GetRequiredService<AppDbContext>();
            var company = (await scope.ResolveCompanyAsync(user, module)).Company;

            if (company == null)
            {
                view.CompanyMatch = (_, _) => false;
                view.CompanyClientIds = new HashSet<int>();
                return view;
            }

            var orgAdmins = company.OrganizationId.HasValue
                ? (await db.Admins.AsNoTracking().Where(a => a.OrganizationId == company.OrganizationId).Select(a => a.Id).ToListAsync()).ToHashSet()
                : new HashSet<int> { company.AdminId ?? -1 };

            bool Match(int? adminId, int? orgId) =>
                (company.OrganizationId.HasValue && orgId == company.OrganizationId) ||
                (adminId.HasValue && orgAdmins.Contains(adminId.Value));

            view.CompanyMatch = Match;
            var clients = await db.Clients.AsNoTracking().Select(c => new { c.Id, c.AdminId, c.OrganizationId }).ToListAsync();
            view.CompanyClientIds = clients.Where(c => Match(c.AdminId, c.OrganizationId)).Select(c => c.Id).ToHashSet();
            view.UnownedClientIds = clients.Where(c => c.AdminId == null && c.OrganizationId == null).Select(c => c.Id).ToHashSet();

            return view;
        }

        // Client ids the caller may see: their company's clients; clients with no company
        // (legacy rows) only for permission holders.
        private static async Task<HashSet<int>?> ClientRowIdsAsync(IServiceProvider services, RowView view)
        {
            if (view.CompanyClientIds == null) return null;            // SuperAdmin / no restriction
            var db = services.GetRequiredService<AppDbContext>();
            var ids = new HashSet<int>(view.CompanyClientIds);
            if (view.HasPermission)
            {
                foreach (var id in await db.Clients.AsNoTracking().Where(c => c.AdminId == null && c.OrganizationId == null).Select(c => c.Id).ToListAsync())
                    ids.Add(id);
            }
            return ids;
        }

        private static bool IsRow(object item)
        {
            var type = item.GetType();
            if (type.IsPrimitive || item is string || item is DateTime || item is decimal) return false;
            if (item is JsonElement je) return je.ValueKind == JsonValueKind.Object && je.EnumerateObject().Any(p => RowKeys.Any(k => string.Equals(k, p.Name, StringComparison.OrdinalIgnoreCase)));
            return RowKeys.Any(k => type.GetProperty(k, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) != null);
        }

        private static readonly string[] RowKeys = EmployeeKeys.Concat(new[] { "AdminId", "OrganizationId", "ClientId" }).ToArray();

        private static IEnumerable<string?> Prop(object item, string[] names)
        {
            if (item is JsonElement je)
            {
                if (je.ValueKind != JsonValueKind.Object) yield break;
                foreach (var p in je.EnumerateObject())
                    if (names.Any(k => string.Equals(k, p.Name, StringComparison.OrdinalIgnoreCase)) && p.Value.ValueKind == JsonValueKind.String)
                        yield return p.Value.GetString();
                yield break;
            }

            var type = item.GetType();
            foreach (var k in names)
            {
                var prop = type.GetProperty(k, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                if (prop != null && prop.PropertyType == typeof(string) && prop.GetIndexParameters().Length == 0)
                    yield return prop.GetValue(item) as string;
            }
        }

        private static int? IntProp(object item, string name)
        {
            if (item is JsonElement je)
            {
                return je.ValueKind == JsonValueKind.Object && je.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;
            }

            var prop = item.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            return prop?.GetValue(item) switch { int i => i, long l => (int)l, _ => null };
        }

        // Filters a list response (or a wrapper object whose list properties hold the rows).
        private static object Trim(object value, RowView view)
        {
            if (value is string) return value;

            if (value is IEnumerable list)
            {
                var items = list.Cast<object?>().ToList();
                if (!items.Any(i => i != null && (IsRow(i) || (view.RowIds != null && IntProp(i, "Id").HasValue)))) return value;
                return items.Where(i => i != null && (!(IsRow(i) || (view.RowIds != null && IntProp(i, "Id").HasValue)) || view.Visible(i))).ToList();
            }

            var type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is DateTime || value is decimal) return value;

            var props = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0).ToList();
            if (!props.Any(p => p.PropertyType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(p.PropertyType))) return value;

            // Rebuild the wrapper with filtered lists (camelCase keys, as the API serializer writes them).
            var copy = new Dictionary<string, object?>();
            foreach (var p in props)
            {
                var v = p.GetValue(value);
                copy[JsonNamingPolicy.CamelCase.ConvertName(p.Name)] =
                    v != null && v is not string && v is IEnumerable ? Trim(v, view) : v;
            }

            return copy;
        }
    }
}
