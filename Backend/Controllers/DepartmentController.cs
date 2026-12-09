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
                query = query.Where(d => d.OrganizationId == orgId.Value || d.OrganizationId == 0);
            }
            return query;
        }

        private async Task<string?> ValidateParentDepartmentAsync(
            int? departmentId,
            int? parentDepartmentId,
            int? orgId)
        {
            if (!parentDepartmentId.HasValue)
                return null;

            if (departmentId.HasValue && parentDepartmentId.Value == departmentId.Value)
                return "A department cannot be its own parent.";

            var tenantDepts = await GetTenantDepartmentsQuery(orgId)
                .Select(d => new { d.Id, d.ParentDepartmentId })
                .ToListAsync();

            var lookup = tenantDepts.ToDictionary(d => d.Id, d => d.ParentDepartmentId);
            if (!lookup.ContainsKey(parentDepartmentId.Value))
                return "Selected parent department does not exist in the current organization.";

            if (departmentId.HasValue)
            {
                var visited = new HashSet<int> { departmentId.Value };
                int? cursor = parentDepartmentId.Value;
                while (cursor.HasValue)
                {
                    if (!visited.Add(cursor.Value))
                        return "Circular parent-child department hierarchy is not allowed.";

                    cursor = lookup.TryGetValue(cursor.Value, out var nextParentId)
                        ? nextParentId
                        : null;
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
            int? resolvedOrgId = dto.OrganizationId.HasValue && dto.OrganizationId.Value > 0
                ? dto.OrganizationId.Value
                : orgId;

            var validationError = await ValidateParentDepartmentAsync(null, dto.ParentDepartmentId, resolvedOrgId);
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
                Department_Id = dto.Department_Id,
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
                description: $"Created department '{department.DepartmentName}'",
                newValues: dto,
                user: User);

            return Ok(new { message = "Department created successfully", data = department });
        }

        // ✅ Get All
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

            return Ok(departments);
        }

        // ✅ Get Root (Main) Departments
        [Permission(ModuleIds.Departments, PermissionAction.View)]
        [HttpGet("roots")]
        public async Task<IActionResult> GetRoots()
        {
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
            var roots = await GetTenantDepartmentsQuery(orgId)
                .Where(d => d.ParentDepartmentId == null)
                .OrderBy(d => d.DepartmentName)
                .ThenBy(d => d.Id)
                .ToListAsync();

            return Ok(roots);
        }

        // ✅ Get Child Sub-Departments
        [Permission(ModuleIds.Departments, PermissionAction.View)]
        [HttpGet("children/{parentId}")]
        public async Task<IActionResult> GetChildren(int parentId)
        {
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User);
            var children = await GetTenantDepartmentsQuery(orgId)
                .Where(d => d.ParentDepartmentId == parentId)
                .OrderBy(d => d.DepartmentName)
                .ThenBy(d => d.Id)
                .ToListAsync();

            return Ok(children);
        }

        // ✅ Get Department Tree
        [Permission(ModuleIds.Departments, PermissionAction.View)]
        [HttpGet("tree")]
        public async Task<IActionResult> GetTree()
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

            object BuildNode(Department dept, HashSet<int> visited)
            {
                if (!visited.Add(dept.Id))
                {
                    return new
                    {
                        dept.Id,
                        dept.OrganizationId,
                        dept.DepartmentName,
                        dept.DepartmentHead,
                        dept.MembersCount,
                        dept.Building,
                        dept.Status,
                        dept.Department_Id,
                        dept.ParentDepartmentId,
                        dept.CreatedAt,
                        Children = Array.Empty<object>()
                    };
                }

                var childNodes = childrenLookup.TryGetValue(dept.Id, out var kids)
                    ? kids.Select(child => BuildNode(child, new HashSet<int>(visited))).ToList<object>()
                    : new List<object>();

                return new
                {
                    dept.Id,
                    dept.OrganizationId,
                    dept.DepartmentName,
                    dept.DepartmentHead,
                    dept.MembersCount,
                    dept.Building,
                    dept.Status,
                    dept.Department_Id,
                    dept.ParentDepartmentId,
                    dept.CreatedAt,
                    Children = childNodes
                };
            }

            var rootNodes = allDepartments
                .Where(d => !d.ParentDepartmentId.HasValue || !allDepartments.Any(p => p.Id == d.ParentDepartmentId.Value))
                .Select(root => BuildNode(root, new HashSet<int>()))
                .ToList();

            return Ok(rootNodes);
        }

        // ✅ Get By Id
        [Permission(ModuleIds.Departments, PermissionAction.View)]
        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var department = await _context.Departments.FindAsync(id);

            if (department == null)
                return NotFound("Department not found");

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
            int? effectiveOrgId = orgId.HasValue && orgId.Value > 0 ? orgId : department.OrganizationId;

            if (effectiveOrgId.HasValue && effectiveOrgId.Value > 0 &&
                department.OrganizationId > 0 && department.OrganizationId != effectiveOrgId.Value)
            {
                return Forbid();
            }

            var validationError = await ValidateParentDepartmentAsync(id, dto.ParentDepartmentId, effectiveOrgId);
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
            department.Department_Id = dto.Department_Id;
            department.ParentDepartmentId = dto.ParentDepartmentId;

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

            var hasChildren = await _context.Departments
                .AsNoTracking()
                .AnyAsync(d => d.ParentDepartmentId == id);

            if (hasChildren)
            {
                return BadRequest(new
                {
                    message = "Cannot delete a main department while it still has sub-departments. Please delete or reassign sub-departments first."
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
        var departments = await _context.Departments
            .AsNoTracking()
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