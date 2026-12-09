using ClosedXML.Excel;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace EmployeeManagementSystem.Controllers
{
    // varsha - Departments controller with complete Audit Logging
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class DepartmentsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IAuditLogService _auditLogService; // varsha - Audit logging service

        public DepartmentsController(
            AppDbContext context,
            IAuditLogService auditLogService) // varsha
        {
            _context = context;
            _auditLogService = auditLogService; // varsha
        }

        private IQueryable<Department> GetTenantDepartmentsQuery(int? orgId)
        {
            var query = _context.Departments.AsNoTracking();
            if (orgId.HasValue && orgId.Value > 0)
            {
                query = query.Where(d => d.OrganizationId == orgId.Value);
            }
            return query;
        }

        private async Task<string> GenerateUniqueDepartmentCodeAsync()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                var candidate = $"DEPT-{Guid.NewGuid():N}".Substring(0, 13).ToUpperInvariant();
                bool exists = await _context.Departments
                    .AsNoTracking()
                    .AnyAsync(d => d.Department_Id == candidate);
                if (!exists)
                {
                    return candidate;
                }
            }

            return $"DEPT-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
        }

        private async Task<string?> ValidateDepartmentHierarchyAsync(
            int? departmentId,
            int? parentDepartmentId,
            string? departmentName,
            string? status,
            int? orgId)
        {
            var tenantDepts = await GetTenantDepartmentsQuery(orgId)
                .Select(d => new { d.Id, d.ParentDepartmentId, d.DepartmentName, d.Status })
                .ToListAsync();

            if (parentDepartmentId.HasValue)
            {
                if (departmentId.HasValue && parentDepartmentId.Value == departmentId.Value)
                    return "A department cannot be its own parent.";

                var parent = tenantDepts.FirstOrDefault(d => d.Id == parentDepartmentId.Value);
                if (parent == null)
                    return "Selected parent department does not exist in the current organization.";

                if (parent.ParentDepartmentId.HasValue)
                    return "A sub-department cannot be selected as a parent department. Only two levels (Main Department -> Sub Department) are supported.";

                if (string.Equals(status?.Trim(), "Active", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(parent.Status?.Trim(), "Inactive", StringComparison.OrdinalIgnoreCase))
                {
                    return "Cannot set a sub-department to Active while its Main Department is Inactive.";
                }

                if (departmentId.HasValue && tenantDepts.Any(d => d.ParentDepartmentId == departmentId.Value))
                    return "Cannot convert a Main Department that has Sub-Departments into a Sub-Department.";
            }

            var normalizedName = (departmentName ?? string.Empty).Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(normalizedName))
            {
                var duplicateSibling = tenantDepts.Any(d =>
                    d.Id != departmentId &&
                    d.ParentDepartmentId == parentDepartmentId &&
                    string.Equals((d.DepartmentName ?? string.Empty).Trim(), departmentName?.Trim(), StringComparison.OrdinalIgnoreCase));

                if (duplicateSibling)
                {
                    return parentDepartmentId.HasValue
                        ? $"Sub-department '{departmentName?.Trim()}' already exists under the selected Main Department."
                        : $"Main department '{departmentName?.Trim()}' already exists in this organization.";
                }
            }

            return null;
        }

        // ✅ Create Department
        [Permission(ModuleIds.Departments, PermissionAction.Add)]
        [HttpPost]
        public async Task<IActionResult> Create(DepartmentDto dto)
        {
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
            int? resolvedOrgId = orgId.HasValue && orgId.Value > 0
                ? orgId.Value
                : (dto.OrganizationId.HasValue && dto.OrganizationId.Value > 0 ? dto.OrganizationId.Value : null);

            var validationError = await ValidateDepartmentHierarchyAsync(
                null,
                dto.ParentDepartmentId,
                dto.DepartmentName,
                dto.Status,
                resolvedOrgId);
            if (validationError != null)
            {
                return BadRequest(new { message = validationError });
            }

            var department = new Department
            {
                OrganizationId = resolvedOrgId ?? 0,
                DepartmentName = dto.DepartmentName?.Trim(),
                DepartmentHead = dto.DepartmentHead,
                Building = dto.Building,
                Status = dto.Status,
                MembersCount = dto.MembersCount,
                Department_Id = string.IsNullOrWhiteSpace(dto.Department_Id)
                    ? await GenerateUniqueDepartmentCodeAsync()
                    : dto.Department_Id.Trim(),
                ParentDepartmentId = dto.ParentDepartmentId,
                CreatedAt = DateTime.UtcNow
            };

            await _context.Departments.AddAsync(department);
            await _context.SaveChangesAsync();

            // varsha - Audit department creation
            await _auditLogService.LogCreateAsync(
                module: "Departments",
                entityName: "Department",
                entityId: department.Department_Id ?? department.Id.ToString(),
                description: $"Created {(department.ParentDepartmentId.HasValue ? "sub-department" : "main department")} '{department.DepartmentName}'",
                newValues: dto,
                user: User);

            return Ok(new { message = "Department created successfully", data = department });
        }

        // ✅ Get All (flat list with hierarchy metadata for compatibility)
        [Permission(ModuleIds.Departments, PermissionAction.View)]
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
            var departments = await GetTenantDepartmentsQuery(orgId)
                .OrderBy(d => d.ParentDepartmentId.HasValue ? 1 : 0)
                .ThenBy(d => d.DepartmentName)
                .ThenBy(d => d.Id)
                .ToListAsync();

            var parentNames = departments
                .Where(d => !d.ParentDepartmentId.HasValue)
                .ToDictionary(d => d.Id, d => d.DepartmentName);
            var childCounts = departments
                .Where(d => d.ParentDepartmentId.HasValue)
                .GroupBy(d => d.ParentDepartmentId!.Value)
                .ToDictionary(g => g.Key, g => g.Count());

            var result = departments.Select(d => new
            {
                d.Id,
                d.OrganizationId,
                d.DepartmentName,
                d.DepartmentHead,
                d.MembersCount,
                d.Building,
                d.Status,
                d.Department_Id,
                d.ParentDepartmentId,
                ParentDepartmentName = d.ParentDepartmentId.HasValue && parentNames.TryGetValue(d.ParentDepartmentId.Value, out var pName)
                    ? pName
                    : null,
                SubDepartmentCount = childCounts.TryGetValue(d.Id, out var cCount) ? cCount : 0,
                IsMainDepartment = !d.ParentDepartmentId.HasValue,
                d.CreatedAt
            }).ToList();

            return Ok(result);
        }

        // ✅ Get Root (Main) Departments with Sub-Department counts
        [Permission(ModuleIds.Departments, PermissionAction.View)]
        [HttpGet("roots")]
        public async Task<IActionResult> GetRoots()
        {
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
            var tenantDepts = await GetTenantDepartmentsQuery(orgId)
                .OrderBy(d => d.DepartmentName)
                .ThenBy(d => d.Id)
                .ToListAsync();

            var childCounts = tenantDepts
                .Where(d => d.ParentDepartmentId.HasValue)
                .GroupBy(d => d.ParentDepartmentId!.Value)
                .ToDictionary(g => g.Key, g => g.Count());

            var roots = tenantDepts
                .Where(d => d.ParentDepartmentId == null)
                .Select(d => new
                {
                    d.Id,
                    d.OrganizationId,
                    d.DepartmentName,
                    d.DepartmentHead,
                    d.MembersCount,
                    d.Building,
                    d.Status,
                    d.Department_Id,
                    d.ParentDepartmentId,
                    SubDepartmentCount = childCounts.TryGetValue(d.Id, out var cCount) ? cCount : 0,
                    IsMainDepartment = true,
                    d.CreatedAt
                })
                .ToList();

            return Ok(roots);
        }

        // ✅ Get Child Sub-Departments by ParentDepartmentId
        [Permission(ModuleIds.Departments, PermissionAction.View)]
        [HttpGet("children/{parentId}")]
        public async Task<IActionResult> GetChildren(int parentId)
        {
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);

            var parent = await GetTenantDepartmentsQuery(orgId)
                .FirstOrDefaultAsync(d => d.Id == parentId);

            if (parent == null)
            {
                return NotFound(new { message = "Main department not found in the current organization." });
            }

            if (parent.ParentDepartmentId.HasValue)
            {
                return BadRequest(new { message = "Sub-departments cannot have child sub-departments." });
            }

            var children = await GetTenantDepartmentsQuery(orgId)
                .Where(d => d.ParentDepartmentId == parentId)
                .OrderBy(d => d.DepartmentName)
                .ThenBy(d => d.Id)
                .Select(d => new
                {
                    d.Id,
                    d.OrganizationId,
                    d.DepartmentName,
                    d.DepartmentHead,
                    d.MembersCount,
                    d.Building,
                    d.Status,
                    d.Department_Id,
                    d.ParentDepartmentId,
                    ParentDepartmentName = parent.DepartmentName,
                    IsMainDepartment = false,
                    d.CreatedAt
                })
                .ToListAsync();

            return Ok(children);
        }

        // ✅ Get Departments Grouped By Parent
        [Permission(ModuleIds.Departments, PermissionAction.View)]
        [HttpGet("grouped")]
        [HttpGet("tree")]
        public async Task<IActionResult> GetGrouped()
        {
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
            var allDepartments = await GetTenantDepartmentsQuery(orgId)
                .OrderBy(d => d.DepartmentName)
                .ThenBy(d => d.Id)
                .ToListAsync();

            var childrenLookup = allDepartments
                .Where(d => d.ParentDepartmentId.HasValue)
                .GroupBy(d => d.ParentDepartmentId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            var grouped = allDepartments
                .Where(d => !d.ParentDepartmentId.HasValue || !allDepartments.Any(p => p.Id == d.ParentDepartmentId.Value))
                .Select(root =>
                {
                    var kids = childrenLookup.TryGetValue(root.Id, out var list)
                        ? list
                        : new List<Department>();

                    var mappedKids = kids.Select(child => new
                    {
                        child.Id,
                        child.OrganizationId,
                        child.DepartmentName,
                        child.DepartmentHead,
                        child.MembersCount,
                        child.Building,
                        child.Status,
                        child.Department_Id,
                        child.ParentDepartmentId,
                        ParentDepartmentName = root.DepartmentName,
                        child.CreatedAt,
                        Children = Array.Empty<object>()
                    }).ToList();

                    return new
                    {
                        root.Id,
                        root.OrganizationId,
                        root.DepartmentName,
                        root.DepartmentHead,
                        root.MembersCount,
                        root.Building,
                        root.Status,
                        root.Department_Id,
                        root.ParentDepartmentId,
                        root.CreatedAt,
                        SubDepartmentCount = mappedKids.Count,
                        Children = mappedKids,
                        SubDepartments = mappedKids
                    };
                })
                .ToList();

            return Ok(grouped);
        }

        // ✅ Get By Id
        [Permission(ModuleIds.Departments, PermissionAction.View)]
        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
            var department = await _context.Departments.FindAsync(id);

            if (department == null)
                return NotFound("Department not found");

            if (orgId.HasValue && orgId.Value > 0 && department.OrganizationId != orgId.Value)
            {
                return Forbid();
            }

            return Ok(department);
        }

        // ✅ Update Department
        [Permission(ModuleIds.Departments, PermissionAction.Edit)]
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, DepartmentDto dto)
        {
            var department = await _context.Departments.FindAsync(id);

            if (department == null)
                return NotFound("Department not found");

            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
            if (orgId.HasValue && orgId.Value > 0 && department.OrganizationId != orgId.Value)
            {
                return Forbid();
            }

            int? effectiveOrgId = orgId.HasValue && orgId.Value > 0 ? orgId : department.OrganizationId;

            // Preserve hierarchy assignment on edit: never silently convert a child to main
            // or convert a main department to child when ParentDepartmentId is omitted.
            int? targetParentId = department.ParentDepartmentId.HasValue
                ? (dto.ParentDepartmentId ?? department.ParentDepartmentId)
                : dto.ParentDepartmentId;

            if (department.ParentDepartmentId.HasValue && !targetParentId.HasValue)
            {
                return BadRequest(new { message = "A sub-department must remain assigned to a Main Department." });
            }

            var validationError = await ValidateDepartmentHierarchyAsync(
                id,
                targetParentId,
                dto.DepartmentName,
                dto.Status,
                effectiveOrgId);
            if (validationError != null)
            {
                return BadRequest(new { message = validationError });
            }

            // varsha - Capture existing department state before mutation
            var oldValues = new
            {
                department.DepartmentName,
                department.DepartmentHead,
                department.Building,
                department.Status,
                department.Department_Id,
                department.ParentDepartmentId
            };

            department.DepartmentName = dto.DepartmentName?.Trim();
            department.DepartmentHead = dto.DepartmentHead;
            department.Building = dto.Building;
            department.Status = dto.Status;
            if (!string.IsNullOrWhiteSpace(dto.Department_Id))
            {
                department.Department_Id = dto.Department_Id.Trim();
            }
            department.ParentDepartmentId = targetParentId;

            // Consistent business rule: deactivating a Main Department also deactivates its Sub-Departments
            if (!department.ParentDepartmentId.HasValue &&
                string.Equals(dto.Status?.Trim(), "Inactive", StringComparison.OrdinalIgnoreCase))
            {
                var childDepartments = await _context.Departments
                    .Where(d => d.ParentDepartmentId == department.Id)
                    .ToListAsync();
                foreach (var child in childDepartments)
                {
                    child.Status = "Inactive";
                }
            }

            await _context.SaveChangesAsync();

            // varsha - Audit department update with full old and new values delta
            await _auditLogService.LogUpdateAsync(
                module: "Departments",
                entityName: "Department",
                entityId: department.Department_Id ?? department.Id.ToString(),
                description: $"Updated department '{department.DepartmentName}'",
                oldValues: oldValues,
                newValues: dto,
                user: User);

            return Ok(new { message = "Department updated successfully", data = department });
        }

        // ✅ Delete Department
        [Permission(ModuleIds.Departments, PermissionAction.Delete)]
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var department = await _context.Departments.FindAsync(id);

            if (department == null)
                return NotFound("Department not found");

            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
            if (orgId.HasValue && orgId.Value > 0 && department.OrganizationId != orgId.Value)
            {
                return Forbid();
            }

            var hasChildren = await _context.Departments
                .AsNoTracking()
                .AnyAsync(d => d.ParentDepartmentId == id);

            if (hasChildren)
            {
                return BadRequest(new
                {
                    message = "Cannot delete a Main Department while it has Sub-Departments. Please delete or reassign all Sub-Departments first."
                });
            }

            var deptName = (department.DepartmentName ?? string.Empty).Trim().ToLower();
            var sameNameDeptCount = await GetTenantDepartmentsQuery(orgId)
                .CountAsync(d => d.DepartmentName != null && d.DepartmentName.ToLower() == deptName);

            bool hasEmployees = await _context.Employees
                .AsNoTracking()
                .AnyAsync(e =>
                    (!orgId.HasValue || orgId.Value <= 0 || e.OrganizationId == orgId.Value) &&
                    ((!string.IsNullOrEmpty(department.Department_Id) && e.Department_Id == department.Department_Id) ||
                     (sameNameDeptCount <= 1 && e.Department != null && e.Department.ToLower() == deptName)));

            if (hasEmployees)
            {
                return BadRequest(new
                {
                    message = $"Cannot delete '{department.DepartmentName}' while employees are assigned to it. Reassign employees first."
                });
            }

            // varsha - Capture department state before deletion
            var oldValues = new
            {
                department.Id,
                department.DepartmentName,
                department.DepartmentHead,
                department.Building,
                department.Status,
                department.Department_Id,
                department.ParentDepartmentId
            };

            _context.Departments.Remove(department);
            await _context.SaveChangesAsync();

            // varsha - Audit department deletion
            await _auditLogService.LogDeleteAsync(
                module: "Departments",
                entityName: "Department",
                entityId: department.Department_Id ?? department.Id.ToString(),
                description: $"Deleted department '{department.DepartmentName}'",
                oldValues: oldValues,
                user: User);

            return Ok("Department deleted successfully");
        }

    //// ✅ Export Departments
    [Permission(ModuleIds.Departments, PermissionAction.View)]
    [HttpGet("export")]
    public async Task<IActionResult> ExportDepartments()
    {
        var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
        var departments = await GetTenantDepartmentsQuery(orgId)
            .OrderBy(d => d.ParentDepartmentId.HasValue ? 1 : 0)
            .ThenBy(d => d.DepartmentName)
            .ToListAsync();

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Departments");

        worksheet.Cell(1, 1).Value = "Department ID";
        worksheet.Cell(1, 2).Value = "Department Name";
        worksheet.Cell(1, 3).Value = "Department Head";
        worksheet.Cell(1, 4).Value = "Building";
        worksheet.Cell(1, 5).Value = "Status";
        worksheet.Cell(1, 6).Value = "Members Count";
        worksheet.Cell(1, 7).Value = "Created At";

        var header = worksheet.Range(1, 1, 1, 7);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F2937");
        header.Style.Font.FontColor = XLColor.White;

        int row = 2;

        foreach (var dept in departments)
        {
            worksheet.Cell(row, 1).Value = dept.Department_Id;
            worksheet.Cell(row, 2).Value = dept.DepartmentName;
            worksheet.Cell(row, 3).Value = dept.DepartmentHead;
            worksheet.Cell(row, 4).Value = dept.Building;
            worksheet.Cell(row, 5).Value = dept.Status;
            worksheet.Cell(row, 6).Value = dept.MembersCount;
            worksheet.Cell(row, 7).Value = dept.CreatedAt?.ToString("dd-MMM-yyyy") ?? "";

            row++;
        }

        worksheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Departments_{DateTime.Now:yyyyMMdd}.xlsx"
            );
        }
    }
}