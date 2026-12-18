using System.Security.Claims;

using EmployeeManagementSystem.Data;

using EmployeeManagementSystem.Services;

using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Authorization

{

    // Who owns a company record addressed by its own id. Ownership comes from the record's

    // employee link(s) (the employee's company) or, where the table has one, its company

    // columns. Null = record not found (the action itself then answers 404).

    public sealed record RecordOwner(IReadOnlyList<string> EmployeeIds, int? AdminId, int? OrganizationId)

    {

        public bool HasCompany => AdminId.HasValue || OrganizationId.HasValue;

    }

    public static class RecordOwnership

    {

        private static RecordOwner Emp(params string?[] ids) =>

            new(ids.Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), null, null);

        public static async Task<RecordOwner?> ResolveAsync(AppDbContext db, string kind, string key)

        {

            int.TryParse(key, out var id);

            switch (kind)

            {

                case "leave":

                    return await db.EmployeeLeaves.AsNoTracking().Where(x => x.Id == id).Select(x => Emp(x.EmployeeId)).FirstOrDefaultAsync();

                case "wfh":

                    return await db.WorkFromHomeRequests.AsNoTracking().Where(x => x.Id == id).Select(x => Emp(x.EmployeeId)).FirstOrDefaultAsync();

                case "task":

                    return await db.TaskManagement.AsNoTracking().Where(x => x.Id == id).Select(x => Emp(x.AssignedTo)).FirstOrDefaultAsync();

                case "asset":

                    return await db.Assets.AsNoTracking().Where(x => x.Id == id).Select(x => Emp(x.AssignedTo)).FirstOrDefaultAsync();

                case "ticket":

                    {

                        var t = await db.Tickets.AsNoTracking().Where(x => x.Id == id)

                            .Select(x => new { x.AssignedTo, x.AssignedBy, x.ProjectId }).FirstOrDefaultAsync();

                        if (t == null) return null;

                        var assignees = await db.TicketAssignments.AsNoTracking().Where(a => a.TicketId == id).Select(a => a.EmployeeId).ToListAsync();

                        var owner = Emp(new[] { t.AssignedTo, t.AssignedBy }.Concat(assignees).ToArray());

                        if (owner.EmployeeIds.Count > 0) return owner;

                        var client = await ClientOfProjectAsync(db, t.ProjectId);

                        return client ?? owner;

                    }

                case "project":

                    {

                        // Project routes address the project by its code (Project_Id).

                        var p = await db.Projects.AsNoTracking().Where(x => x.Project_Id == key).Select(x => new { x.ClientId }).FirstOrDefaultAsync();

                        if (p == null) return null;

                        return await ClientAsync(db, p.ClientId) ?? Emp();

                    }

                case "clientId":

                    return await db.Clients.AsNoTracking().Where(x => x.Id == id).Select(x => new RecordOwner(new List<string>(), x.AdminId, x.OrganizationId)).FirstOrDefaultAsync();

                case "clientName":

                    return await db.Clients.AsNoTracking().Where(x => x.Client_Name == key).Select(x => new RecordOwner(new List<string>(), x.AdminId, x.OrganizationId)).FirstOrDefaultAsync();

                case "branch":

                    return await db.Branches.AsNoTracking().Where(x => x.Id == id).Select(x => new RecordOwner(new List<string>(), x.AdminId, x.OrganizationId)).FirstOrDefaultAsync();

                case "resignation":

                    return await db.EmployeeResignations.AsNoTracking().Where(x => x.ResignationId == id).Select(x => Emp(x.Employee_Id)).FirstOrDefaultAsync();

                case "settlement":

                    return await db.FullFinalSettlements.AsNoTracking().Where(x => x.SettlementId == id).Select(x => Emp(x.Employee_Id)).FirstOrDefaultAsync();

                case "shiftchange":

                    return await db.ShiftChangeRequests.AsNoTracking().Where(x => x.RequestId == id).Select(x => Emp(x.Employee_Id)).FirstOrDefaultAsync();

                case "roster":

                    return await db.ShiftRosters.AsNoTracking().Where(x => x.RosterId == id).Select(x => Emp(x.Employee_Id)).FirstOrDefaultAsync();

                case "rotation":

                    return await db.ShiftRotations.AsNoTracking().Where(x => x.RotationId == id).Select(x => Emp(x.Employee_Id)).FirstOrDefaultAsync();

                case "assignment":

                    return await db.EmployeeShiftAssignments.AsNoTracking().Where(x => x.AssignmentId == id).Select(x => Emp(x.Employee_Id)).FirstOrDefaultAsync();

                case "goal":

                    return await db.EmployeeGoals.AsNoTracking().Where(x => x.GoalId == id).Select(x => Emp(x.Employee_Id)).FirstOrDefaultAsync();

                case "appraisal":

                    return await db.Appraisals.AsNoTracking().Where(x => x.AppraisalId == id).Select(x => Emp(x.Employee_Id)).FirstOrDefaultAsync();

                case "relieving":

                    return await db.RelievingLetters.AsNoTracking().Where(x => x.Id == id).Select(x => Emp(x.EmployeeId)).FirstOrDefaultAsync();

                case "experience":

                    return await db.ExperienceLetters.AsNoTracking().Where(x => x.Id == id).Select(x => Emp(x.EmployeeId)).FirstOrDefaultAsync();

                case "taxdecl":

                    return await db.TaxDeclarations.AsNoTracking().Where(x => x.TaxDeclarationId == id).Select(x => Emp(x.Employee_Id)).FirstOrDefaultAsync();

                case "taxitem":

                    {

                        var declId = await db.TaxDeclarationItems.AsNoTracking().Where(x => x.ItemId == id).Select(x => (int?)x.TaxDeclarationId).FirstOrDefaultAsync();

                        return declId.HasValue ? await ResolveAsync(db, "taxdecl", declId.Value.ToString()) : null;

                    }

                case "taxproof":

                    {

                        var itemId = await db.TaxProofs.AsNoTracking().Where(x => x.ProofId == id).Select(x => (int?)x.ItemId).FirstOrDefaultAsync();

                        return itemId.HasValue ? await ResolveAsync(db, "taxitem", itemId.Value.ToString()) : null;

                    }

                default:

                    return null;

            }

        }

        private static async Task<RecordOwner?> ClientAsync(AppDbContext db, int? clientId) =>

            clientId.HasValue

                ? await db.Clients.AsNoTracking().Where(c => c.Id == clientId.Value)

                    .Select(c => new RecordOwner(new List<string>(), c.AdminId, c.OrganizationId)).FirstOrDefaultAsync()

                : null;

        private static async Task<RecordOwner?> ClientOfProjectAsync(AppDbContext db, int projectId)

        {

            var clientId = await db.Projects.AsNoTracking().Where(p => p.Id == projectId).Select(p => p.ClientId).FirstOrDefaultAsync();

            return await ClientAsync(db, clientId);

        }

        // Does a record with company columns belong to the caller's company?

        public static async Task<bool> SameCompanyAsync(ClaimsPrincipal user, string module, int? adminId, int? organizationId,

            IEmployeeScopeService scope, AppDbContext db)

        {

            if (AuthClaims.IsPlatformSuperAdmin(user)) return true;

            var caller = await scope.ResolveCompanyAsync(user, module);

            if (caller.Company == null) return false;

            if (caller.Company.OrganizationId.HasValue)

            {

                int org = caller.Company.OrganizationId.Value;

                if (organizationId == org) return true;

                if (!adminId.HasValue) return false;

                return await db.Admins.AsNoTracking().AnyAsync(a => a.Id == adminId.Value && a.OrganizationId == org);

            }

            return caller.Company.AdminId.HasValue && adminId == caller.Company.AdminId;

        }

    }

}

