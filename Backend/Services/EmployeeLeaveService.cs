//using ClosedXML.Excel;
//using EmployeeManagementSystem.Constants;
//using EmployeeManagementSystem.Data;
//using EmployeeManagementSystem.DTOs;
//using EmployeeManagementSystem.Helpers;
//using EmployeeManagementSystem.Interfaces;
//using EmployeeManagementSystem.Models;
//using EmployeeManagementSystem.Services;
//using Microsoft.AspNetCore.Http;
//using Microsoft.AspNetCore.Mvc;
//using Microsoft.EntityFrameworkCore;
//using OpenXmlPowerTools;
//using System.Net.Mail;
//using System.Security.Claims;

//public class EmployeeLeaveService : IEmployeeLeaveService
//{
//    private readonly AppDbContext _context;
//    private readonly IAdminNotificationService _notificationService;
//    private readonly IEmailService _emailService;
//    private readonly ILeaveBalanceService _leaveBalanceService;
//    private readonly IHttpContextAccessor _httpContextAccessor;
//    private readonly IPermissionService _permissionService;

//    public EmployeeLeaveService(
//        AppDbContext context,
//        IAdminNotificationService notificationService,
//        IEmailService emailService,
//        ILeaveBalanceService leaveBalanceService,
//        IHttpContextAccessor httpContextAccessor,
//        IPermissionService permissionService)
//    {
//        _context = context;
//        _notificationService = notificationService;
//        _emailService = emailService;
//        _leaveBalanceService = leaveBalanceService;
//        _httpContextAccessor = httpContextAccessor;
//        _permissionService = permissionService;
//    }

//    private async Task<(int? OrgId, List<string> EmployeeIds)> GetCurrentOrgEmployeeContextAsync(ClaimsPrincipal? user = null)
//    {
//        user ??= _httpContextAccessor.HttpContext?.User;
//        if (user == null)
//        {
//            return (null, new List<string>());
//        }

//        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

//        if (orgId.HasValue && orgId.Value > 0)
//        {
//            var empIds = await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
//                .Select(e => e.Employee_Id)
//                .ToListAsync();

//            return (orgId.Value, empIds);
//        }

//        if (adminIds != null && adminIds.Any())
//        {
//            var empIds = await CurrentUserHelper.FilterEmployeesByTenant(_context, null, adminIds)
//                .Select(e => e.Employee_Id)
//                .ToListAsync();

//            return (null, empIds);
//        }

//        return (null, new List<string>());
//    }

//    private LeaveSettings GetLeaveSettings(int? orgId = null)
//    {
//        var query = _context.LeaveSettings.AsNoTracking();
//        if (orgId.HasValue && orgId.Value > 0)
//        {
//            var orgSettings = query.FirstOrDefault(s => s.OrganizationId == orgId.Value);
//            if (orgSettings != null) return orgSettings;
//        }

//        var settings = query.FirstOrDefault();
//        if (settings == null)
//            throw new Exception("Leave Settings not configured.");

//        return settings;
//    }


//    private NotificationSettings GetNotificationSettings(int? orgId = null)
//    {
//        var query = _context.NotificationSettings.AsNoTracking();
//        if (orgId.HasValue && orgId.Value > 0)
//        {
//            var orgSettings = query.FirstOrDefault(s => s.OrganizationId == orgId.Value);
//            if (orgSettings != null) return orgSettings;
//        }

//        var settings = query.FirstOrDefault();

//        if (settings == null)
//            throw new Exception("Notification Settings not configured.");

//        return settings;
//    }

//    private static bool IsValidEmail(string? email)
//    {
//        if (string.IsNullOrWhiteSpace(email))
//            return false;

//        var trimmed = email.Trim();
//        if (!MailAddress.TryCreate(trimmed, out var parsed))
//            return false;

//        return string.Equals(parsed.Address, trimmed, StringComparison.OrdinalIgnoreCase) &&
//               parsed.Host.Contains('.') &&
//               !parsed.Host.StartsWith('.') &&
//               !parsed.Host.EndsWith('.');
//    }

//    private async Task<List<string>> GetEligibleConfiguredRoleEmailsAsync(
//        LeaveSettings leaveSettings,
//        int? organizationId,
//        List<int>? adminIds = null)
//    {
//        var approvalRoles = (leaveSettings.ApprovalRoles ?? string.Empty)
//            .Split(',', StringSplitOptions.RemoveEmptyEntries)
//            .Select(x => x.Trim().ToLower())
//            .Where(x => !string.IsNullOrWhiteSpace(x))
//            .Distinct()
//            .ToList();

//        if (!approvalRoles.Any())
//        {
//            return new List<string>();
//        }

//        var matchingRoleIds = await _context.Roles
//            .AsNoTracking()
//            .Where(r =>
//                r.IsActive &&
//                (!organizationId.HasValue || r.OrganizationId == null || r.OrganizationId == organizationId.Value) &&
//                !string.IsNullOrWhiteSpace(r.Name) &&
//                approvalRoles.Contains(r.Name.Trim().ToLower()))
//            .Select(r => r.RoleId)
//            .ToListAsync();

//        var employeesQuery = _context.Employees.AsNoTracking();

//        if (organizationId.HasValue && organizationId.Value > 0)
//        {
//            employeesQuery = employeesQuery.Where(x => x.OrganizationId == organizationId.Value);
//        }
//        else if (adminIds != null && adminIds.Any())
//        {
//            employeesQuery = employeesQuery.Where(x => x.AdminId.HasValue && adminIds.Contains(x.AdminId.Value));
//        }
//        else
//        {
//            employeesQuery = employeesQuery.Where(x => x.OrganizationId == null);
//        }

//        var candidateEmployees = await employeesQuery
//            .Where(x =>
//                !string.IsNullOrWhiteSpace(x.Status) &&
//                x.Status.Trim().ToLower() == "active" &&
//                (
//                    (x.RoleId.HasValue && matchingRoleIds.Contains(x.RoleId.Value)) ||
//                    (!string.IsNullOrWhiteSpace(x.RoleName) && approvalRoles.Contains(x.RoleName.Trim().ToLower()))
//                ))
//            .Select(x => new
//            {
//                x.Employee_Id,
//                x.Email
//            })
//            .ToListAsync();

//        if (!candidateEmployees.Any())
//        {
//            return new List<string>();
//        }

//        var authorizedEmployeeIds = await _permissionService.GetEmployeesWithModuleAccessAsync(
//            candidateEmployees.Select(x => x.Employee_Id),
//            ModuleIds.LeaveManagement);

//        return candidateEmployees
//            .Where(x => authorizedEmployeeIds.Contains(x.Employee_Id) && IsValidEmail(x.Email))
//            .Select(x => x.Email!.Trim())
//            .Distinct(StringComparer.OrdinalIgnoreCase)
//            .ToList();
//    }

//    public async Task<IActionResult> ApplyLeave(EmployeeLeaveDto dto, ClaimsPrincipal user)

//    {

//        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

//        var employee = await _context.Employees

//            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

//        if (employee == null)

//            return new BadRequestObjectResult(new { message = "Employee not found" });

//        // ============================================================
//        // Employee Details for Leave Email
//        // ============================================================

//        // Get employee designation
//        var personalInfo = await _context.EmployeePersonalInfos
//            .AsNoTracking()
//            .FirstOrDefaultAsync(x =>
//                x.Employee_Id == employee.Employee_Id);

//        var designation = personalInfo?.Designation ?? "Not Specified";


//        // Get project name
//        var projectName = await _context.TeamMembers
//            .AsNoTracking()
//            .Where(tm => tm.EmployeeId == employee.Employee_Id)
//            .Join(
//                _context.Teams,
//                tm => tm.TeamId,
//                t => t.Id,
//                (tm, t) => t.ProjectId)
//            .Join(
//                _context.Projects,
//                projectId => projectId,
//                p => p.Id,
//                (projectId, p) => p.Project_Name)
//            .FirstOrDefaultAsync();

//        projectName ??= "Not Assigned";


//        // Get probation status
//        DateTime joiningDate = employee.JoiningDate.Date;
//        DateTime probationEndDate = joiningDate.AddMonths(6);

//        bool probationCompleted =
//            DateTime.Today >= probationEndDate;

//        string probationStatus =
//            probationCompleted
//                ? "Completed"
//                : "Not Completed";
//        // Attachment validation
//        if (dto.Attachment != null)
//        {
//            var allowedExtensions = new[]
//            {
//        ".pdf",
//        ".jpg",
//        ".jpeg",
//        ".png",
//        ".webp"
//    };

//            var extension =
//                Path.GetExtension(dto.Attachment.FileName)
//                    .ToLowerInvariant();

//            if (!allowedExtensions.Contains(extension))
//            {
//                return new BadRequestObjectResult(new
//                {
//                    message = "Only PDF and image files are allowed."
//                });
//            }

//            // Maximum file size = 5 MB
//            if (dto.Attachment.Length > 5 * 1024 * 1024)
//            {
//                return new BadRequestObjectResult(new
//                {
//                    message = "Attachment size cannot exceed 5 MB."
//                });
//            }
//        }

//        var fromDate = dto.FromDate.Date;
//        var toDate = dto.ToDate.Date;
//        // Preserve the employee's complete submitted reason
//        // and convert line breaks for HTML email display.
//        var formattedReason = (dto.Reason ?? string.Empty)
//            .Replace("\r\n", "<br/>")
//            .Replace("\n", "<br/>");
//        var returnReason = $@"Dear Sir/Madam,

//I hope you are doing well.

//{dto.Reason}

//I kindly request you to consider and approve my leave application.

//Thank you for your time and consideration.

//Regards,
//{employee.Name}
//Employee ID: {employee.Employee_Id}";

//        var today = DateTime.Today;

//        // 1. From Date cannot be after To Date
//        if (fromDate > toDate)
//        {
//            return new BadRequestObjectResult(new
//            {
//                message = "From date cannot be greater than To date"
//            });
//        }

//        // 2. Do not allow previous dates
//        if (fromDate < today)
//        {
//            return new BadRequestObjectResult(new
//            {
//                message = "Leave cannot be applied for previous dates."
//            });
//        }

//        var alreadyApplied = await _context.EmployeeLeaves

//            .AsNoTracking()

//            .AnyAsync(l =>

//                l.EmployeeId == employee.Employee_Id &&

//                l.Status != "Rejected" &&

//                l.Status != "Cancelled" &&

//                fromDate <= l.ToDate.Date &&

//                toDate >= l.FromDate.Date

//            );

//        if (alreadyApplied)

//            return new BadRequestObjectResult(new

//            {

//                message = "You already applied leave for this date"

//            });

//        int workingDays = await CalculateWorkingDays(
//     fromDate,
//     toDate);

//        if (workingDays == 0)
//        {
//            return new BadRequestObjectResult(new
//            {
//                message = "Leave cannot be applied for weekends or holidays."
//            });
//        }

//        var approvalToken = Guid.NewGuid().ToString();
//        string? attachmentFileName = null;
//        string? attachmentPath = null;
//        string? attachmentPhysicalPath = null;


//        if (dto.Attachment != null && dto.Attachment.Length > 0)
//        {
//            var uploadFolder = Path.Combine(
//                Directory.GetCurrentDirectory(),
//                "wwwroot",
//                "uploads",
//                "leave-attachments"
//            );


//            if (!Directory.Exists(uploadFolder))
//                Directory.CreateDirectory(uploadFolder);

//            var extension =
//                Path.GetExtension(dto.Attachment.FileName)
//                    .ToLowerInvariant();

//            var uniqueFileName =
//                $"{Guid.NewGuid()}{extension}";

//            var physicalPath =
//                Path.Combine(uploadFolder, uniqueFileName);

//            using (var stream = new FileStream(
//                physicalPath,
//                FileMode.Create))
//            {
//                await dto.Attachment.CopyToAsync(stream);
//            }

//            attachmentFileName = Path.GetFileName(dto.Attachment.FileName);

//            attachmentPath =
//                $"/uploads/leave-attachments/{uniqueFileName}";
//            attachmentPhysicalPath = physicalPath;
//        }

//        var leave = new EmployeeLeave
//        {
//            OrganizationId = employee.OrganizationId ?? CurrentUserHelper.GetOrganizationId(user),
//            EmployeeId = employee.Employee_Id,
//            EmployeeName = employee.Name,
//            LeaveType = dto.LeaveType,
//            RequestedType = "Leave",
//            ApprovedType = null,
//            ApprovalRemarks = null,
//            FromDate = fromDate,
//            ToDate = toDate,
//            Reason = returnReason,
//            Status = "Pending",
//            ManagerStatus = "Pending",
//            HRStatus = "Pending",
//            ApprovalToken = approvalToken,
//            AttachmentFileName = attachmentFileName,
//            AttachmentPath = attachmentPath,
//            CreatedAt = DateTime.UtcNow
//        };

//        await _context.EmployeeLeaves.AddAsync(leave);
//        await _context.SaveChangesAsync();

//        var (tenantOrgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
//        var targetOrgId = employee.OrganizationId ?? tenantOrgId;
//        var leaveSettings = GetLeaveSettings(targetOrgId);

//        var internalEmails = await GetEligibleConfiguredRoleEmailsAsync(leaveSettings, targetOrgId, adminIds);

//        var externalEmails = leaveSettings.ExternalEmails?
//            .Split(';', StringSplitOptions.RemoveEmptyEntries)
//            .Select(x => x.Trim())
//            .Where(IsValidEmail)
//            .Distinct(StringComparer.OrdinalIgnoreCase)
//            .ToList() ?? new List<string>();

//        string baseUrl = "https://peoplehrsync.com";
//        var notification = GetNotificationSettings(targetOrgId);

//        if (!notification.EnableEmailNotifications ||
//            !notification.EnableLeaveEmails)
//        {
//            _context.AdminNotifications.Add(new AdminNotification
//            {
//                Title = "Leave Request",
//                Message = $"{employee.Name} applied for leave",
//                UserRole = "Manager",
//                IsRead = false,
//                CreatedAt = DateTime.UtcNow,
//                OrganizationId = employee.OrganizationId
//            });

//            await _context.SaveChangesAsync();
//            return new OkObjectResult(new
//            {
//                message = "Leave applied successfully",
//                employeeName = employee.Name,
//                employeeId = employee.Employee_Id,
//                designation = designation,
//                projectName = projectName,
//                probationStatus = probationStatus,
//                leaveType = dto.LeaveType,
//                fromDate = fromDate,
//                toDate = toDate,
//                reason = returnReason
//            });
//        }

//        foreach (var recipientEmail in internalEmails)
//        {
//            try
//            {
//                await _emailService.SendEmailWithAttachment(
//     recipientEmail,
//     $"Leave Approval Request - {employee.Name} ({employee.Employee_Id}) - #{leave.Id}",
//     $@"
//<html>
//<body style='font-family:Calibri,Arial,sans-serif;font-size:14px;color:#333;'>

//<p>Dear Sir/Madam,</p>

//<p>
//I hope you are doing well.
//</p>

//<p>
//This is to inform you that <b>{employee.Name}</b>
//(Employee ID: <b>{employee.Employee_Id}</b>) has submitted a leave application
//for the period from <b>{fromDate:dd-MMM-yyyy}</b>
//to <b>{toDate:dd-MMM-yyyy}</b>.
//</p>

//<p>
//<b>Reason for Leave:</b>
//</p>

//<div style='margin-left:20px;'>
//{formattedReason}
//</div>

//<p>
//I kindly request you to review the leave application and
//consider the request for approval.
//</p>

//<p>
//Thank you for your time and consideration.
//</p>

//<p>
//Regards,<br/>
//<b>{employee.Name}</b><br/>
//Employee ID: {employee.Employee_Id}
//</p>

//<hr/>

//<h3>Leave Application Details</h3>

//<table border='1'
//       cellpadding='8'
//       cellspacing='0'
//       style='border-collapse:collapse;width:100%;'>

//<tr>
//    <td><b>Employee Name</b></td>
//    <td>{employee.Name}</td>
//</tr>

//<tr>
//    <td><b>Employee ID</b></td>
//    <td>{employee.Employee_Id}</td>
//</tr>

//<tr>
//    <td><b>Designation</b></td>
//    <td>{designation}</td>
//</tr>

//<tr>
//    <td><b>Project Name</b></td>
//    <td>{projectName}</td>
//</tr>

//<tr>
//    <td><b>Probation Status</b></td>
//    <td>{probationStatus}</td>
//</tr>

//<tr>
//    <td><b>Leave Type</b></td>
//    <td>{dto.LeaveType}</td>
//</tr>

//<tr>
//    <td><b>From Date</b></td>
//    <td>{fromDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//    <td><b>To Date</b></td>
//    <td>{toDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//    <td><b>Applied On</b></td>
//    <td>{leave.CreatedAt.ToLocalTime():dd-MMM-yyyy hh:mm:ss tt}</td>
//</tr>

//</table>

//<br/>

//<p>
//Please log in to the EMS application using the link below:
//</p>

//<p>
//<a href='https://hrms.pirnav.com/login' target='_blank'>
//EMS Login Portal
//</a>
//</p>

//<p>
//After logging in, navigate to:
//<br/>
//<b>Leave Management → Pending Requests</b>
//</p>

//<p>
//Please review the application and take the necessary action.
//</p>

//<p>
//Thank you for your time and consideration.
//</p>

//<p>
//Regards,<br/>
//<b>PIRNAV EMS</b><br/>
//Employee Management System<br/>
//Pirnav Software Solutions Pvt. Ltd.
//</p>

//</body>
//</html>",
//     attachmentPhysicalPath ?? string.Empty
// );
//            }
//            catch (Exception ex)
//            {
//                Console.WriteLine($"Failed to send leave notification email to {recipientEmail}: {ex.Message}");
//            }
//        }

//        if (externalEmails != null && externalEmails.Any())
//        {
//            foreach (var externalEmail in externalEmails)
//            {
//                // ============================================================
//                // APPROVE AS LEAVE URL
//                // ============================================================

//                var approveAsLeaveLink =
//      $"{baseUrl}/api/EmployeeLeave/mail-action?leaveId={leave.Id}&action=ApproveAsLeave&token={approvalToken}&approverEmail={externalEmail}";

//                var approveAsWFHLink =
//                    $"{baseUrl}/api/EmployeeLeave/mail-action?leaveId={leave.Id}&action=ApproveAsWFH&token={approvalToken}&approverEmail={externalEmail}";

//                var rejectLink =
//                    $"{baseUrl}/api/EmployeeLeave/mail-action?leaveId={leave.Id}&action=Reject&token={approvalToken}&approverEmail={externalEmail}";
//                try
//                {
//                    await _emailService.SendEmailWithAttachment(
//                    externalEmail,
//                    $"Leave Approval Required - {employee.Name} - Leave #{leave.Id}",
//                    $@"
//<html>

//<body style='font-family:Calibri,Arial,sans-serif;font-size:14px;color:#333;'>

//<p>Dear Sir/Madam,</p>

//<p>
//I hope you are doing well.
//</p>

//<p>
//This is to inform you that <b>{employee.Name}</b>
//(Employee ID: <b>{employee.Employee_Id}</b>) has submitted a leave application
//for the period from <b>{fromDate:dd-MMM-yyyy}</b>
//to <b>{toDate:dd-MMM-yyyy}</b>.
//</p>

//<p>
//<b>Reason for Leave:</b>
//</p>

//<div style='margin-left:20px;'>
//{formattedReason}
//</div>

//<p>
//I kindly request you to review the leave application and
//consider the request for approval.
//</p>

//<p>
//Thank you for your time and consideration.
//</p>

//<p>
//Regards,<br/>
//<b>{employee.Name}</b><br/>
//Employee ID: {employee.Employee_Id}
//</p>

//<hr/>

//<h3>Leave Application Details</h3>

//<table border='1'
//       cellpadding='8'
//       cellspacing='0'
//       style='border-collapse:collapse;width:100%;'>

//<tr>
//    <td><b>Employee Name</b></td>
//    <td>{employee.Name}</td>
//</tr>

//<tr>
//    <td><b>Employee ID</b></td>
//    <td>{employee.Employee_Id}</td>
//</tr>

//<tr>
//    <td><b>Leave Type</b></td>
//    <td>{dto.LeaveType}</td>
//</tr>

//<tr>
//    <td><b>From Date</b></td>
//    <td>{fromDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//    <td><b>To Date</b></td>
//    <td>{toDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//    <td><b>Applied On</b></td>
//    <td>{leave.CreatedAt.ToLocalTime():dd-MMM-yyyy hh:mm:ss tt}</td>
//</tr>

//</table>

//<br/>

//<p>
//Please review the leave application and select the appropriate action below:
//</p>

//<br/>

//<a href='{approveAsLeaveLink}'
//style='background-color:green;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;margin-right:10px;display:inline-block;'>
//Approve as Leave
//</a>

//<a href='{approveAsWFHLink}'
//style='background-color:#007bff;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;margin-right:10px;display:inline-block;'>
//Approve as WFH
//</a>

//<a href='{rejectLink}'
//style='background-color:red;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;display:inline-block;'>
//Reject
//</a>

//<br/>
//<br/>

//<p>
//After selecting the appropriate option, the leave application
//will be updated accordingly in the EMS application.
//</p>

//<p>
//Thank you for your time and consideration.
//</p>

//<p>
//Regards,<br/>
//<b>PIRNAV EMS</b><br/>
//Employee Management System<br/>
//Pirnav Software Solutions Pvt. Ltd.
//</p>

//</body>

//</html>",
//                    attachmentPhysicalPath ?? string.Empty
//                );
//                }
//                catch (Exception ex)
//                {
//                    Console.WriteLine($"Failed to send external leave notification email to {externalEmail}: {ex.Message}");
//                }
//            }
//        }

//        _context.AdminNotifications.Add(new AdminNotification
//        {
//            Title = "Leave Request",

//            Message = $"{employee.Name} applied for leave",

//            UserRole = "Manager",

//            IsRead = false,

//            CreatedAt = DateTime.UtcNow,

//            OrganizationId = employee.OrganizationId
//        });

//        await _context.SaveChangesAsync();

//        return new OkObjectResult(new
//        {
//            message = "Leave applied successfully"
//        });
//    }


//    private async Task UpdateAttendanceForApprovedLeave(
//    EmployeeLeave leave,
//    int paidLeaveDays,
//    int lopDays)
//    {
//        var currentDate = leave.FromDate.Date;

//        while (currentDate <= leave.ToDate.Date)
//        {
//            // Skip weekends
//            if (currentDate.DayOfWeek == DayOfWeek.Saturday ||
//                currentDate.DayOfWeek == DayOfWeek.Sunday)
//            {
//                currentDate = currentDate.AddDays(1);
//                continue;
//            }

//            // Skip holidays
//            var isHoliday = await _context.Holidays
//                .AnyAsync(h => h.Holiday_Date.Date == currentDate);

//            if (isHoliday)
//            {
//                currentDate = currentDate.AddDays(1);
//                continue;
//            }

//            var attendance = await _context.Attendance
//                .FirstOrDefaultAsync(a =>
//                    a.Employee_Id == leave.EmployeeId &&
//                    a.Attendance_Date.Date == currentDate);

//            if (attendance == null)
//            {
//                attendance = new Attendance
//                {
//                    Employee_Id = leave.EmployeeId,
//                    Attendance_Date = currentDate
//                };

//                _context.Attendance.Add(attendance);
//            }

//            if (paidLeaveDays > 0)
//            {
//                attendance.Status = "OL";
//                paidLeaveDays--;
//            }
//            else if (lopDays > 0)
//            {
//                attendance.Status = "LOP";
//                lopDays--;
//            }

//            currentDate = currentDate.AddDays(1);
//        }

//        await _context.SaveChangesAsync();
//    }

//    private async Task UpdateAttendanceForApprovedWFH(
//    EmployeeLeave leave)
//    {
//        var currentDate = leave.FromDate.Date;

//        while (currentDate <= leave.ToDate.Date)
//        {
//            // Skip Saturday and Sunday
//            if (currentDate.DayOfWeek == DayOfWeek.Saturday ||
//                currentDate.DayOfWeek == DayOfWeek.Sunday)
//            {
//                currentDate = currentDate.AddDays(1);
//                continue;
//            }

//            // Skip holidays
//            var isHoliday = await _context.Holidays
//                .AnyAsync(h => h.Holiday_Date.Date == currentDate);

//            if (isHoliday)
//            {
//                currentDate = currentDate.AddDays(1);
//                continue;
//            }

//            var attendance = await _context.Attendance
//                .FirstOrDefaultAsync(a =>
//                    a.Employee_Id == leave.EmployeeId &&
//                    a.Attendance_Date.Date == currentDate);

//            if (attendance == null)
//            {
//                attendance = new Attendance
//                {
//                    Employee_Id = leave.EmployeeId,
//                    Attendance_Date = currentDate
//                };

//                _context.Attendance.Add(attendance);
//            }

//            // Final approved type is WFH
//            attendance.Status = "WFH";

//            currentDate = currentDate.AddDays(1);
//        }

//        await _context.SaveChangesAsync();
//    }

//    public async Task<IActionResult> UpdateStatus(
//     LeaveApprovalDto dto,
//     ClaimsPrincipal user)
//    {
//        var leave = await _context.EmployeeLeaves
//    .FirstOrDefaultAsync(x => x.Id == dto.RequestId);

//        if (leave == null)
//            return new NotFoundObjectResult("Leave not found");

//        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
//        if (orgId.HasValue && leave.OrganizationId.HasValue && leave.OrganizationId.Value != orgId.Value)
//        {
//            return new NotFoundObjectResult("Leave not found");
//        }
//        else if (adminIds != null && adminIds.Any() && !string.IsNullOrWhiteSpace(leave.EmployeeId))
//        {
//            var isMember = await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
//                .AnyAsync(e => e.Employee_Id == leave.EmployeeId);
//            if (!isMember) return new NotFoundObjectResult("Leave not found");
//        }

//        if (leave.Status != null &&
//            leave.Status.StartsWith("Approved"))
//        {
//            return new BadRequestObjectResult("Already approved");
//        }

//        if (leave.Status == "Rejected")
//        {
//            return new BadRequestObjectResult("Already rejected");
//        }

//        if (dto.Decision != "ApproveAsLeave" &&
//            dto.Decision != "ApproveAsWFH" &&
//            dto.Decision != "Reject")
//        {
//            return new BadRequestObjectResult(
//                "Invalid approval decision.");
//        }

//        // Existing approver identification continues below...
//        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

//        string approverName = "";

//        // ----------------------------------------------------
//        // First check Employees
//        // ----------------------------------------------------

//        var loggedInEmployee = await _context.Employees
//            .FirstOrDefaultAsync(x => x.Email.ToLower() == email);

//        if (loggedInEmployee != null)
//        {
//            approverName = loggedInEmployee.Name;
//        }
//        else
//        {
//            // ------------------------------------------------
//            // If not an employee, check Admins table
//            // ------------------------------------------------

//            var admin = await _context.Admins
//                .FirstOrDefaultAsync(x => x.Email.ToLower() == email);

//            if (admin == null)
//                return new UnauthorizedObjectResult("User not found");

//            // If Admin table has Name column
//            // approverName = admin.Name;

//            // Otherwise use email
//            approverName = admin.Email?
//     .Split('@')[0]
//     .Trim();
//        }

//        // Take only first name
//        approverName = approverName
//            .Trim()
//            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
//            .FirstOrDefault() ?? approverName;
//        //var role = loggedInUser.RoleName?.Trim();

//        ////if (!string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase) &&
//        ////    !string.Equals(role, "HR", StringComparison.OrdinalIgnoreCase))
//        ////{
//        ////    return new BadRequestObjectResult(
//        ////        "Only Manager or HR can approve leave");
//        ////}
//        //Console.WriteLine($"Original Name = {approver.Name}");
//        //Console.WriteLine($"First Name = {approverName}");

//        //// Save approver details


//        leave.ApprovedBy = approverName;
//        leave.ApprovedOn = DateTime.UtcNow;

//        leave.ApprovalRemarks = dto.ApprovalRemark;
//        //if (string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase))
//        //{
//        //    leave.ManagerStatus = status;
//        //}

//        //if (string.Equals(role, "HR", StringComparison.OrdinalIgnoreCase))
//        //{
//        //    leave.HRStatus = status;
//        //}
//        var employee = await _context.Employees
//    .FirstOrDefaultAsync(x => x.Employee_Id == leave.EmployeeId);
//        if (dto.Decision == "ApproveAsLeave")
//        {
//            leave.Status = $"Approved By {approverName}";
//            leave.ApprovedType = "Leave";
//            leave.LeaveType = leave.ApprovedType;
//            if (employee == null)
//            {
//                return new BadRequestObjectResult(
//                    "Employee not found.");
//            }

//            DateTime joiningDate = employee.JoiningDate.Date;

//            // 6 months probation
//            DateTime probationEndDate = joiningDate.AddMonths(6);


//            // =====================================================
//            // CASE 1: ENTIRE LEAVE IS DURING PROBATION
//            // =====================================================

//            if (leave.ToDate.Date < probationEndDate)
//            {
//                int lopDays = await CalculateLeaveDaysForProbation(
//                    leave.FromDate,
//                    leave.ToDate);

//                leave.PaidLeaveDays = 0;
//                leave.LOPDays = lopDays;

//                await UpdateAttendanceForApprovedLeave(
//                    leave,
//                    0,
//                    lopDays);
//            }

//            // =====================================================
//            // CASE 2: LEAVE CROSSES PROBATION END DATE
//            // Example:
//            // Probation ends Aug 10
//            // Leave Aug 8 - Aug 12
//            // Aug 8-9 = LOP
//            // Aug 10-12 = normal leave policy
//            // =====================================================

//            else if (leave.FromDate.Date < probationEndDate &&
//                     leave.ToDate.Date >= probationEndDate)
//            {
//                DateTime probationLeaveEnd =
//                    probationEndDate.AddDays(-1);

//                int probationLopDays =
//                    await CalculateLeaveDaysForProbation(
//                        leave.FromDate,
//                        probationLeaveEnd);

//                // Normal leave starts from probation completion date
//                var originalFromDate = leave.FromDate;

//                leave.FromDate = probationEndDate;

//                var result =
//                    await _leaveBalanceService.ApproveLeaveAsync(leave);

//                // Restore original leave date
//                leave.FromDate = originalFromDate;

//                leave.PaidLeaveDays =
//                    result.PaidLeaves;

//                leave.LOPDays =
//                    probationLopDays + result.LopDays;

//                // We will handle attendance separately below
//                await UpdateProbationCrossingLeaveAttendance(
//                    leave,
//                    probationEndDate,
//                    result.PaidLeaves,
//                    result.LopDays);
//            }

//            // =====================================================
//            // CASE 3: PROBATION ALREADY COMPLETED
//            // Existing logic
//            // =====================================================

//            else
//            {
//                var result =
//                    await _leaveBalanceService.ApproveLeaveAsync(leave);

//                leave.PaidLeaveDays =
//                    result.PaidLeaves;

//                leave.LOPDays =
//                    result.LopDays;

//                await UpdateAttendanceForApprovedLeave(
//                    leave,
//                    result.PaidLeaves,
//                    result.LopDays);
//            }


//            // Continue your existing notification code here...
//            _context.UserNotifications.Add(new UserNotification
//            {
//                Employee_Id = leave.EmployeeId,
//                Title = "Leave Approved",
//                Message = $"Your leave request has been approved by {approverName}.",
//                IsRead = false,
//                CreatedAt = DateTime.UtcNow
//            });

//            await _context.SaveChangesAsync();

//            // Fixed email addresses
//            var targetOrgId = leave.OrganizationId ?? employee?.OrganizationId ?? orgId;
//            var leaveSettings = GetLeaveSettings(targetOrgId);

//            var emailList = leaveSettings.ExternalEmails?
//                .Split(';', StringSplitOptions.RemoveEmptyEntries)
//                .Select(x => x.Trim())
//                .Where(IsValidEmail)
//                .Distinct(StringComparer.OrdinalIgnoreCase)
//                .ToList() ?? new List<string>();

//            // Fetch eligible employees belonging to configured roles with effective Leave Management permission (ModuleId = 60)
//            var roleEmails = await GetEligibleConfiguredRoleEmailsAsync(leaveSettings, targetOrgId, adminIds);

//            // Add role emails
//            emailList.AddRange(roleEmails);

//            // Add employee email
//            if (employee != null && IsValidEmail(employee.Email))
//            {
//                emailList.Add(employee.Email!.Trim());
//            }

//            // Remove duplicate email IDs
//            emailList = emailList
//                .Distinct(StringComparer.OrdinalIgnoreCase)
//                .ToList();

//            string body = $@"
//<h3>Leave Request Approved</h3>

//<p>Dear Team,</p>

//<p>The following leave request has been approved.</p>

//<table border='1' cellpadding='8' cellspacing='0' style='border-collapse:collapse;'>
//    <tr>
//        <td><b>Employee Name</b></td>
//        <td>{leave.EmployeeName}</td>
//    </tr>
//    <tr>
//        <td><b>Employee ID</b></td>
//        <td>{leave.EmployeeId}</td>
//    </tr>
//    <tr>
//        <td><b>Leave Type</b></td>
//        <td>{leave.LeaveType}</td>
//    </tr>
//    <tr>
//        <td><b>From Date</b></td>
//        <td>{leave.FromDate:dd-MMM-yyyy}</td>
//    </tr>
//    <tr>
//        <td><b>To Date</b></td>
//        <td>{leave.ToDate:dd-MMM-yyyy}</td>
//    </tr>
//    <tr>
//        <td><b>Reason</b></td>
//        <td>{leave.Reason}</td>
//    </tr>
//    <tr>
//        <td><b>Approved By</b></td>
//        <td>{approverName}</td>
//    </tr>
//    <tr>
//        <td><b>Approved On</b></td>
//        <td>{DateTime.Now:dd-MMM-yyyy hh:mm tt}</td>
//    </tr>
//</table>

//<br/>

//<p>Regards,<br/>EMS Team</p>";

//            // Send email to everyone

//            var notification = GetNotificationSettings(targetOrgId);

//            if (notification.EnableEmailNotifications &&
//                notification.EnableLeaveEmails)
//            {

//                foreach (var mail in emailList)
//                {
//                    try
//                    {
//                        await _emailService.SendEmailAsync(
//                            mail,
//                            "Leave Approved",
//                            body);
//                    }
//                    catch (Exception ex)
//                    {
//                        Console.WriteLine($"Failed to send email to {mail}: {ex.Message}");
//                    }
//                }
//            }

//            //await RecalculateLeaveBalance(leave.EmployeeId);

//            return new OkObjectResult($"Leave approved by {approverName}");
//        }
//        else if (dto.Decision == "ApproveAsWFH")
//        {
//            leave.Status = $"Approved As WFH By {approverName}";
//            leave.ApprovedType = "WFH";
//            leave.LeaveType = leave.ApprovedType;

//            await UpdateAttendanceForApprovedWFH(leave);

//            _context.UserNotifications.Add(new UserNotification
//            {
//                Employee_Id = leave.EmployeeId,
//                Title = "Work From Home Approved",
//                Message = $"Your request has been approved as Work From Home by {approverName}.",
//                IsRead = false,
//                CreatedAt = DateTime.UtcNow
//            });

//            await _context.SaveChangesAsync();

//            return new OkObjectResult(
//                $"Request approved as Work From Home by {approverName}");
//        }
//        else
//        {
//            // ============================================================
//            // 3. REJECT LEAVE
//            // ============================================================

//            if (string.IsNullOrWhiteSpace(dto.ApprovalRemark))
//            {
//                return new BadRequestObjectResult(new
//                {
//                    message = "Please provide a reason for rejecting the leave."
//                });
//            }

//            leave.Status = $"Rejected By {approverName}";
//            leave.ApprovalRemarks = dto.ApprovalRemark.Trim();
//            leave.ApprovedBy = approverName;
//            leave.ApprovedOn = DateTime.UtcNow;
//            leave.ApprovedType = null;

//            await _context.SaveChangesAsync();

//            // Fixed email addresses
//            var targetOrgId = leave.OrganizationId ?? employee?.OrganizationId ?? orgId;
//            var leaveSettings = GetLeaveSettings(targetOrgId);

//            var emailList = leaveSettings.ExternalEmails?
//                .Split(';', StringSplitOptions.RemoveEmptyEntries)
//                .Select(x => x.Trim())
//                .Where(IsValidEmail)
//                .Distinct(StringComparer.OrdinalIgnoreCase)
//                .ToList() ?? new List<string>();

//            // Fetch eligible employees belonging to configured roles with effective Leave Management permission (ModuleId = 60)
//            var roleEmails = await GetEligibleConfiguredRoleEmailsAsync(leaveSettings, targetOrgId, adminIds);

//            emailList.AddRange(roleEmails);

//            // Add employee email
//            if (employee != null &&
//                IsValidEmail(employee.Email))
//            {
//                emailList.Add(employee.Email!.Trim());
//            }

//            emailList = emailList
//                .Distinct(StringComparer.OrdinalIgnoreCase)
//                .ToList();

//            string body = $@"
//<h3>Leave Request Rejected</h3>

//<p>Dear Team,</p>

//<p>The following leave request has been rejected.</p>

//<table border='1'
//       cellpadding='8'
//       cellspacing='0'
//       style='border-collapse:collapse;'>

//<tr>
//<td><b>Employee Name</b></td>
//<td>{leave.EmployeeName}</td>
//</tr>

//<tr>
//<td><b>Employee ID</b></td>
//<td>{leave.EmployeeId}</td>
//</tr>

//<tr>
//<td><b>Leave Type</b></td>
//<td>{leave.LeaveType}</td>
//</tr>

//<tr>
//<td><b>From Date</b></td>
//<td>{leave.FromDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>To Date</b></td>
//<td>{leave.ToDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>Reason</b></td>
//<td>{leave.Reason}</td>
//</tr>

//<tr>
//<td><b>Approval Remark</b></td>
//<td>{leave.ApprovalRemarks}</td>
//</tr>

//<tr>
//<td><b>Rejected By</b></td>
//<td>{approverName}</td>
//</tr>

//<tr>
//<td><b>Rejected On</b></td>
//<td>{DateTime.Now:dd-MMM-yyyy hh:mm tt}</td>
//</tr>

//</table>

//<br/>

//<p>Regards,<br/>EMS Team</p>";
//            var notification = GetNotificationSettings(targetOrgId);

//            if (notification.EnableEmailNotifications &&
//                notification.EnableLeaveEmails)
//            {
//                foreach (var mail in emailList)
//                {
//                    try
//                    {
//                        await _emailService.SendEmailAsync(
//                            mail,
//                            "Leave Rejected",
//                            body);
//                    }
//                    catch (Exception ex)
//                    {
//                        Console.WriteLine(
//                            $"Failed to send email to {mail}: {ex.Message}");
//                    }
//                }
//            }

//            return new OkObjectResult(
//                $"Leave rejected by {approverName}");
//        }
//    }
//    private async Task<int> CalculateLeaveDaysForProbation(
//    DateTime fromDate,
//    DateTime toDate)
//    {
//        int lopDays = 0;

//        for (DateTime date = fromDate.Date;
//             date <= toDate.Date;
//             date = date.AddDays(1))
//        {
//            // Skip weekends
//            if (date.DayOfWeek == DayOfWeek.Saturday ||
//                date.DayOfWeek == DayOfWeek.Sunday)
//            {
//                continue;
//            }

//            // Skip holidays
//            bool isHoliday = await _context.Holidays
//                .AnyAsync(h =>
//                    h.Holiday_Date.Date == date.Date);

//            if (isHoliday)
//            {
//                continue;
//            }

//            lopDays++;
//        }

//        return lopDays;
//    }

//    private async Task UpdateProbationCrossingLeaveAttendance(
//    EmployeeLeave leave,
//    DateTime probationEndDate,
//    int paidLeaveDays,
//    int normalLopDays)
//    {
//        var currentDate = leave.FromDate.Date;

//        while (currentDate <= leave.ToDate.Date)
//        {
//            // Skip weekends
//            if (currentDate.DayOfWeek == DayOfWeek.Saturday ||
//                currentDate.DayOfWeek == DayOfWeek.Sunday)
//            {
//                currentDate = currentDate.AddDays(1);
//                continue;
//            }

//            // Skip holidays
//            bool isHoliday = await _context.Holidays
//                .AnyAsync(h =>
//                    h.Holiday_Date.Date == currentDate);

//            if (isHoliday)
//            {
//                currentDate = currentDate.AddDays(1);
//                continue;
//            }

//            var attendance = await _context.Attendance
//                .FirstOrDefaultAsync(a =>
//                    a.Employee_Id == leave.EmployeeId &&
//                    a.Attendance_Date.Date == currentDate);

//            if (attendance == null)
//            {
//                attendance = new Attendance
//                {
//                    Employee_Id = leave.EmployeeId,
//                    Attendance_Date = currentDate
//                };

//                _context.Attendance.Add(attendance);
//            }


//            // ==============================================
//            // BEFORE PROBATION COMPLETION
//            // ==============================================

//            if (currentDate < probationEndDate)
//            {
//                attendance.Status = "LOP";
//            }

//            // ==============================================
//            // AFTER PROBATION COMPLETION
//            // ==============================================

//            else
//            {
//                if (paidLeaveDays > 0)
//                {
//                    attendance.Status = "OL";
//                    paidLeaveDays--;
//                }
//                else if (normalLopDays > 0)
//                {
//                    attendance.Status = "LOP";
//                    normalLopDays--;
//                }
//            }

//            currentDate = currentDate.AddDays(1);
//        }

//        await _context.SaveChangesAsync();
//    }
//    public async Task<IActionResult> GetAllLeaves(ClaimsPrincipal user)
//    {
//        var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync(user);
//        var today = DateTime.Today;

//        var query = _context.EmployeeLeaves.AsQueryable();
//        if (orgId.HasValue && orgId.Value > 0)
//        {
//            query = query.Where(x => x.OrganizationId == orgId.Value);
//        }
//        else if (tenantEmployeeIds != null && tenantEmployeeIds.Any())
//        {
//            query = query.Where(x => tenantEmployeeIds.Contains(x.EmployeeId));
//        }
//        else
//        {
//            return new OkObjectResult(new List<object>());
//        }

//        var leaves = await query
//            .OrderByDescending(x =>
//                x.Status.StartsWith("Approved") &&
//                x.FromDate.Date <= today &&
//                x.ToDate.Date >= today)
//            .ThenByDescending(x => x.CreatedAt)
//            .Select(x => new
//            {
//                x.Id,
//                EmployeeId = x.EmployeeId,
//                EmployeeName = x.EmployeeName,

//                Designation = _context.EmployeePersonalInfos
//                    .Where(pi => pi.Employee_Id == x.EmployeeId)
//                    .Select(pi => pi.Designation)
//                    .FirstOrDefault() ?? "Not Specified",

//                ProjectName = _context.TeamMembers
//                    .Where(tm => tm.EmployeeId == x.EmployeeId)
//                    .Join(
//                        _context.Teams,
//                        tm => tm.TeamId,
//                        t => t.Id,
//                        (tm, t) => t.ProjectId)
//                    .Join(
//                        _context.Projects,
//                        projectId => projectId,
//                        p => p.Id,
//                        (projectId, p) => p.Project_Name)
//                    .FirstOrDefault() ?? "Not Assigned",

//                ProbationStatus =
//                    DateTime.Today >=
//                    _context.Employees
//                        .Where(e => e.Employee_Id == x.EmployeeId)
//                        .Select(e => e.JoiningDate)
//                        .FirstOrDefault()
//                        .AddMonths(6)
//                        ? "Completed"
//                        : "Not Completed",

//                x.LeaveType,
//                x.FromDate,
//                x.ToDate,
//                x.Reason,
//                x.Status,
//                x.ApprovedBy,

//                AppliedDate = x.CreatedAt,
//                ApprovedDate = x.ApprovedOn,

//                AttachmentFileName = x.AttachmentFileName,
//                AttachmentPath = x.AttachmentPath
//            })
//            .ToListAsync();

//        return new OkObjectResult(leaves);
//    }

//    public async Task<IActionResult> GetMyLeaves(ClaimsPrincipal user)
//    {
//        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

//        var employee = await _context.Employees
//            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

//        if (employee == null)
//        {
//            return new BadRequestObjectResult("Employee not found");
//        }

//        var today = DateTime.Today;

//        var designation = await _context.EmployeePersonalInfos
//            .AsNoTracking()
//            .Where(x => x.Employee_Id == employee.Employee_Id)
//            .Select(x => x.Designation)
//            .FirstOrDefaultAsync();

//        designation ??= "Not Specified";

//        var projectName = await _context.TeamMembers
//            .AsNoTracking()
//            .Where(tm => tm.EmployeeId == employee.Employee_Id)
//            .Join(
//                _context.Teams,
//                tm => tm.TeamId,
//                t => t.Id,
//                (tm, t) => t.ProjectId)
//            .Join(
//                _context.Projects,
//                projectId => projectId,
//                p => p.Id,
//                (projectId, p) => p.Project_Name)
//            .FirstOrDefaultAsync();

//        projectName ??= "Not Assigned";

//        DateTime probationEndDate =
//            employee.JoiningDate.Date.AddMonths(6);

//        string probationStatus =
//            DateTime.Today >= probationEndDate
//                ? "Completed"
//                : "Not Completed";

//        var leaves = await _context.EmployeeLeaves
//            .Where(l => l.EmployeeId == employee.Employee_Id)
//            .OrderByDescending(l =>
//                l.Status.StartsWith("Approved") &&
//                l.FromDate.Date <= today &&
//                l.ToDate.Date >= today)
//            .ThenByDescending(l => l.CreatedAt)
//            .Select(l => new
//            {
//                l.Id,
//                EmployeeId = l.EmployeeId,
//                EmployeeName = l.EmployeeName,

//                Designation = designation,
//                ProjectName = projectName,
//                ProbationStatus = probationStatus,

//                l.LeaveType,
//                l.FromDate,
//                l.ToDate,
//                l.Reason,
//                l.Status,
//                l.ApprovedBy,
//                AppliedDate = l.CreatedAt,
//                ApprovedDate = l.ApprovedOn,

//                l.AttachmentFileName,
//                l.AttachmentPath
//            })
//            .ToListAsync();

//        return new OkObjectResult(leaves);
//    }

//    //public async Task<IActionResult> GetBalance(ClaimsPrincipal user)

//    //{

//    //    // STEP 1: GET EMAIL FROM TOKEN

//    //    var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

//    //    if (string.IsNullOrEmpty(email))

//    //        return new UnauthorizedObjectResult("Invalid token");

//    //    // STEP 2: GET EMPLOYEE

//    //    var employee = await _context.Employees

//    //    .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

//    //    if (employee == null)

//    //        return new BadRequestObjectResult("Employee not found");

//    //    // STEP 3: GET LEAVE BALANCE

//    //    var balance = await _context.EmployeeLeaveBalances

//    //        .FirstOrDefaultAsync(b => b.Employee_Id == employee.Employee_Id);

//    //    if (balance == null)

//    //    {

//    //        balance = new EmployeeLeaveBalance

//    //        {

//    //            Employee_Id = employee.Employee_Id

//    //            // totals will use DB default values

//    //        };

//    //        _context.EmployeeLeaveBalances.Add(balance);

//    //        await _context.SaveChangesAsync();

//    //    }

//    //    // STEP 4: RETURN DATA

//    //    return new OkObjectResult(new

//    //    {

//    //        Earned = new

//    //        {

//    //            Total = balance.Earned_Total,

//    //            Used = balance.Earned_Used,

//    //            Remaining = balance.Earned_Total - balance.Earned_Used

//    //        },

//    //        Casual = new

//    //        {

//    //            Total = balance.Casual_Total,

//    //            Used = balance.Casual_Used,

//    //            Remaining = balance.Casual_Total - balance.Casual_Used

//    //        },

//    //        Sick = new

//    //        {

//    //            Total = balance.Sick_Total,

//    //            Used = balance.Sick_Used,

//    //            Remaining = balance.Sick_Total - balance.Sick_Used

//    //        }

//    //    });

//    //}

//    public async Task<IActionResult> GetEmployeeLeaveDetails(string employeeId, ClaimsPrincipal user)
//    {
//        var isInTenant = await CurrentUserHelper.IsEmployeeInTenantAsync(_context, user, employeeId);
//        if (!isInTenant)
//            return new NotFoundObjectResult("Employee not found");

//        var employee = await _context.Employees
//            .FirstOrDefaultAsync(x => x.Employee_Id == employeeId);

//        if (employee == null)
//            return new NotFoundObjectResult("Employee not found");

//        //var balance = await _context.EmployeeLeaveBalances
//        //    .FirstOrDefaultAsync(x => x.Employee_Id == employeeId);

//        //if (balance == null)
//        //{
//        //    balance = new EmployeeLeaveBalance
//        //    {
//        //        Employee_Id = employeeId
//        //    };

//        //    _context.EmployeeLeaveBalances.Add(balance);
//        //    await _context.SaveChangesAsync();
//        //}

//        var leaveHistory = await _context.EmployeeLeaves
//            .Where(x => x.EmployeeId == employeeId)
//            .OrderByDescending(x => x.CreatedAt)
//            .Select(x => new
//            {
//                x.Id,
//                x.LeaveType,
//                x.FromDate,
//                x.ToDate,
//                x.Reason,
//                x.Status,
//                x.ApprovedBy,
//                x.ApprovedOn,
//                x.CreatedAt,
//                x.ApprovalRemarks
//            })
//            .ToListAsync();

//        return new OkObjectResult(new
//        {
//            EmployeeId = employee.Employee_Id,
//            EmployeeName = employee.Name,
//            Department = employee.Department,
//            Email = employee.Email,

//            //LeaveBalance = new
//            //{
//            //    Earned = new
//            //    {
//            //        Total = balance.Earned_Total,
//            //        Used = balance.Earned_Used,
//            //        Remaining = balance.Earned_Total - balance.Earned_Used
//            //    },

//            //    Casual = new
//            //    {
//            //        Total = balance.Casual_Total,
//            //        Used = balance.Casual_Used,
//            //        Remaining = balance.Casual_Total - balance.Casual_Used
//            //    },

//            //    Sick = new
//            //    {
//            //        Total = balance.Sick_Total,
//            //        Used = balance.Sick_Used,
//            //        Remaining = balance.Sick_Total - balance.Sick_Used
//            //    }
//            //},

//            TotalLeavesApplied = leaveHistory.Count,

//            LeaveHistory = leaveHistory
//        });
//    }
//    public async Task<byte[]> ExportLeavesExcel(ClaimsPrincipal user)
//    {
//        var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync(user);

//        var query = _context.EmployeeLeaves.AsNoTracking();
//        if (orgId.HasValue && orgId.Value > 0)
//        {
//            query = query.Where(l => l.OrganizationId == orgId.Value);
//        }
//        else if (tenantEmployeeIds != null && tenantEmployeeIds.Any())
//        {
//            query = query.Where(l => tenantEmployeeIds.Contains(l.EmployeeId));
//        }
//        else
//        {
//            query = query.Where(l => false);
//        }

//        var leaves = await query.ToListAsync();

//        using var workbook = new XLWorkbook();
//        var worksheet = workbook.Worksheets.Add("Employee Leaves");

//        // Headers
//        worksheet.Cell(1, 1).Value = "Employee ID";
//        worksheet.Cell(1, 2).Value = "Employee Name";
//        worksheet.Cell(1, 3).Value = "Leave Type";
//        worksheet.Cell(1, 4).Value = "From Date";
//        worksheet.Cell(1, 5).Value = "To Date";
//        worksheet.Cell(1, 6).Value = "Reason";
//        worksheet.Cell(1, 7).Value = "Status";
//        worksheet.Cell(1, 8).Value = "Applied On";

//        var headerRange = worksheet.Range(1, 1, 1, 8);
//        headerRange.Style.Font.Bold = true;

//        int row = 2;

//        foreach (var leave in leaves)
//        {
//            worksheet.Cell(row, 1).Value = leave.EmployeeId;
//            worksheet.Cell(row, 2).Value = leave.EmployeeName;
//            worksheet.Cell(row, 3).Value = leave.LeaveType;
//            worksheet.Cell(row, 4).Value = leave.FromDate;
//            worksheet.Cell(row, 5).Value = leave.ToDate;
//            worksheet.Cell(row, 6).Value = leave.Reason;
//            worksheet.Cell(row, 7).Value = leave.Status;
//            worksheet.Cell(row, 8).Value = leave.CreatedAt;

//            row++;
//        }

//        using var stream = new MemoryStream();
//        workbook.SaveAs(stream);
//        return stream.ToArray();
//    }



//    public async Task<IActionResult> Delete(int id, ClaimsPrincipal user)
//    {
//        var leave = await _context.EmployeeLeaves.FindAsync(id);

//        if (leave == null)
//            return new NotFoundObjectResult("Leave not found");

//        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
//        if (orgId.HasValue && leave.OrganizationId.HasValue && leave.OrganizationId.Value != orgId.Value)
//        {
//            return new NotFoundObjectResult("Leave not found");
//        }
//        else if (adminIds != null && adminIds.Any() && !string.IsNullOrWhiteSpace(leave.EmployeeId))
//        {
//            var isMember = await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
//                .AnyAsync(e => e.Employee_Id == leave.EmployeeId);
//            if (!isMember) return new NotFoundObjectResult("Leave not found");
//        }

//        _context.EmployeeLeaves.Remove(leave);

//        await _context.SaveChangesAsync();

//        return new OkObjectResult("Leave deleted");
//    }
//    public async Task<IActionResult> CancelLeave(int id, ClaimsPrincipal user)
//    {
//        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

//        var employee = await _context.Employees
//            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

//        if (employee == null)
//            return new BadRequestObjectResult("Employee not found");

//        var leave = await _context.EmployeeLeaves
//            .FirstOrDefaultAsync(l => l.Id == id &&
//                                      l.EmployeeId == employee.Employee_Id);

//        if (leave == null)
//            return new NotFoundObjectResult("Leave not found");

//        // Already cancelled
//        if (leave.Status != null &&
//            leave.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
//        {
//            return new BadRequestObjectResult("Leave is already cancelled.");
//        }

//        // Already rejected
//        if (leave.Status != null &&
//            leave.Status.StartsWith("Rejected", StringComparison.OrdinalIgnoreCase))
//        {
//            return new BadRequestObjectResult("Rejected leave cannot be cancelled.");
//        }

//        // Already approved
//        if (leave.Status != null &&
//            leave.Status.StartsWith("Approved", StringComparison.OrdinalIgnoreCase))
//        {
//            return new BadRequestObjectResult("Approved leave cannot be cancelled.");
//        }

//        // Only pending leave can be cancelled
//        leave.Status = "Cancelled";
//        leave.ManagerStatus = "Cancelled";
//        leave.HRStatus = "Cancelled";
//        leave.ApprovedBy = null;
//        leave.ApprovedOn = null;
//        leave.PaidLeaveDays = 0;
//        leave.LOPDays = 0;

//        await _context.SaveChangesAsync();

//        return new OkObjectResult("Leave cancelled successfully.");
//    }
//    private async Task<int> CalculateWorkingDays(DateTime fromDate, DateTime toDate)
//    {
//        int days = 0;

//        for (var date = fromDate.Date; date <= toDate.Date; date = date.AddDays(1))
//        {
//            if (date.DayOfWeek == DayOfWeek.Saturday ||
//                date.DayOfWeek == DayOfWeek.Sunday)
//                continue;

//            var isHoliday = await _context.Holidays
//                .AnyAsync(h => h.Holiday_Date.Date == date.Date);

//            if (isHoliday)
//                continue;

//            days++;
//        }

//        return days;
//    }

//    private async Task<int> CalculateSandwichLeaveDays(
//    string employeeId,
//    DateTime fromDate,
//    DateTime toDate)
//    {
//        // CASE 1:
//        // Count ALL days inside the selected leave range
//        // (including weekends and holidays)

//        int leaveDays = (toDate.Date - fromDate.Date).Days + 1;

//        // CASE 2:
//        // Check previous approved leave
//        var previousLeave = await _context.EmployeeLeaves
//            .Where(x =>
//                x.EmployeeId == employeeId &&
//              x.Status.StartsWith("Approved") &&
//                x.ToDate.Date < fromDate.Date)
//            .OrderByDescending(x => x.ToDate)
//            .FirstOrDefaultAsync();

//        if (previousLeave != null)
//        {
//            var gapStart = previousLeave.ToDate.Date.AddDays(1);
//            var gapEnd = fromDate.Date.AddDays(-1);

//            if (gapStart <= gapEnd)
//            {
//                bool sandwichGap = true;

//                for (var d = gapStart; d <= gapEnd; d = d.AddDays(1))
//                {
//                    bool isWeekend =
//                        d.DayOfWeek == DayOfWeek.Saturday ||
//                        d.DayOfWeek == DayOfWeek.Sunday;

//                    bool isHoliday = await _context.Holidays
//                        .AnyAsync(h => h.Holiday_Date.Date == d.Date);

//                    if (!isWeekend && !isHoliday)
//                    {
//                        sandwichGap = false;
//                        break;
//                    }
//                }

//                if (sandwichGap)
//                {
//                    leaveDays += (gapEnd - gapStart).Days + 1;
//                }
//            }
//        }

//        // CASE 3:
//        // Check next approved leave
//        var nextLeave = await _context.EmployeeLeaves
//            .Where(x =>
//                x.EmployeeId == employeeId &&
//               x.Status.StartsWith("Approved") &&
//                x.FromDate.Date > toDate.Date)
//            .OrderBy(x => x.FromDate)
//            .FirstOrDefaultAsync();

//        if (nextLeave != null)
//        {
//            var gapStart = toDate.Date.AddDays(1);
//            var gapEnd = nextLeave.FromDate.Date.AddDays(-1);

//            if (gapStart <= gapEnd)
//            {
//                bool sandwichGap = true;

//                for (var d = gapStart; d <= gapEnd; d = d.AddDays(1))
//                {
//                    bool isWeekend =
//                        d.DayOfWeek == DayOfWeek.Saturday ||
//                        d.DayOfWeek == DayOfWeek.Sunday;

//                    bool isHoliday = await _context.Holidays
//                        .AnyAsync(h => h.Holiday_Date.Date == d.Date);

//                    if (!isWeekend && !isHoliday)
//                    {
//                        sandwichGap = false;
//                        break;
//                    }
//                }

//                if (sandwichGap)
//                {
//                    leaveDays += (gapEnd - gapStart).Days + 1;
//                }
//            }
//        }

//        return leaveDays;
//    }
//    //private async Task RecalculateLeaveBalance(string employeeId)
//    //{
//    //    var balance = await _context.EmployeeLeaveBalances
//    //        .FirstOrDefaultAsync(x => x.Employee_Id == employeeId);

//    //    if (balance == null)
//    //        return;

//    //    balance.Casual_Used = 0;
//    //    balance.Sick_Used = 0;
//    //    balance.Earned_Used = 0;

//    //    var approvedLeaves = await _context.EmployeeLeaves
//    //        .Where(x =>
//    //            x.EmployeeId == employeeId &&
//    //            x.Status.StartsWith("Approved"))
//    //        .ToListAsync();

//    //    foreach (var leave in approvedLeaves)
//    //    {
//    //        int days = await CalculateSandwichLeaveDays(
//    //            employeeId,
//    //            leave.FromDate,
//    //            leave.ToDate);

//    //        switch (leave.LeaveType?.Trim().ToLower())
//    //        {
//    //            case "casual":
//    //                balance.Casual_Used += days;
//    //                break;

//    //            case "sick":
//    //                balance.Sick_Used += days;
//    //                break;

//    //            case "earned":
//    //            case "earned leave":
//    //                balance.Earned_Used += days;
//    //                break;
//    //        }
//    //    }

//    //    await _context.SaveChangesAsync();
//    //}
//    public async Task<IActionResult> ApplyWFH(
//      WorkFromHomeDto dto,
//      ClaimsPrincipal user)
//    {
//        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

//        var employee = await _context.Employees
//            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

//        if (employee == null)
//        {
//            return new BadRequestObjectResult(new
//            {
//                message = "Employee not found"
//            });

//        }
//        var personalInfo = await _context.EmployeePersonalInfos
//    .AsNoTracking()
//    .FirstOrDefaultAsync(x =>
//        x.Employee_Id == employee.Employee_Id);

//        var designation = personalInfo?.Designation ?? "Not Specified";

//        // Get project name
//        var projectName = await _context.TeamMembers
//            .AsNoTracking()
//            .Where(tm => tm.EmployeeId == employee.Employee_Id)
//            .Join(
//                _context.Teams,
//                tm => tm.TeamId,
//                t => t.Id,
//                (tm, t) => t.ProjectId)
//            .Join(
//                _context.Projects,
//                projectId => projectId,
//                p => p.Id,
//                (projectId, p) => p.Project_Name)
//            .FirstOrDefaultAsync();

//        projectName ??= "Not Assigned";

//        // Get probation status
//        DateTime joiningDate = employee.JoiningDate.Date;
//        DateTime probationEndDate = joiningDate.AddMonths(6);

//        bool probationCompleted =
//            DateTime.Today >= probationEndDate;

//        string probationStatus =
//            probationCompleted
//                ? "Completed"
//                : "Not Completed";
//        // Attachment validation
//        if (dto.Attachment != null)
//        {
//            var allowedExtensions = new[]
//            {
//        ".pdf",
//        ".jpg",
//        ".jpeg",
//        ".png",
//        ".webp"
//    };

//            var extension =
//                Path.GetExtension(dto.Attachment.FileName)
//                    .ToLowerInvariant();

//            if (!allowedExtensions.Contains(extension))
//            {
//                return new BadRequestObjectResult(new
//                {
//                    message = "Only PDF and image files are allowed."
//                });
//            }

//            // Maximum file size = 5 MB
//            if (dto.Attachment.Length > 5 * 1024 * 1024)
//            {
//                return new BadRequestObjectResult(new
//                {
//                    message = "Attachment size cannot exceed 5 MB."
//                });
//            }
//        }
//        string? attachmentFileName = null;
//        string? attachmentPath = null;
//        string? attachmentPhysicalPath = null;

//        if (dto.Attachment != null && dto.Attachment.Length > 0)
//        {
//            var uploadFolder = Path.Combine(
//                Directory.GetCurrentDirectory(),
//                "wwwroot",
//                "uploads",
//                "leave-attachments"
//            );

//            if (!Directory.Exists(uploadFolder))
//                Directory.CreateDirectory(uploadFolder);

//            var extension =
//                Path.GetExtension(dto.Attachment.FileName)
//                    .ToLowerInvariant();

//            var uniqueFileName =
//                $"{Guid.NewGuid()}{extension}";

//            var physicalPath =
//                Path.Combine(uploadFolder, uniqueFileName);

//            using (var stream = new FileStream(
//                physicalPath,
//                FileMode.Create))
//            {
//                await dto.Attachment.CopyToAsync(stream);
//            }

//            attachmentFileName =
//                Path.GetFileName(dto.Attachment.FileName);

//            attachmentPath =
//                $"/uploads/leave-attachments/{uniqueFileName}";
//            attachmentPhysicalPath = physicalPath;
//        }

//        var fromDate = dto.FromDate.Date;
//        var toDate = dto.ToDate.Date;
//        var formattedReason = (dto.Reason ?? string.Empty)
//    .Replace("\r\n", "<br/>")
//    .Replace("\n", "<br/>");
//        var returnReason = $@"Dear Sir/Madam,

//I hope you are doing well.

//{dto.Reason}

//I kindly request you to consider and approve my Work From Home application.

//Thank you for your time and consideration.

//Regards,
//{employee.Name}
//Employee ID: {employee.Employee_Id}";

//        if (fromDate > toDate)
//        {
//            return new BadRequestObjectResult(new
//            {
//                message = "From Date cannot be greater than To Date."
//            });
//        }

//        if (fromDate < DateTime.Today)
//        {
//            return new BadRequestObjectResult(new
//            {
//                message = "Cannot apply Work From Home for past dates."
//            });
//        }

//        var alreadyApplied = await _context.WorkFromHomeRequests
//            .AsNoTracking()
//            .AnyAsync(x =>
//                x.EmployeeId == employee.Employee_Id &&
//                x.Status != "Rejected" &&
//                x.Status != "Cancelled" &&
//                fromDate <= x.ToDate.Date &&
//                toDate >= x.FromDate.Date);

//        if (alreadyApplied)
//        {
//            return new BadRequestObjectResult(new
//            {
//                message = "You have already applied Work From Home for these dates."
//            });
//        }

//        var approvalToken = Guid.NewGuid().ToString();

//        var wfh = new WorkFromHomeRequest
//        {
//            OrganizationId = employee.OrganizationId ?? CurrentUserHelper.GetOrganizationId(user),
//            EmployeeId = employee.Employee_Id,
//            EmployeeName = employee.Name,
//            LeaveType = dto.LeaveType,
//            FromDate = fromDate,
//            ToDate = toDate,
//            Reason = returnReason,

//            AttachmentFileName = attachmentFileName,
//            AttachmentPath = attachmentPath,
//            Status = "Pending",
//            ManagerStatus = "Pending",
//            HRStatus = "Pending",
//            ApprovalToken = approvalToken,
//            AppliedOn = DateTime.UtcNow
//        };

//        await _context.WorkFromHomeRequests.AddAsync(wfh);
//        await _context.SaveChangesAsync();

//        //==========================================================
//        // Dynamic Leave Settings
//        //==========================================================

//        var (tenantOrgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
//        var targetOrgId = employee.OrganizationId ?? tenantOrgId;
//        var leaveSettings = GetLeaveSettings(targetOrgId);

//        var internalEmails = await GetEligibleConfiguredRoleEmailsAsync(leaveSettings, targetOrgId, adminIds);

//        var externalEmails = leaveSettings.ExternalEmails?
//            .Split(';', StringSplitOptions.RemoveEmptyEntries)
//            .Select(x => x.Trim())
//            .Where(IsValidEmail)
//            .Distinct(StringComparer.OrdinalIgnoreCase)
//            .ToList()
//            ?? new List<string>();

//        string baseUrl = "https://peoplehrsync.com";

//        var notification = GetNotificationSettings(targetOrgId);

//        if (!notification.EnableEmailNotifications ||
//            !notification.EnableWFHEmails)
//        {
//            _context.AdminNotifications.Add(new AdminNotification
//            {
//                Title = "WFH Request",
//                Message = $"{employee.Name} applied for Work From Home",
//                UserRole = "Manager",
//                IsRead = false,
//                CreatedAt = DateTime.UtcNow,
//                OrganizationId = employee.OrganizationId
//            });

//            await _context.SaveChangesAsync();

//            return new OkObjectResult(new
//            {
//                message = "Work From Home applied successfully.",
//                employeeName = employee.Name,
//                employeeId = employee.Employee_Id,
//                designation = designation,
//                projectName = projectName,
//                probationStatus = probationStatus,
//                leaveType = dto.LeaveType,
//                fromDate = fromDate,
//                toDate = toDate,
//                reason = returnReason
//            });
//        }
//        //==========================================================
//        // Internal Mail
//        //==========================================================

//        foreach (var recipientEmail in internalEmails)
//        {
//            try
//            {
//                await _emailService.SendEmailWithAttachment(
//      recipientEmail,
//      $"WFH Approval Request - {employee.Name} ({employee.Employee_Id}) - #{wfh.Id}",
//      $@"
//<html>
//<body style='font-family:Calibri,Arial,sans-serif;font-size:14px;color:#333;'>

//<p>Dear Sir/Madam,</p>

//<p>
//I hope you are doing well.
//</p>

//<p>
//This is to inform you that <b>{employee.Name}</b>
//(Employee ID: <b>{employee.Employee_Id}</b>) has submitted a
//Work From Home application for the period from
//<b>{fromDate:dd-MMM-yyyy}</b>
//to
//<b>{toDate:dd-MMM-yyyy}</b>.
//</p>

//<p>
//<b>Reason for Work From Home:</b>
//</p>

//<div style='margin-left:20px;'>
//{formattedReason}
//</div>

//<p>
//I kindly request you to review the Work From Home application
//and consider the request for approval.
//</p>

//<p>
//Thank you for your time and consideration.
//</p>

//<p>
//Regards,<br/>
//<b>{employee.Name}</b><br/>
//Employee ID: {employee.Employee_Id}
//</p>

//<hr/>

//<h3>Work From Home Application Details</h3>

//<table border='1'
//       cellpadding='8'
//       cellspacing='0'
//       style='border-collapse:collapse;width:100%;'>

//<tr>
//    <td><b>Employee Name</b></td>
//    <td>{employee.Name}</td>
//</tr>

//<tr>
//    <td><b>Employee ID</b></td>
//    <td>{employee.Employee_Id}</td>
//</tr>

//<tr>
//    <td><b>WFH Type</b></td>
//    <td>{dto.LeaveType}</td>
//</tr>

//<tr>
//    <td><b>From Date</b></td>
//    <td>{fromDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//    <td><b>To Date</b></td>
//    <td>{toDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//    <td><b>Applied On</b></td>
//    <td>{wfh.AppliedOn?.ToLocalTime():dd-MMM-yyyy hh:mm:ss tt}</td>
//</tr>

//</table>

//<br/>

//<p>
//Please log in to the EMS application using the link below:
//</p>

//<p>
//<a href='https://hrms.pirnav.com/login' target='_blank'>
//EMS Login Portal
//</a>
//</p>

//<p>
//After logging in, navigate to:
//<br/>
//<b>Work From Home → Pending Requests</b>
//</p>

//<p>
//Please review the application and take the necessary action.
//</p>

//<p>
//Thank you for your time and consideration.
//</p>

//<p>
//Regards,<br/>
//<b>PIRNAV EMS</b><br/>
//Employee Management System<br/>
//Pirnav Software Solutions Pvt. Ltd.
//</p>

//</body>
//</html>",
//      attachmentPhysicalPath ?? string.Empty
//  );
//            }
//            catch (Exception ex)
//            {
//                Console.WriteLine($"Failed to send WFH notification email to {recipientEmail}: {ex.Message}");
//            }
//        }
//                //==========================================================
//                // External Mail
//                //==========================================================

//                foreach (var externalEmail in externalEmails)
//                {
//                    // ============================================================
//                    // APPROVE AS WFH
//                    // ============================================================

//                    var approveAsWFHLink =
//                        $"{baseUrl}/api/WorkFromHome/mail-action?requestId={wfh.Id}&action=ApproveAsWFH&token={approvalToken}&approverEmail={externalEmail}";

//                    var approveAsLeaveLink =
//                        $"{baseUrl}/api/WorkFromHome/mail-action?requestId={wfh.Id}&action=ApproveAsLeave&token={approvalToken}&approverEmail={externalEmail}";

//                    var rejectLink =
//                        $"{baseUrl}/api/WorkFromHome/mail-action?requestId={wfh.Id}&action=Reject&token={approvalToken}&approverEmail={externalEmail}";

//            try
//            {
//            await _emailService.SendEmailWithAttachment(

//externalEmail,

//$"WFH Approval Required - {employee.Name} - Request #{wfh.Id}",

//$@"
//<html>
//<body style='font-family:Calibri,Arial,sans-serif;font-size:14px;color:#333;'>

//<p>Dear Sir/Madam,</p>

//<p>
//I hope you are doing well.
//</p>

//<p>
//This is to inform you that <b>{employee.Name}</b>
//(Employee ID: <b>{employee.Employee_Id}</b>) has submitted a
//Work From Home application for the period from
//<b>{fromDate:dd-MMM-yyyy}</b>
//to
//<b>{toDate:dd-MMM-yyyy}</b>.
//</p>

//<p>
//<b>Reason for Work From Home:</b>
//</p>

//<div style='margin-left:20px;'>
//{formattedReason}
//</div>

//<p>
//I kindly request you to review the Work From Home application
//and consider the request for approval.
//</p>

//<p>
//Thank you for your time and consideration.
//</p>

//<p>
//Regards,<br/>
//<b>{employee.Name}</b><br/>
//Employee ID: {employee.Employee_Id}
//</p>

//<hr/>

//<h3>Work From Home Application Details</h3>

//<table border='1'
//       cellpadding='8'
//       cellspacing='0'
//       style='border-collapse:collapse;width:100%;'>

//<tr>
//    <td><b>Employee Name</b></td>
//    <td>{employee.Name}</td>
//</tr>

//<tr>
//    <td><b>Employee ID</b></td>
//    <td>{employee.Employee_Id}</td>
//</tr>

//<tr>
//    <td><b>WFH Type</b></td>
//    <td>{dto.LeaveType}</td>
//</tr>

//<tr>
//    <td><b>From Date</b></td>
//    <td>{fromDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//    <td><b>To Date</b></td>
//    <td>{toDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//    <td><b>Applied On</b></td>
//    <td>{wfh.AppliedOn?.ToLocalTime():dd-MMM-yyyy hh:mm:ss tt}</td>
//</tr>

//</table>

//<br/>

//<p>
//Please review the Work From Home application and select the appropriate action below:
//</p>

//<br/>

//<a href='{approveAsWFHLink}'
//style='background-color:green;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;margin-right:10px;display:inline-block;'>
//Approve as WFH
//</a>

//<a href='{approveAsLeaveLink}'
//style='background-color:#007bff;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;margin-right:10px;display:inline-block;'>
//Approve as Leave
//</a>

//<a href='{rejectLink}'
//style='background-color:red;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;display:inline-block;'>
//Reject
//</a>

//<br/>
//<br/>

//<p>
//After selecting the appropriate option, the Work From Home application
//will be updated accordingly in the EMS application.
//</p>

//<p>
//Thank you for your time and consideration.
//</p>

//<p>
//Regards,<br/>
//<b>PIRNAV EMS</b><br/>
//Employee Management System<br/>
//Pirnav Software Solutions Pvt. Ltd.
//</p>

//</body>
//</html>",

//attachmentPhysicalPath ?? string.Empty
//);
//            }
//            catch (Exception ex)
//            {
//                Console.WriteLine($"Failed to send external WFH notification email to {externalEmail}: {ex.Message}");
//            }
//        }

//                // ==========================================================
//                // Admin Notification
//                // ==========================================================

//                _context.AdminNotifications.Add(new AdminNotification
//                {
//                    Title = "WFH Request",

//                    Message = $"{employee.Name} applied for Work From Home",

//                    UserRole = "Manager",

//                    IsRead = false,

//                    CreatedAt = DateTime.UtcNow,

//                    OrganizationId = employee.OrganizationId
//                });

//                await _context.SaveChangesAsync();

//                return new OkObjectResult(new
//                {
//                    message = "Work From Home applied successfully."
//                });
//            }

//    public async Task<IActionResult> GetAllWFH(ClaimsPrincipal user)
//    {
//        try
//        {
//            var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync(user);

//            var query = _context.WorkFromHomeRequests.AsQueryable();
//            if (orgId.HasValue && orgId.Value > 0)
//            {
//                query = query.Where(x => x.OrganizationId == orgId.Value);
//            }
//            else if (tenantEmployeeIds != null && tenantEmployeeIds.Any())
//            {
//                query = query.Where(x => tenantEmployeeIds.Contains(x.EmployeeId));
//            }
//            else
//            {
//                return new OkObjectResult(new List<object>());
//            }

//            var requests = await query
//                .Where(x =>
//                    (x.ApprovedType == null ||
//                     x.ApprovedType != "Leave")
//                    &&
//                    !_context.EmployeeLeaves.Any(l =>
//                        l.EmployeeId == x.EmployeeId &&
//                        l.Status != "Rejected" &&
//                        l.Status != "Cancelled" &&
//                        x.FromDate.Date <= l.ToDate.Date &&
//                        x.ToDate.Date >= l.FromDate.Date))
//                .OrderByDescending(x => x.AppliedOn)
//                .Select(x => new
//                {
//                    Id = x.Id,
//                    EmployeeId = x.EmployeeId,
//                    EmployeeName = x.EmployeeName,

//                    Designation = _context.EmployeePersonalInfos
//                        .Where(pi => pi.Employee_Id == x.EmployeeId)
//                        .Select(pi => pi.Designation)
//                        .FirstOrDefault() ?? "Not Specified",

//                    ProjectName = _context.TeamMembers
//                        .Where(tm => tm.EmployeeId == x.EmployeeId)
//                        .Join(
//                            _context.Teams,
//                            tm => tm.TeamId,
//                            t => t.Id,
//                            (tm, t) => t.ProjectId)
//                        .Join(
//                            _context.Projects,
//                            projectId => projectId,
//                            p => p.Id,
//                            (projectId, p) => p.Project_Name)
//                        .FirstOrDefault() ?? "Not Assigned",

//                    ProbationStatus =
//                        DateTime.Today >=
//                        _context.Employees
//                            .Where(e => e.Employee_Id == x.EmployeeId)
//                            .Select(e => e.JoiningDate)
//                            .FirstOrDefault()
//                            .AddMonths(6)
//                            ? "Completed"
//                            : "Not Completed",

//                    LeaveType = x.LeaveType,
//                    FromDate = x.FromDate,
//                    ToDate = x.ToDate,
//                    Reason = x.Reason,
//                    Status = x.Status,
//                    ApprovedBy = x.ApprovedBy,
//                    AppliedDate = x.AppliedOn,
//                    ApprovedDate = x.ApprovedOn,
//                    AttachmentFileName = x.AttachmentFileName,
//                    AttachmentPath = x.AttachmentPath
//                })
//                .ToListAsync();

//            return new OkObjectResult(requests);
//        }
//        catch (Exception ex)
//        {
//            return new BadRequestObjectResult(new { message = ex.Message });
//        }
//    }

//    public async Task<IActionResult> GetMyWFH(ClaimsPrincipal user)
//    {
//        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

//        var employee = await _context.Employees
//            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

//        if (employee == null)
//            return new BadRequestObjectResult("Employee not found");

//        var designation = await _context.EmployeePersonalInfos
//            .AsNoTracking()
//            .Where(x => x.Employee_Id == employee.Employee_Id)
//            .Select(x => x.Designation)
//            .FirstOrDefaultAsync();

//        designation ??= "Not Specified";

//        var projectName = await _context.TeamMembers
//            .AsNoTracking()
//            .Where(tm => tm.EmployeeId == employee.Employee_Id)
//            .Join(
//                _context.Teams,
//                tm => tm.TeamId,
//                t => t.Id,
//                (tm, t) => t.ProjectId)
//            .Join(
//                _context.Projects,
//                projectId => projectId,
//                p => p.Id,
//                (projectId, p) => p.Project_Name)
//            .FirstOrDefaultAsync();

//        projectName ??= "Not Assigned";

//        DateTime probationEndDate =
//            employee.JoiningDate.Date.AddMonths(6);

//        string probationStatus =
//            DateTime.Today >= probationEndDate
//                ? "Completed"
//                : "Not Completed";

//        var requests = await _context.WorkFromHomeRequests
//     .Where(x =>
//         x.EmployeeId == employee.Employee_Id &&
//         (x.ApprovedType == null || x.ApprovedType != "Leave") &&
//         !_context.EmployeeLeaves.Any(l =>
//             l.EmployeeId == employee.Employee_Id &&
//             l.Status != "Rejected" &&
//             l.Status != "Cancelled" &&
//             x.FromDate.Date <= l.ToDate.Date &&
//             x.ToDate.Date >= l.FromDate.Date))
//                     .OrderByDescending(x => x.AppliedOn)
//            .Select(x => new
//            {
//                x.Id,

//                EmployeeId = x.EmployeeId,
//                EmployeeName = x.EmployeeName,

//                Designation = designation,
//                ProjectName = projectName,
//                ProbationStatus = probationStatus,

//                LeaveType = x.LeaveType,

//                FromDate = x.FromDate,
//                ToDate = x.ToDate,

//                Reason = x.Reason,

//                x.AttachmentFileName,
//                x.AttachmentPath,

//                x.Status,
//                x.ApprovedBy,
//                x.ApprovedOn,
//                x.AppliedOn,
//                x.ApprovalRemarks
//            })
//            .ToListAsync();

//        return new OkObjectResult(requests);
//    }
//    public async Task<IActionResult> UpdateWFHStatus(
//     int id,
//     string status,
//     string? approvalRemark,
//     ClaimsPrincipal user)
//    {
//        var request = await _context.WorkFromHomeRequests
//            .FirstOrDefaultAsync(x => x.Id == id);

//        if (request == null)
//            return new NotFoundObjectResult("WFH request not found");

//        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
//        if (orgId.HasValue && request.OrganizationId.HasValue && request.OrganizationId.Value != orgId.Value)
//        {
//            return new NotFoundObjectResult("WFH request not found");
//        }
//        else if (adminIds != null && adminIds.Any() && !string.IsNullOrWhiteSpace(request.EmployeeId))
//        {
//            var isMember = await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
//                .AnyAsync(e => e.Employee_Id == request.EmployeeId);
//            if (!isMember) return new NotFoundObjectResult("WFH request not found");
//        }


//        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

//        string approverName = "";

//        // Check Employees
//        var loggedInEmployee = await _context.Employees
//            .FirstOrDefaultAsync(x => x.Email.ToLower() == email);

//        if (loggedInEmployee != null)
//        {
//            approverName = loggedInEmployee.Name;
//        }
//        else
//        {
//            // Check Admins
//            var admin = await _context.Admins
//                .FirstOrDefaultAsync(x => x.Email.ToLower() == email);

//            if (admin == null)
//                return new UnauthorizedObjectResult("User not found");

//            // show only before @
//            approverName = admin.Email.Split('@')[0];
//        }

//        // Employee names -> first name only
//        if (!approverName.Contains("@"))
//        {
//            approverName = approverName
//                .Trim()
//                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
//                .FirstOrDefault() ?? approverName;
//        }

//        var employee = await _context.Employees
//            .FirstOrDefaultAsync(x => x.Employee_Id == request.EmployeeId);

//        var targetOrgId = request.OrganizationId ?? employee?.OrganizationId ?? orgId;
//        var leaveSettings = GetLeaveSettings(targetOrgId);

//        var emailList = leaveSettings.ExternalEmails?
//            .Split(';', StringSplitOptions.RemoveEmptyEntries)
//            .Select(x => x.Trim())
//            .Where(IsValidEmail)
//            .Distinct(StringComparer.OrdinalIgnoreCase)
//            .ToList()
//            ?? new List<string>();

//        var roleEmails = await GetEligibleConfiguredRoleEmailsAsync(leaveSettings, targetOrgId, adminIds);

//        emailList.AddRange(roleEmails);

//        if (employee != null && IsValidEmail(employee.Email))
//        {
//            emailList.Add(employee.Email!.Trim());
//        }

//        emailList = emailList
//            .Distinct(StringComparer.OrdinalIgnoreCase)
//            .ToList();
//        if (request.Status != null &&
//    request.Status.StartsWith("Approved", StringComparison.OrdinalIgnoreCase))
//        {
//            return new BadRequestObjectResult("Already approved");
//        }
//        if (status.Equals("ApproveAsWFH", StringComparison.OrdinalIgnoreCase))
//        {
//            // Same type as requested: WFH
//            request.Status = $"Approved By {approverName}";

//            request.LeaveType = "WFH";
//            request.ApprovedType = "WFH";

//            request.ApprovedBy = approverName;
//            request.ApprovedOn = DateTime.UtcNow;

//            await UpdateAttendanceForApprovedWFHRequest(request);

//            _context.UserNotifications.Add(new UserNotification
//            {
//                Employee_Id = request.EmployeeId,
//                Title = "WFH Approved",
//                Message = $"Your Work From Home request has been approved as WFH by {approverName}.",
//                IsRead = false,
//                CreatedAt = DateTime.UtcNow
//            });


//            await _context.SaveChangesAsync();

//            string body = $@"
//<h3>Work From Home Request Approved</h3>

//<p>Dear Team,</p>

//<p>The following Work From Home request has been approved.</p>

//<table border='1' cellpadding='8' cellspacing='0'
//style='border-collapse:collapse;'>

//<tr>
//<td><b>Employee Name</b></td>
//<td>{request.EmployeeName}</td>
//</tr>

//<tr>
//<td><b>Employee ID</b></td>
//<td>{request.EmployeeId}</td>
//</tr>

//<tr>
//<td><b>WFH Type</b></td>
//<td>{request.LeaveType}</td>
//</tr>

//<tr>
//<td><b>From Date</b></td>
//<td>{request.FromDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>To Date</b></td>
//<td>{request.ToDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>Reason</b></td>
//<td>{request.Reason}</td>
//</tr>

//<tr>
//<td><b>Approved By</b></td>
//<td>{approverName}</td>
//</tr>

//<tr>
//<td><b>Approved On</b></td>
//<td>{DateTime.Now:dd-MMM-yyyy hh:mm tt}</td>
//</tr>

//</table>

//<br/>

//<p>Regards,<br/>EMS Team</p>";

//            var notification = GetNotificationSettings(targetOrgId);

//            if (notification.EnableEmailNotifications &&
//                notification.EnableWFHEmails)
//            {

//                foreach (var mail in emailList)
//                {
//                    try
//                    {
//                        await _emailService.SendEmailAsync(
//                            mail,
//                            "Work From Home Approved",
//                            body);
//                    }
//                    catch (Exception ex)
//                    {
//                        Console.WriteLine($"Email failed for {mail}: {ex.Message}");
//                    }
//                }
//            }

//            await _context.SaveChangesAsync();

//            return new OkObjectResult(
//                $"Work From Home approved by {approverName}");
//        }
//        else if (status.Equals("ApproveAsLeave",
//      StringComparison.OrdinalIgnoreCase))
//        {
//            // Approve WFH request as Leave

//            if (employee == null)
//            {
//                return new BadRequestObjectResult(
//                    "Employee not found.");
//            }

//            var existingLeave = await _context.EmployeeLeaves
//                .FirstOrDefaultAsync(x =>
//                    x.EmployeeId == request.EmployeeId &&
//                    x.FromDate.Date == request.FromDate.Date &&
//                    x.ToDate.Date == request.ToDate.Date &&
//                    x.Status != "Rejected" &&
//                    x.Status != "Cancelled");

//            if (existingLeave != null)
//            {
//                return new BadRequestObjectResult(
//                    "Leave already exists for these dates.");
//            }

//            var leave = new EmployeeLeave
//            {
//                OrganizationId = request.OrganizationId ?? orgId,
//                EmployeeId = request.EmployeeId,
//                EmployeeName = request.EmployeeName,

//                LeaveType = "Leave",

//                FromDate = request.FromDate,
//                ToDate = request.ToDate,

//                Reason = request.Reason,

//                Status = "Approved",
//                ManagerStatus = "Approved",
//                HRStatus = "Approved",

//                ApprovedBy = approverName,
//                ApprovedOn = DateTime.UtcNow,

//                AppliedDate = DateOnly.FromDateTime(
//    request.AppliedOn ?? DateTime.UtcNow),

//                ApprovalToken = request.ApprovalToken,

//                CreatedAt = DateTime.UtcNow,

//                PaidLeaveDays = 0,
//                LOPDays = 0
//            };

//            var result =
//                await _leaveBalanceService.ApproveLeaveAsync(leave);

//            leave.PaidLeaveDays = result.PaidLeaves;
//            leave.LOPDays = result.LopDays;

//            await _context.EmployeeLeaves.AddAsync(leave);

//            request.Status =
//                $"Approved As Leave By {approverName}";

//            request.ApprovedBy = approverName;
//            request.ApprovedOn = DateTime.UtcNow;

//            await UpdateAttendanceForApprovedLeave(
//                leave,
//                result.PaidLeaves,
//                result.LopDays);

//            _context.UserNotifications.Add(new UserNotification
//            {
//                Employee_Id = request.EmployeeId,

//                Title = "WFH Request Approved As Leave",

//                Message =
//                    $"Your Work From Home request has been approved as Leave by {approverName}.",

//                IsRead = false,

//                CreatedAt = DateTime.UtcNow
//            });

//            await _context.SaveChangesAsync();

//            return new OkObjectResult(
//                $"WFH request approved as Leave by {approverName}");
//        }
//        else
//        {
//            if (string.IsNullOrWhiteSpace(approvalRemark))
//            {
//                return new BadRequestObjectResult(new
//                {
//                    message = "Please provide a reason for rejecting the Work From Home request."
//                });
//            }

//            // Save approver's rejection reason
//            request.ApprovalRemarks = approvalRemark.Trim();

//            request.Status = $"Rejected By {approverName}";

//            request.ApprovedBy = approverName;
//            request.ApprovedOn = DateTime.UtcNow;

//            _context.UserNotifications.Add(new UserNotification
//            {
//                Employee_Id = request.EmployeeId,
//                Title = "WFH Rejected",
//                Message =
//                    $"Your Work From Home request has been rejected by {approverName}. " +
//                    $"Reason: {request.ApprovalRemarks}",
//                IsRead = false,
//                CreatedAt = DateTime.UtcNow
//            });

//            await _context.SaveChangesAsync();

//            string body = $@"
//<h3>Work From Home Request Rejected</h3>

//<p>Dear Team,</p>

//<p>The following Work From Home request has been rejected.</p>

//<table border='1' cellpadding='8' cellspacing='0'
//       style='border-collapse:collapse;'>

//<tr>
//<td><b>Employee Name</b></td>
//<td>{request.EmployeeName}</td>
//</tr>

//<tr>
//<td><b>Employee ID</b></td>
//<td>{request.EmployeeId}</td>
//</tr>

//<tr>
//<td><b>WFH Type</b></td>
//<td>{request.LeaveType}</td>
//</tr>

//<tr>
//<td><b>From Date</b></td>
//<td>{request.FromDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>To Date</b></td>
//<td>{request.ToDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>Reason</b></td>
//<td>{request.Reason}</td>
//</tr>

//<tr>
//<td><b>Approval Remark</b></td>
//<td>{request.ApprovalRemarks}</td>
//</tr>

//<tr>
//<td><b>Rejected By</b></td>
//<td>{approverName}</td>
//</tr>

//<tr>
//<td><b>Rejected On</b></td>
//<td>{DateTime.Now:dd-MMM-yyyy hh:mm tt}</td>
//</tr>

//</table>

//<br/>

//<p>Regards,<br/>EMS Team</p>";

//            var notification = GetNotificationSettings(targetOrgId);

//            if (notification.EnableEmailNotifications &&
//                notification.EnableWFHEmails)
//            {
//                foreach (var mail in emailList)
//                {
//                    try
//                    {
//                        await _emailService.SendEmailAsync(
//                            mail,
//                            "Work From Home Rejected",
//                            body);
//                    }
//                    catch (Exception ex)
//                    {
//                        Console.WriteLine(
//                            $"Email failed for {mail}: {ex.Message}");
//                    }
//                }
//            }

//            await _context.SaveChangesAsync();

//            return new OkObjectResult(
//                $"Work From Home rejected by {approverName}");
//        }
//    }
//    public async Task<IActionResult> CancelWFH(

//    int id,

//    ClaimsPrincipal user)

//    {

//        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

//        var employee = await _context.Employees

//            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

//        if (employee == null)

//            return new BadRequestObjectResult("Employee not found");

//        var request = await _context.WorkFromHomeRequests

//            .FirstOrDefaultAsync(x =>

//                x.Id == id &&

//                x.EmployeeId == employee.Employee_Id);

//        if (request == null)

//            return new NotFoundObjectResult("WFH request not found");

//        if (request.Status != "Pending")

//            return new BadRequestObjectResult(

//                "Only pending WFH can be cancelled");

//        request.Status = "Cancelled";

//        await _context.SaveChangesAsync();

//        return new OkObjectResult("WFH cancelled successfully");

//    }

//    private async Task UpdateAttendanceForApprovedWFHRequest(
//    WorkFromHomeRequest request)
//    {
//        for (var date = request.FromDate.Date;
//             date <= request.ToDate.Date;
//             date = date.AddDays(1))
//        {
//            // Skip Saturday and Sunday
//            if (date.DayOfWeek == DayOfWeek.Saturday ||
//                date.DayOfWeek == DayOfWeek.Sunday)
//            {
//                continue;
//            }

//            var attendance = await _context.Attendance
//                .FirstOrDefaultAsync(a =>
//                    a.Employee_Id == request.EmployeeId &&
//                    a.Attendance_Date.Date == date);

//            if (attendance == null)
//            {
//                attendance = new Attendance
//                {
//                    Employee_Id = request.EmployeeId,
//                    Attendance_Date = date,
//                    Status = "WFH",
//                    WorkingMinutes = 0,
//                    TotalBreakMinutes = 0
//                };

//                _context.Attendance.Add(attendance);
//            }
//            else
//            {
//                attendance.Status = "WFH";
//            }
//        }
//    }

//    public async Task<IActionResult> MailAction(
//      int leaveId,
//      string action,
//      string token,
//      string approverEmail)
//    {
//        var leave = await _context.EmployeeLeaves
//            .FirstOrDefaultAsync(x => x.Id == leaveId);

//        if (leave == null)
//            return new NotFoundObjectResult("Leave not found");

//        // ============================================================
//        // TOKEN VALIDATION
//        // ============================================================

//        if (string.IsNullOrWhiteSpace(token) ||
//            leave.ApprovalToken != token)
//        {
//            return new UnauthorizedObjectResult(
//                "Invalid or expired approval token.");
//        }

//        // ============================================================
//        // ALREADY PROCESSED
//        // ============================================================

//        if (!string.Equals(
//            leave.Status,
//            "Pending",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            return new BadRequestObjectResult(
//                "Leave already processed");
//        }

//        // ============================================================
//        // VALIDATE ACTION
//        // ============================================================

//        if (!action.Equals(
//                "ApproveAsLeave",
//                StringComparison.OrdinalIgnoreCase)
//            &&
//            !action.Equals(
//                "ApproveAsWFH",
//                StringComparison.OrdinalIgnoreCase)
//            &&
//            !action.Equals(
//                "Reject",
//                StringComparison.OrdinalIgnoreCase))
//        {
//            return new BadRequestObjectResult(
//                "Invalid action. Use ApproveAsLeave, ApproveAsWFH or Reject.");
//        }

//        // ============================================================
//        // APPROVE AS LEAVE
//        // ============================================================

//        if (action.Equals(
//            "ApproveAsLeave",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            leave.Status = $"Approved As Leave By {approverEmail}";
//            // Keep this only if ApprovedType exists in your model
//            leave.ApprovedType = "Leave";

//            var result =
//                await _leaveBalanceService
//                    .ApproveLeaveAsync(leave);

//            leave.PaidLeaveDays =
//                result.PaidLeaves;

//            leave.LOPDays =
//                result.LopDays;
//        }

//        // ============================================================
//        // APPROVE AS WFH
//        // ============================================================

//        else if (action.Equals(
//            "ApproveAsWFH",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            leave.Status =
//                $"Approved As WFH By {approverEmail}";

//            // Keep this only if ApprovedType exists
//            leave.ApprovedType = "WFH";
//            leave.LeaveType = "WFH";

//            await UpdateAttendanceForApprovedWFH(leave);
//        }

//        // ============================================================
//        // REJECT
//        // ============================================================

//        else if (action.Equals(
//            "Reject",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            leave.Status =
//                $"Rejected By {approverEmail}";
//        }

//        // ============================================================
//        // COMMON APPROVAL INFORMATION
//        // ============================================================

//        leave.ApprovedBy = approverEmail;
//        leave.ApprovedOn = DateTime.UtcNow;

//        await _context.SaveChangesAsync();

//        // ============================================================
//        // RESULT TEXT
//        // ============================================================

//        string resultText;

//        if (action.Equals(
//            "ApproveAsWFH",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            resultText = "Approved as Work From Home";
//        }
//        else if (action.Equals(
//            "ApproveAsLeave",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            resultText = "Approved as Leave";
//        }
//        else
//        {
//            resultText = "Rejected";
//        }

//        // ============================================================
//        // GET EMPLOYEE
//        // ============================================================

//        var employee = await _context.Employees
//            .FirstOrDefaultAsync(x =>
//                x.Employee_Id == leave.EmployeeId);

//        // ============================================================
//        // SEND RESULT EMAIL TO EMPLOYEE + CONFIGURED ELIGIBLE ROLES
//        // ============================================================

//        var targetOrgId = leave.OrganizationId ?? employee?.OrganizationId;
//        var leaveSettings = GetLeaveSettings(targetOrgId);
//        var recipientEmails = await GetEligibleConfiguredRoleEmailsAsync(leaveSettings, targetOrgId);

//        // Add employee email
//        if (employee != null &&
//            IsValidEmail(employee.Email))
//        {
//            recipientEmails.Add(employee.Email!.Trim());
//        }

//        // Remove duplicate emails
//        recipientEmails = recipientEmails
//            .Where(IsValidEmail)
//            .Distinct(StringComparer.OrdinalIgnoreCase)
//            .ToList();

//        string employeeMailBody = $@"
//<h3>Leave Request {resultText}</h3>

//<p>Dear Team,</p>

//<p>
//The following leave request has been
//<b>{resultText}</b>
//by the external approver.
//</p>

//<table border='1'
//       cellpadding='8'
//       cellspacing='0'
//       style='border-collapse:collapse;'>

//<tr>
//<td><b>Employee Name</b></td>
//<td>{leave.EmployeeName}</td>
//</tr>

//<tr>
//<td><b>Employee ID</b></td>
//<td>{leave.EmployeeId}</td>
//</tr>

//<tr>
//<td><b>Leave Type</b></td>
//<td>{leave.LeaveType}</td>
//</tr>

//<tr>
//<td><b>From Date</b></td>
//<td>{leave.FromDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>To Date</b></td>
//<td>{leave.ToDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>Reason</b></td>
//<td>{leave.Reason}</td>
//</tr>

//<tr>
//<td><b>Decision</b></td>
//<td>{resultText}</td>
//</tr>

//<tr>
//<td><b>Approved By</b></td>
//<td>{leave.ApprovedBy}</td>
//</tr>

//<tr>
//<td><b>Approved On</b></td>
//<td>{leave.ApprovedOn:dd-MMM-yyyy hh:mm tt}</td>
//</tr>

//</table>

//<br/>

//<p>Regards,<br/>EMS Team</p>
//";

//        // Send email to employee + configured eligible roles
//        foreach (var email in recipientEmails)
//        {
//            try
//            {
//                await _emailService.SendEmailAsync(
//                    email,
//                    $"Leave Request {resultText} | #{leave.Id}",
//                    employeeMailBody);
//            }
//            catch (Exception ex)
//            {
//                Console.WriteLine($"Failed to send leave mail-action notification to {email}: {ex.Message}");
//            }
//        }
//        return new OkObjectResult(
//            $"Leave request {resultText} successfully");
//    }
//    public async Task<IActionResult> WFHMailAction(
//       int requestId,
//       string action,
//       string token,
//       string approverEmail)
//    {
//        var request = await _context.WorkFromHomeRequests
//            .FirstOrDefaultAsync(x => x.Id == requestId);

//        if (request == null)
//            return new NotFoundObjectResult(
//                "WFH request not found");

//        // ============================================================
//        // TOKEN VALIDATION
//        // ============================================================

//        if (string.IsNullOrWhiteSpace(token) ||
//            request.ApprovalToken != token)
//        {
//            return new UnauthorizedObjectResult(
//                "Invalid or expired approval token.");
//        }

//        // ============================================================
//        // ALREADY PROCESSED
//        // ============================================================

//        if (!string.Equals(
//            request.Status,
//            "Pending",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            return new BadRequestObjectResult(
//                "WFH request already processed");
//        }

//        // ============================================================
//        // VALIDATE ACTION
//        // ============================================================

//        if (!action.Equals(
//                "ApproveAsWFH",
//                StringComparison.OrdinalIgnoreCase)
//            &&
//            !action.Equals(
//                "ApproveAsLeave",
//                StringComparison.OrdinalIgnoreCase)
//            &&
//            !action.Equals(
//                "Reject",
//                StringComparison.OrdinalIgnoreCase))
//        {
//            return new BadRequestObjectResult(
//                "Invalid action. Use ApproveAsWFH, ApproveAsLeave or Reject.");
//        }

//        // ============================================================
//        // APPROVE AS WFH
//        // ============================================================

//        if (action.Equals(
//            "ApproveAsWFH",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            request.Status =
//                $"Approved As WFH By {approverEmail}";

//            request.ApprovedType = "WFH";
//            request.LeaveType = "WFH";

//            request.ApprovedBy =
//                approverEmail;

//            request.ApprovedOn =
//                DateTime.UtcNow;

//            // Create/update attendance as WFH
//            await UpdateAttendanceForApprovedWFHRequest(request);

//            _context.UserNotifications.Add(
//                new UserNotification
//                {
//                    Employee_Id = request.EmployeeId,

//                    Title = "WFH Approved",

//                    Message =
//                        $"Your Work From Home request has been approved as WFH by {approverEmail}.",

//                    IsRead = false,

//                    CreatedAt = DateTime.UtcNow
//                });
//        }

//        // ============================================================
//        // APPROVE WFH AS LEAVE
//        // ============================================================

//        else if (action.Equals(
//            "ApproveAsLeave",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            var leave = new EmployeeLeave
//            {
//                OrganizationId = request.OrganizationId,
//                EmployeeId =
//        request.EmployeeId,

//                EmployeeName =
//        request.EmployeeName,

//                FromDate =
//        request.FromDate,

//                ToDate =
//        request.ToDate,

//                Reason =
//        request.Reason,

//                LeaveType =
//        "Leave",

//                ApprovedType =
//        "Leave",

//                Status =
//    $"Approved As Leave By {approverEmail}",

//                ApprovedBy =
//        approverEmail,

//                ApprovedOn =
//        DateTime.UtcNow,

//                AppliedDate = request.AppliedOn.HasValue
//        ? DateOnly.FromDateTime(request.AppliedOn.Value)
//        : DateOnly.FromDateTime(DateTime.UtcNow),

//                CreatedAt = request.AppliedOn ?? DateTime.UtcNow
//            };// Calculate leave balance
//            var result =
//                await _leaveBalanceService
//                    .ApproveLeaveAsync(leave);

//            leave.PaidLeaveDays =
//                result.PaidLeaves;

//            leave.LOPDays =
//                result.LopDays;

//            _context.EmployeeLeaves.Add(leave);

//            // Update original WFH request
//            request.Status =
//                $"Approved As Leave By {approverEmail}";
//            request.LeaveType = "Leave";
//            request.ApprovedType = "Leave";

//            request.ApprovedBy =
//                approverEmail;

//            request.ApprovedOn =
//                DateTime.UtcNow;

//            _context.UserNotifications.Add(
//                new UserNotification
//                {
//                    Employee_Id =
//                        request.EmployeeId,

//                    Title =
//                        "WFH Request Approved as Leave",

//                    Message =
//                        $"Your Work From Home request has been approved as Leave by {approverEmail}.",

//                    IsRead = false,

//                    CreatedAt = DateTime.UtcNow
//                });
//        }

//        // ============================================================
//        // REJECT
//        // ============================================================

//        else if (action.Equals(
//            "Reject",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            request.Status =
//                $"Rejected By {approverEmail}";

//            request.ApprovedBy =
//                approverEmail;

//            request.ApprovedOn =
//                DateTime.UtcNow;

//            _context.UserNotifications.Add(
//                new UserNotification
//                {
//                    Employee_Id =
//                        request.EmployeeId,

//                    Title =
//                        "WFH Rejected",

//                    Message =
//                        $"Your Work From Home request has been rejected by {approverEmail}.",

//                    IsRead = false,

//                    CreatedAt = DateTime.UtcNow
//                });
//        }

//        await _context.SaveChangesAsync();

//        // ============================================================
//        // RESULT TEXT
//        // ============================================================

//        string resultText;

//        if (action.Equals(
//            "ApproveAsWFH",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            resultText =
//                "Approved as Work From Home";
//        }
//        else if (action.Equals(
//            "ApproveAsLeave",
//            StringComparison.OrdinalIgnoreCase))
//        {
//            resultText =
//                "Approved as Leave";
//        }
//        else
//        {
//            resultText =
//                "Rejected";
//        }

//        // ============================================================
//        // GET EMPLOYEE
//        // ============================================================

//        var employee = await _context.Employees
//            .FirstOrDefaultAsync(x =>
//                x.Employee_Id == request.EmployeeId);

//        // ============================================================
//        // SEND RESULT EMAIL TO EMPLOYEE + CONFIGURED ELIGIBLE ROLES
//        // ============================================================

//        var targetOrgId = request.OrganizationId ?? employee?.OrganizationId;
//        var leaveSettings = GetLeaveSettings(targetOrgId);
//        var recipientEmails = await GetEligibleConfiguredRoleEmailsAsync(leaveSettings, targetOrgId);

//        // Add employee email
//        if (employee != null &&
//            IsValidEmail(employee.Email))
//        {
//            recipientEmails.Add(employee.Email!.Trim());
//        }

//        // Remove duplicate emails
//        recipientEmails = recipientEmails
//            .Where(IsValidEmail)
//            .Distinct(StringComparer.OrdinalIgnoreCase)
//            .ToList();

//        string employeeMailBody = $@"
//<h3>Work From Home Request {resultText}</h3>

//<p>Dear Team,</p>

//<p>
//The following Work From Home request has been
//<b>{resultText}</b>
//by the external approver.
//</p>

//<table border='1'
//       cellpadding='8'
//       cellspacing='0'
//       style='border-collapse:collapse;'>

//<tr>
//<td><b>Employee Name</b></td>
//<td>{request.EmployeeName}</td>
//</tr>

//<tr>
//<td><b>Employee ID</b></td>
//<td>{request.EmployeeId}</td>
//</tr>

//<tr>
//<td><b>WFH Type</b></td>
//<td>{request.LeaveType}</td>
//</tr>

//<tr>
//<td><b>From Date</b></td>
//<td>{request.FromDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>To Date</b></td>
//<td>{request.ToDate:dd-MMM-yyyy}</td>
//</tr>

//<tr>
//<td><b>Reason</b></td>
//<td>{request.Reason}</td>
//</tr>

//<tr>
//<td><b>Decision</b></td>
//<td>{resultText}</td>
//</tr>

//<tr>
//<td><b>Approved By</b></td>
//<td>{request.ApprovedBy}</td>
//</tr>

//<tr>
//<td><b>Approved On</b></td>
//<td>{request.ApprovedOn:dd-MMM-yyyy hh:mm tt}</td>
//</tr>

//</table>

//<br/>

//<p>Regards,<br/>EMS Team</p>
//";

//        // Send to Employee + configured eligible roles
//        foreach (var email in recipientEmails)
//        {
//            try
//            {
//                await _emailService.SendEmailAsync(
//                    email,
//                    $"Work From Home Request {resultText} | #{request.Id}",
//                    employeeMailBody);
//            }
//            catch (Exception ex)
//            {
//                Console.WriteLine($"Failed to send WFH mail-action notification to {email}: {ex.Message}");
//            }
//        }
//        return new OkObjectResult(
//            $"WFH request {resultText} successfully");
//    }


//private static bool IsSuperAdminUser(ClaimsPrincipal user)

//{

//    var roleClaim = user.FindFirst(ClaimTypes.Role)?.Value

//                    ?? user.FindFirst("role")?.Value;

//    return string.Equals(roleClaim, "SuperAdmin", StringComparison.OrdinalIgnoreCase) ||

//           user.HasClaim(c => c.Type == "SuperAdminId");

//}

//private static bool IsRevocableStatus(string? status)

//{

//    if (string.IsNullOrWhiteSpace(status)) return false;

//    return status.StartsWith("Approved", StringComparison.OrdinalIgnoreCase) ||

//           status.StartsWith("Rejected", StringComparison.OrdinalIgnoreCase);

//}

//private async Task<bool> IsRecordInTenantAsync(

//     int? recordOrganizationId,

//     string? employeeId,

//     int? orgId,

//     List<int> adminIds)

//{

//    if (recordOrganizationId.HasValue)

//    {

//        return orgId.HasValue && recordOrganizationId.Value == orgId.Value;

//    }

//    if (string.IsNullOrWhiteSpace(employeeId))

//    {

//        return false;

//    }

//    return await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)

//        .AnyAsync(e => e.Employee_Id == employeeId);

//}

//    public async Task<IActionResult> RevokeLeave(int id, string? revokeRemark, ClaimsPrincipal user)
//    {
//        if (user?.Identity == null || !user.Identity.IsAuthenticated)
//        {
//            return new UnauthorizedResult();
//        }

//        bool isSuperAdmin = IsSuperAdminUser(user);
//        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

//        if (!isSuperAdmin && !orgId.HasValue && (adminIds == null || !adminIds.Any()))
//        {
//            return new ObjectResult(new { message = "Tenant context could not be resolved." })
//            {
//                StatusCode = StatusCodes.Status403Forbidden
//            };
//        }

//        var leave = await _context.EmployeeLeaves
//            .AsNoTracking()
//            .FirstOrDefaultAsync(x => x.Id == id);

//        if (leave == null)
//            return new NotFoundObjectResult("Leave not found");

//        if (!isSuperAdmin && !await IsRecordInTenantAsync(leave.OrganizationId, leave.EmployeeId, orgId, adminIds))
//        {
//            return new NotFoundObjectResult("Leave not found");
//        }

//        if (!IsRevocableStatus(leave.Status))
//        {
//            return new BadRequestObjectResult("Only approved or rejected leaves can be revoked.");
//        }

//        bool wasApproved = leave.Status!.StartsWith("Approved", StringComparison.OrdinalIgnoreCase);
//        var trimmedRemark = string.IsNullOrWhiteSpace(revokeRemark) ? null : revokeRemark.Trim();
//        var restoredLeaveType = !string.IsNullOrWhiteSpace(leave.RequestedType)
//            ? leave.RequestedType
//            : leave.LeaveType;

//        var strategy = _context.Database.CreateExecutionStrategy();

//        var result = await strategy.ExecuteAsync<IActionResult>(async () =>
//        {
//            _context.ChangeTracker.Clear();
//            await using var transaction = await _context.Database.BeginTransactionAsync();

//            try
//            {
//                IQueryable<EmployeeLeave> targetQuery = _context.EmployeeLeaves.Where(l =>
//                    l.Id == id &&
//                    l.Status != null &&
//                    (l.Status.StartsWith("Approved") || l.Status.StartsWith("Rejected")));

//                if (!isSuperAdmin)
//                {
//                    targetQuery = targetQuery.Where(l =>
//                        (l.OrganizationId.HasValue && orgId.HasValue && l.OrganizationId.Value == orgId.Value) ||
//                        (!l.OrganizationId.HasValue && !string.IsNullOrWhiteSpace(l.EmployeeId) &&
//                         CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
//                             .Any(e => e.Employee_Id == l.EmployeeId)));
//                }

//                int affectedRows = await targetQuery.ExecuteUpdateAsync(setters => setters
//                    .SetProperty(l => l.Status, "Pending")
//                    .SetProperty(l => l.ManagerStatus, "Pending")
//                    .SetProperty(l => l.HRStatus, "Pending")
//                    .SetProperty(l => l.ApprovedBy, (string?)null)
//                    .SetProperty(l => l.ApprovedOn, (DateTime?)null)
//                    .SetProperty(l => l.ApprovalRemarks, trimmedRemark)
//                    .SetProperty(l => l.ApprovedType, (string?)null)
//                    .SetProperty(l => l.PaidLeaveDays, 0)
//                    .SetProperty(l => l.LOPDays, 0)
//                    .SetProperty(l => l.LeaveType, restoredLeaveType));

//                if (affectedRows == 0)
//                {
//                    await transaction.RollbackAsync();
//                    return new BadRequestObjectResult("Only approved or rejected leaves can be revoked.");
//                }

//                // Restore deducted paid leave balance when the request was approved as Leave
//                if (wasApproved &&
//                    leave.PaidLeaveDays > 0 &&
//                    !string.Equals(leave.ApprovedType, "WFH", StringComparison.OrdinalIgnoreCase))
//                {
//                    await _leaveBalanceService.RestoreLeaveAsync(leave);
//                }

//                if (!string.IsNullOrWhiteSpace(leave.EmployeeId))
//                {
//                    if (wasApproved)
//                    {
//                        await RevertApprovedAttendanceAsync(
//                            leave.EmployeeId,
//                            leave.FromDate,
//                            leave.ToDate,
//                            "OL", "LOP", "WFH");
//                    }

//                    _context.UserNotifications.Add(new UserNotification
//                    {
//                        Employee_Id = leave.EmployeeId,
//                        Title = wasApproved ? "Leave Approval Revoked" : "Leave Rejection Revoked",
//                        Message = $"Your {(wasApproved ? "approved" : "rejected")} leave request ({leave.FromDate:dd-MMM-yyyy} to {leave.ToDate:dd-MMM-yyyy}) has been revoked and reset to Pending.",
//                        IsRead = false,
//                        CreatedAt = DateTime.UtcNow
//                    });
//                }

//                await _context.SaveChangesAsync();
//                await transaction.CommitAsync();

//                return new OkObjectResult(new
//                {
//                    message = "Leave request revoked and reset to Pending.",
//                    status = "Pending"
//                });
//            }
//            catch
//            {
//                await transaction.RollbackAsync();
//                throw;
//            }
//        });

//        if (result is OkObjectResult && !string.IsNullOrWhiteSpace(leave.EmployeeId))
//        {
//            await SendRevokeCancellationEmailAsync(
//                isWfh: false,
//                wasApproved: wasApproved,
//                employeeId: leave.EmployeeId,
//                employeeName: leave.EmployeeName,
//                requestType: restoredLeaveType ?? "Leave",
//                fromDate: leave.FromDate,
//                toDate: leave.ToDate,
//                previousStatus: leave.Status ?? (wasApproved ? "Approved" : "Rejected"),
//                revokeRemark: trimmedRemark,
//                user: user);
//        }

//        return result;
//    }

//    public async Task<IActionResult> RevokeWFH(int id, string? revokeRemark, ClaimsPrincipal user)
//    {
//        if (user?.Identity == null || !user.Identity.IsAuthenticated)
//        {
//            return new UnauthorizedResult();
//        }

//        bool isSuperAdmin = IsSuperAdminUser(user);
//        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

//        if (!isSuperAdmin && !orgId.HasValue && (adminIds == null || !adminIds.Any()))
//        {
//            return new ObjectResult(new { message = "Tenant context could not be resolved." })
//            {
//                StatusCode = StatusCodes.Status403Forbidden
//            };
//        }

//        var request = await _context.WorkFromHomeRequests
//            .AsNoTracking()
//            .FirstOrDefaultAsync(x => x.Id == id);

//        if (request == null)
//            return new NotFoundObjectResult("WFH request not found");

//        if (!isSuperAdmin && !await IsRecordInTenantAsync(request.OrganizationId, request.EmployeeId, orgId, adminIds))
//        {
//            return new NotFoundObjectResult("WFH request not found");
//        }

//        if (!IsRevocableStatus(request.Status))
//        {
//            return new BadRequestObjectResult("Only approved or rejected WFH requests can be revoked.");
//        }

//        bool wasApproved = request.Status!.StartsWith("Approved", StringComparison.OrdinalIgnoreCase);
//        var trimmedRemark = string.IsNullOrWhiteSpace(revokeRemark) ? null : revokeRemark.Trim();
//        var restoredLeaveType = string.IsNullOrWhiteSpace(request.RequestedType) ? "WFH" : request.RequestedType;
//        bool wasApprovedAsLeave = wasApproved && (string.Equals(request.ApprovedType, "Leave", StringComparison.OrdinalIgnoreCase) ||
//            request.Status.StartsWith("Approved As Leave", StringComparison.OrdinalIgnoreCase));

//        var strategy = _context.Database.CreateExecutionStrategy();

//        var result = await strategy.ExecuteAsync<IActionResult>(async () =>
//        {
//            _context.ChangeTracker.Clear();
//            await using var transaction = await _context.Database.BeginTransactionAsync();

//            try
//            {
//                IQueryable<WorkFromHomeRequest> targetQuery = _context.WorkFromHomeRequests.Where(w =>
//                    w.Id == id &&
//                    w.Status != null &&
//                    (w.Status.StartsWith("Approved") || w.Status.StartsWith("Rejected")));

//                if (!isSuperAdmin)
//                {
//                    targetQuery = targetQuery.Where(w =>
//                        (w.OrganizationId.HasValue && orgId.HasValue && w.OrganizationId.Value == orgId.Value) ||
//                        (!w.OrganizationId.HasValue && !string.IsNullOrWhiteSpace(w.EmployeeId) &&
//                         CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
//                             .Any(e => e.Employee_Id == w.EmployeeId)));
//                }

//                int affectedRows = await targetQuery.ExecuteUpdateAsync(setters => setters
//                    .SetProperty(w => w.Status, "Pending")
//                    .SetProperty(w => w.ManagerStatus, "Pending")
//                    .SetProperty(w => w.HRStatus, "Pending")
//                    .SetProperty(w => w.ApprovedBy, (string?)null)
//                    .SetProperty(w => w.ApprovedOn, (DateTime?)null)
//                    .SetProperty(w => w.ApprovalRemarks, trimmedRemark)
//                    .SetProperty(w => w.ApprovedType, (string?)null)
//                    .SetProperty(w => w.LeaveType, restoredLeaveType));

//                if (affectedRows == 0)
//                {
//                    await transaction.RollbackAsync();
//                    return new BadRequestObjectResult("Only approved or rejected WFH requests can be revoked.");
//                }

//                // If WFH was approved as Leave, uniquely identify and remove the linked EmployeeLeave and restore its balance
//                if (wasApprovedAsLeave)
//                {
//                    IQueryable<EmployeeLeave> linkedQuery = _context.EmployeeLeaves.Where(l =>
//                        l.EmployeeId == request.EmployeeId &&
//                        l.FromDate.Date == request.FromDate.Date &&
//                        l.ToDate.Date == request.ToDate.Date &&
//                        l.LeaveType == "Leave");

//                    if (!isSuperAdmin)
//                    {
//                        linkedQuery = linkedQuery.Where(l =>
//                            (l.OrganizationId.HasValue && orgId.HasValue && l.OrganizationId.Value == orgId.Value) ||
//                            (!l.OrganizationId.HasValue && !string.IsNullOrWhiteSpace(l.EmployeeId) &&
//                             CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
//                                 .Any(e => e.Employee_Id == l.EmployeeId)));
//                    }

//                    if (string.Equals(request.ApprovedType, "Leave", StringComparison.OrdinalIgnoreCase))
//                    {
//                        // Path A: WFHMailAction sets ApprovedType = "Leave", Status = "Approved As Leave By {email}", ApprovalToken = null
//                        linkedQuery = linkedQuery.Where(l =>
//                            l.ApprovedType == "Leave" &&
//                            l.Status != null &&
//                            l.Status.StartsWith("Approved As Leave") &&
//                            l.ApprovedBy == request.ApprovedBy &&
//                            (!request.OrganizationId.HasValue || l.OrganizationId == request.OrganizationId.Value));
//                    }
//                    else
//                    {
//                        // Path B: UpdateWFHStatus leaves ApprovedType = null, sets Status = "Approved", copies ApprovalToken
//                        linkedQuery = linkedQuery.Where(l =>
//                            l.ApprovedType == null &&
//                            l.Status == "Approved" &&
//                            l.ApprovedBy == request.ApprovedBy &&
//                            (request.OrganizationId.HasValue
//                                ? l.OrganizationId == request.OrganizationId.Value
//                                : (!orgId.HasValue || l.OrganizationId == orgId.Value)));

//                        if (!string.IsNullOrWhiteSpace(request.ApprovalToken))
//                        {
//                            linkedQuery = linkedQuery.Where(l => l.ApprovalToken == request.ApprovalToken);
//                        }
//                    }

//                    var matches = await linkedQuery.ToListAsync();
//                    if (matches.Count != 1)
//                    {
//                        await transaction.RollbackAsync();
//                        return new BadRequestObjectResult("Unable to uniquely identify linked leave record for this WFH request.");
//                    }

//                    var linkedLeave = matches[0];
//                    if (linkedLeave.PaidLeaveDays > 0)
//                    {
//                        await _leaveBalanceService.RestoreLeaveAsync(linkedLeave);
//                    }

//                    _context.EmployeeLeaves.Remove(linkedLeave);
//                }

//                if (wasApproved)
//                {
//                    await RevertApprovedAttendanceAsync(
//                        request.EmployeeId,
//                        request.FromDate,
//                        request.ToDate,
//                        "WFH", "OL", "LOP");
//                }

//                _context.UserNotifications.Add(new UserNotification
//                {
//                    Employee_Id = request.EmployeeId,
//                    Title = wasApproved ? "WFH Approval Revoked" : "WFH Rejection Revoked",
//                    Message = $"Your {(wasApproved ? "approved" : "rejected")} Work From Home request ({request.FromDate:dd-MMM-yyyy} to {request.ToDate:dd-MMM-yyyy}) has been revoked and reset to Pending.",
//                    IsRead = false,
//                    CreatedAt = DateTime.UtcNow
//                });

//                await _context.SaveChangesAsync();
//                await transaction.CommitAsync();

//                return new OkObjectResult(new
//                {
//                    message = "WFH request revoked and reset to Pending.",
//                    status = "Pending"
//                });
//            }
//            catch
//            {
//                await transaction.RollbackAsync();
//                throw;
//            }
//        });

//        if (result is OkObjectResult && !string.IsNullOrWhiteSpace(request.EmployeeId))
//        {
//            await SendRevokeCancellationEmailAsync(
//                isWfh: true,
//                wasApproved: wasApproved,
//                employeeId: request.EmployeeId,
//                employeeName: request.EmployeeName,
//                requestType: restoredLeaveType,
//                fromDate: request.FromDate,
//                toDate: request.ToDate,
//                previousStatus: request.Status ?? (wasApproved ? "Approved" : "Rejected"),
//                revokeRemark: trimmedRemark,
//                user: user);
//        }

//        return result;
//    }

//    private async Task RevertApprovedAttendanceAsync(
//        string employeeId,
//        DateTime fromDate,
//        DateTime toDate,
//        params string[] targetStatuses)
//    {
//        var start = fromDate.Date;
//        var end = toDate.Date;

//        var attendanceRows = await _context.Attendance
//            .Where(a =>
//                a.Employee_Id == employeeId &&
//                a.Attendance_Date.Date >= start &&
//                a.Attendance_Date.Date <= end &&
//                a.Status != null &&
//                targetStatuses.Contains(a.Status))
//            .ToListAsync();

//        foreach (var row in attendanceRows)
//        {
//            // Remove synthetic attendance rows created solely by approval; preserve rows with actual punches
//            if (row.Check_In == null && row.Check_Out == null && row.WorkingMinutes == 0)
//            {
//                _context.Attendance.Remove(row);
//            }
//            else
//            {
//                row.Status = "Present";
//            }
//        }
//    }

//    private async Task<string> ResolveRevokerNameAsync(ClaimsPrincipal user)
//    {
//        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();
//        if (!string.IsNullOrWhiteSpace(email))
//        {
//            var emp = await _context.Employees
//                .AsNoTracking()
//                .FirstOrDefaultAsync(x => x.Email != null && x.Email.ToLower() == email);

//            if (emp != null && !string.IsNullOrWhiteSpace(emp.Name))
//            {
//                return emp.Name.Trim();
//            }

//            var admin = await _context.Admins
//                .AsNoTracking()
//                .FirstOrDefaultAsync(x => x.Email != null && x.Email.ToLower() == email);

//            if (admin != null && !string.IsNullOrWhiteSpace(admin.Email))
//            {
//                return admin.Email.Split('@')[0].Trim();
//            }
//        }

//        return user.FindFirst(ClaimTypes.Name)?.Value?.Trim()
//               ?? user.FindFirst(ClaimTypes.Email)?.Value?.Trim()
//               ?? "Admin";
//    }

//    private async Task SendRevokeCancellationEmailAsync(
//        bool isWfh,
//        bool wasApproved,
//        string employeeId,
//        string? employeeName,
//        string requestType,
//        DateTime fromDate,
//        DateTime toDate,
//        string previousStatus,
//        string? revokeRemark,
//        ClaimsPrincipal user)
//    {
//        try
//        {
//            var notification = GetNotificationSettings();
//            bool isEnabled = notification.EnableEmailNotifications &&
//                             (isWfh ? notification.EnableWFHEmails : notification.EnableLeaveEmails);

//            if (!isEnabled)
//            {
//                return;
//            }

//            var employee = await _context.Employees
//                .AsNoTracking()
//                .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);

//            if (employee == null || string.IsNullOrWhiteSpace(employee.Email))
//            {
//                return;
//            }

//            string revokerName = await ResolveRevokerNameAsync(user);
//            string displayName = string.IsNullOrWhiteSpace(employeeName)
//                ? (employee.Name ?? employeeId)
//                : employeeName;

//            string kindLabel = isWfh ? "WFH" : "Leave";
//            string kindFull = isWfh ? "Work From Home" : "leave";

//            string subject = wasApproved
//                ? $"{kindLabel} Approval Cancelled – Action Required"
//                : $"{kindLabel} Rejection Cancelled – Request Under Review";

//            string heading = wasApproved
//                ? $"{kindLabel} Approval Cancelled"
//                : $"{kindLabel} Rejection Cancelled";

//            string intro = wasApproved
//                ? $"Your previously approved {kindFull} request has been cancelled and reopened for review."
//                : $"Your previously rejected {kindFull} request has been cancelled and reopened for review.";

//            string encodedRemark = string.IsNullOrWhiteSpace(revokeRemark)
//                ? "None"
//                : System.Net.WebUtility.HtmlEncode(revokeRemark);

//            string body = $@"
//<h3>{heading}</h3>

//<p>Dear {System.Net.WebUtility.HtmlEncode(displayName)},</p>

//<p>{intro}</p>

//<table border='1' cellpadding='8' cellspacing='0' style='border-collapse:collapse;'>
//    <tr>
//        <td><b>Employee Name</b></td>
//        <td>{System.Net.WebUtility.HtmlEncode(displayName)}</td>
//    </tr>
//    <tr>
//        <td><b>Employee ID</b></td>
//        <td>{System.Net.WebUtility.HtmlEncode(employeeId)}</td>
//    </tr>
//    <tr>
//        <td><b>Request Type</b></td>
//        <td>{System.Net.WebUtility.HtmlEncode(requestType)}</td>
//    </tr>
//    <tr>
//        <td><b>From Date</b></td>
//        <td>{fromDate:dd-MMM-yyyy}</td>
//    </tr>
//    <tr>
//        <td><b>To Date</b></td>
//        <td>{toDate:dd-MMM-yyyy}</td>
//    </tr>
//    <tr>
//        <td><b>Previous Decision</b></td>
//        <td>{System.Net.WebUtility.HtmlEncode(previousStatus)}</td>
//    </tr>
//    <tr>
//        <td><b>Current Status</b></td>
//        <td>Pending</td>
//    </tr>
//    <tr>
//        <td><b>Revoked By</b></td>
//        <td>{System.Net.WebUtility.HtmlEncode(revokerName)}</td>
//    </tr>
//    <tr>
//        <td><b>Revoke Remark</b></td>
//        <td>{encodedRemark}</td>
//    </tr>
//</table>

//<br/>

//<p>Regards,<br/>EMS Team</p>";

//            await _emailService.SendEmailAsync(
//                employee.Email,
//                subject,
//                body);
//        }
//        catch (Exception ex)
//        {
//            Console.WriteLine($"Failed to send revoke cancellation email for {employeeId}: {ex.Message}");
//        }
//    }



//}
using ClosedXML.Excel;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OpenXmlPowerTools;
using System.Collections.Concurrent;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;

public class EmployeeLeaveService : IEmployeeLeaveService
{
    private readonly AppDbContext _context;
    private readonly IAdminNotificationService _notificationService;
    private readonly IEmailService _emailService;
    private readonly ILeaveBalanceService _leaveBalanceService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IPermissionService _permissionService;

    public EmployeeLeaveService(
        AppDbContext context,
        IAdminNotificationService notificationService,
        IEmailService emailService,
        ILeaveBalanceService leaveBalanceService,
        IHttpContextAccessor httpContextAccessor,
        IPermissionService permissionService)
    {
        _context = context;
        _notificationService = notificationService;
        _emailService = emailService;
        _leaveBalanceService = leaveBalanceService;
        _httpContextAccessor = httpContextAccessor;
        _permissionService = permissionService;
    }

    private async Task<(int? OrgId, List<string> EmployeeIds)> GetCurrentOrgEmployeeContextAsync(ClaimsPrincipal? user = null)
    {
        user ??= _httpContextAccessor.HttpContext?.User;
        if (user == null)
        {
            return (null, new List<string>());
        }

        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

        if (orgId.HasValue && orgId.Value > 0)
        {
            var empIds = await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
                .Select(e => e.Employee_Id)
                .ToListAsync();

            return (orgId.Value, empIds);
        }

        if (adminIds != null && adminIds.Any())
        {
            var empIds = await CurrentUserHelper.FilterEmployeesByTenant(_context, null, adminIds)
                .Select(e => e.Employee_Id)
                .ToListAsync();

            return (null, empIds);
        }

        return (null, new List<string>());
    }

    private LeaveSettings GetLeaveSettings(int? orgId = null)
    {
        var query = _context.LeaveSettings.AsNoTracking();
        if (orgId.HasValue && orgId.Value > 0)
        {
            var orgSettings = query.FirstOrDefault(s => s.OrganizationId == orgId.Value);
            if (orgSettings != null) return orgSettings;
        }

        var settings = query.FirstOrDefault();
        if (settings == null)
            throw new Exception("Leave Settings not configured.");

        return settings;
    }

    private LeaveSettings? TryGetLeaveSettings(int? orgId = null)
    {
        var query = _context.LeaveSettings.AsNoTracking();
        if (orgId.HasValue && orgId.Value > 0)
        {
            var orgSettings = query.FirstOrDefault(s => s.OrganizationId == orgId.Value);
            if (orgSettings != null) return orgSettings;
        }

        return query.FirstOrDefault();
    }

    private async Task<string> GetWfhApprovalRolesAsync(int? orgId = null)
    {
        string settingKey = orgId.HasValue && orgId.Value > 0
            ? $"WfhApprovalRoles_Org_{orgId.Value}"
            : "WfhApprovalRoles_Default";

        var wfhRoles = await _context.SystemSettings
            .AsNoTracking()
            .Where(s => s.SettingKey == settingKey)
            .Select(s => s.SettingValue)
            .FirstOrDefaultAsync();

        return wfhRoles ?? string.Empty;
    }

    private async Task<List<string>> GetSelectedNotificationEmployeeIdsAsync(string keyPrefix, int? orgId = null)
    {
        string settingKey = orgId.HasValue && orgId.Value > 0
            ? $"{keyPrefix}_Org_{orgId.Value}"
            : $"{keyPrefix}_Default";

        var raw = await _context.SystemSettings
            .AsNoTracking()
            .Where(s => s.SettingKey == settingKey)
            .Select(s => s.SettingValue)
            .FirstOrDefaultAsync();

        return (raw ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<List<string>> GetSelectedEmployeeEmailsAsync(
        List<string> employeeIds,
        int? organizationId,
        List<int>? adminIds = null)
    {
        if (employeeIds == null || !employeeIds.Any())
            return new List<string>();

        var employeesQuery = _context.Employees.AsNoTracking();

        if (organizationId.HasValue && organizationId.Value > 0)
        {
            employeesQuery = employeesQuery.Where(x => x.OrganizationId == organizationId.Value);
        }
        else if (adminIds != null && adminIds.Any())
        {
            employeesQuery = employeesQuery.Where(x => x.AdminId.HasValue && adminIds.Contains(x.AdminId.Value));
        }
        else
        {
            employeesQuery = employeesQuery.Where(x => x.OrganizationId == null);
        }

        var emails = await employeesQuery
            .Where(x =>
                !string.IsNullOrWhiteSpace(x.Status) &&
                x.Status.Trim().ToLower() == "active" &&
                employeeIds.Contains(x.Employee_Id))
            .Select(x => x.Email)
            .ToListAsync();

        return emails
            .Where(IsValidEmail)
            .Select(x => x!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<List<string>> GetLeaveNotificationRecipientsAsync(
        LeaveSettings? leaveSettings,
        int? targetOrgId,
        List<int>? adminIds = null)
    {
        var selectedIds = await GetSelectedNotificationEmployeeIdsAsync("LeaveNotificationEmployees", targetOrgId);
        if (selectedIds.Any())
        {
            return await GetSelectedEmployeeEmailsAsync(selectedIds, targetOrgId, adminIds);
        }

        return await GetEligibleConfiguredRoleEmailsAsync(leaveSettings?.ApprovalRoles, targetOrgId, adminIds);
    }

    private async Task<List<string>> GetWfhNotificationRecipientsAsync(
        int? targetOrgId,
        List<int>? adminIds = null)
    {
        var selectedIds = await GetSelectedNotificationEmployeeIdsAsync("WfhNotificationEmployees", targetOrgId);
        if (selectedIds.Any())
        {
            return await GetSelectedEmployeeEmailsAsync(selectedIds, targetOrgId, adminIds);
        }

        var wfhApprovalRoles = await GetWfhApprovalRolesAsync(targetOrgId);
        return await GetEligibleConfiguredRoleEmailsAsync(wfhApprovalRoles, targetOrgId, adminIds);
    }


    private NotificationSettings GetNotificationSettings(int? orgId = null)
    {
        var query = _context.NotificationSettings.AsNoTracking();
        if (orgId.HasValue && orgId.Value > 0)
        {
            var orgSettings = query.FirstOrDefault(s => s.OrganizationId == orgId.Value);
            if (orgSettings != null) return orgSettings;
        }

        var settings = query.FirstOrDefault();

        if (settings == null)
            throw new Exception("Notification Settings not configured.");

        return settings;
    }

    private static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        var trimmed = email.Trim();
        if (!MailAddress.TryCreate(trimmed, out var parsed))
            return false;

        return string.Equals(parsed.Address, trimmed, StringComparison.OrdinalIgnoreCase) &&
               parsed.Host.Contains('.') &&
               !parsed.Host.StartsWith('.') &&
               !parsed.Host.EndsWith('.');
    }

    private async Task<List<string>> GetEligibleConfiguredRoleEmailsAsync(
        LeaveSettings leaveSettings,
        int? organizationId,
        List<int>? adminIds = null)
    {
        return await GetEligibleConfiguredRoleEmailsAsync(leaveSettings?.ApprovalRoles, organizationId, adminIds);
    }

    private async Task<List<string>> GetEligibleConfiguredRoleEmailsAsync(
        string? approvalRolesRaw,
        int? organizationId,
        List<int>? adminIds = null)
    {
        var approvalRoles = (approvalRolesRaw ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim().ToLower())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct()
            .ToList();

        if (!approvalRoles.Any())
        {
            return new List<string>();
        }

        var matchingRoleIds = await _context.Roles
            .AsNoTracking()
            .Where(r =>
                r.IsActive &&
                (!organizationId.HasValue || r.OrganizationId == null || r.OrganizationId == organizationId.Value) &&
                !string.IsNullOrWhiteSpace(r.Name) &&
                approvalRoles.Contains(r.Name.Trim().ToLower()))
            .Select(r => r.RoleId)
            .ToListAsync();

        var employeesQuery = _context.Employees.AsNoTracking();

        if (organizationId.HasValue && organizationId.Value > 0)
        {
            employeesQuery = employeesQuery.Where(x => x.OrganizationId == organizationId.Value);
        }
        else if (adminIds != null && adminIds.Any())
        {
            employeesQuery = employeesQuery.Where(x => x.AdminId.HasValue && adminIds.Contains(x.AdminId.Value));
        }
        else
        {
            employeesQuery = employeesQuery.Where(x => x.OrganizationId == null);
        }

        var candidateEmployees = await employeesQuery
            .Where(x =>
                !string.IsNullOrWhiteSpace(x.Status) &&
                x.Status.Trim().ToLower() == "active" &&
                (
                    (x.RoleId.HasValue && matchingRoleIds.Contains(x.RoleId.Value)) ||
                    (!string.IsNullOrWhiteSpace(x.RoleName) && approvalRoles.Contains(x.RoleName.Trim().ToLower()))
                ))
            .Select(x => new
            {
                x.Employee_Id,
                x.Email
            })
            .ToListAsync();

        if (!candidateEmployees.Any())
        {
            return new List<string>();
        }

        var authorizedEmployeeIds = await _permissionService.GetEmployeesWithModuleAccessAsync(
            candidateEmployees.Select(x => x.Employee_Id),
            ModuleIds.LeaveManagement);

        return candidateEmployees
            .Where(x => authorizedEmployeeIds.Contains(x.Employee_Id) && IsValidEmail(x.Email))
            .Select(x => x.Email!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IActionResult> ApplyLeave(EmployeeLeaveDto dto, ClaimsPrincipal user)

    {

        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

        var employee = await _context.Employees

            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

        if (employee == null)

            return new BadRequestObjectResult(new { message = "Employee not found" });

        // ============================================================
        // Employee Details for Leave Email
        // ============================================================

        // Get employee designation
        var personalInfo = await _context.EmployeePersonalInfos
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.Employee_Id == employee.Employee_Id);

        var designation = personalInfo?.Designation ?? "Not Specified";


        // Get project name
        var projectName = await _context.TeamMembers
            .AsNoTracking()
            .Where(tm => tm.EmployeeId == employee.Employee_Id)
            .Join(
                _context.Teams,
                tm => tm.TeamId,
                t => t.Id,
                (tm, t) => t.ProjectId)
            .Join(
                _context.Projects,
                projectId => projectId,
                p => p.Id,
                (projectId, p) => p.Project_Name)
            .FirstOrDefaultAsync();

        projectName ??= "Not Assigned";


        // Get probation status
        DateTime joiningDate = employee.JoiningDate.Date;
        DateTime probationEndDate = joiningDate.AddMonths(6);

        bool probationCompleted =
            DateTime.Today >= probationEndDate;

        string probationStatus =
            probationCompleted
                ? "Completed"
                : "Not Completed";
        // Attachment validation
        if (dto.Attachment != null)
        {
            var allowedExtensions = new[]
            {
        ".pdf",
        ".jpg",
        ".jpeg",
        ".png",
        ".webp"
    };

            var extension =
                Path.GetExtension(dto.Attachment.FileName)
                    .ToLowerInvariant();

            if (!allowedExtensions.Contains(extension))
            {
                return new BadRequestObjectResult(new
                {
                    message = "Only PDF and image files are allowed."
                });
            }

            // Maximum file size = 5 MB
            if (dto.Attachment.Length > 5 * 1024 * 1024)
            {
                return new BadRequestObjectResult(new
                {
                    message = "Attachment size cannot exceed 5 MB."
                });
            }
        }

        var fromDate = dto.FromDate.Date;
        var toDate = dto.ToDate.Date;
        // Preserve the employee's complete submitted reason
        // and convert line breaks for HTML email display.
        var formattedReason = (dto.Reason ?? string.Empty)
            .Replace("\r\n", "<br/>")
            .Replace("\n", "<br/>");
        var returnReason = $@"Dear Sir/Madam,

I hope you are doing well.

{dto.Reason}

I kindly request you to consider and approve my leave application.

Thank you for your time and consideration.

Regards,
{employee.Name}
Employee ID: {employee.Employee_Id}";

        var today = DateTime.Today;

        // 1. From Date cannot be after To Date
        if (fromDate > toDate)
        {
            return new BadRequestObjectResult(new
            {
                message = "From date cannot be greater than To date"
            });
        }

        // 2. Do not allow previous dates
        if (fromDate < today)
        {
            return new BadRequestObjectResult(new
            {
                message = "Leave cannot be applied for previous dates."
            });
        }

        var alreadyApplied = await _context.EmployeeLeaves

            .AsNoTracking()

            .AnyAsync(l =>

                l.EmployeeId == employee.Employee_Id &&

                l.Status != "Rejected" &&

                l.Status != "Cancelled" &&

                fromDate <= l.ToDate.Date &&

                toDate >= l.FromDate.Date

            );

        if (alreadyApplied)

            return new BadRequestObjectResult(new

            {

                message = "You already applied leave for this date"

            });

        int workingDays = await CalculateWorkingDays(
     fromDate,
     toDate);

        if (workingDays == 0)
        {
            return new BadRequestObjectResult(new
            {
                message = "Leave cannot be applied for weekends or holidays."
            });
        }

        var approvalToken = Guid.NewGuid().ToString();
        string? attachmentFileName = null;
        string? attachmentPath = null;
        string? attachmentPhysicalPath = null;


        if (dto.Attachment != null && dto.Attachment.Length > 0)
        {
            var uploadFolder = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                "uploads",
                "leave-attachments"
            );


            if (!Directory.Exists(uploadFolder))
                Directory.CreateDirectory(uploadFolder);

            var extension =
                Path.GetExtension(dto.Attachment.FileName)
                    .ToLowerInvariant();

            var uniqueFileName =
                $"{Guid.NewGuid()}{extension}";

            var physicalPath =
                Path.Combine(uploadFolder, uniqueFileName);

            using (var stream = new FileStream(
                physicalPath,
                FileMode.Create))
            {
                await dto.Attachment.CopyToAsync(stream);
            }

            attachmentFileName = Path.GetFileName(dto.Attachment.FileName);

            attachmentPath =
                $"/uploads/leave-attachments/{uniqueFileName}";
            attachmentPhysicalPath = physicalPath;
        }

        var leave = new EmployeeLeave
        {
            OrganizationId = employee.OrganizationId ?? CurrentUserHelper.GetOrganizationId(user),
            EmployeeId = employee.Employee_Id,
            EmployeeName = employee.Name,
            LeaveType = dto.LeaveType,
            RequestedType = "Leave",
            ApprovedType = null,
            ApprovalRemarks = null,
            FromDate = fromDate,
            ToDate = toDate,
            Reason = returnReason,
            Status = "Pending",
            ManagerStatus = "Pending",
            HRStatus = "Pending",
            ApprovalToken = approvalToken,
            AttachmentFileName = attachmentFileName,
            AttachmentPath = attachmentPath,
            CreatedAt = DateTime.UtcNow
        };

        await _context.EmployeeLeaves.AddAsync(leave);
        await _context.SaveChangesAsync();

        var (tenantOrgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
        var targetOrgId = employee.OrganizationId ?? tenantOrgId;
        var leaveSettings = GetLeaveSettings(targetOrgId);

        var internalEmails = await GetLeaveNotificationRecipientsAsync(leaveSettings, targetOrgId, adminIds);

        var externalEmails = leaveSettings.ExternalEmails?
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(IsValidEmail)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? new List<string>();

        string baseUrl = "https://peoplehrsync.com";
        var notification = GetNotificationSettings(targetOrgId);

        if (!notification.EnableEmailNotifications ||
            !notification.EnableLeaveEmails)
        {
            _context.AdminNotifications.Add(new AdminNotification
            {
                Title = "Leave Request",
                Message = $"{employee.Name} applied for leave",
                UserRole = "Manager",
                IsRead = false,
                CreatedAt = DateTime.UtcNow,
                OrganizationId = employee.OrganizationId
            });

            await _context.SaveChangesAsync();
            return new OkObjectResult(new
            {
                message = "Leave applied successfully",
                employeeName = employee.Name,
                employeeId = employee.Employee_Id,
                designation = designation,
                projectName = projectName,
                probationStatus = probationStatus,
                leaveType = dto.LeaveType,
                fromDate = fromDate,
                toDate = toDate,
                reason = returnReason
            });
        }

        foreach (var recipientEmail in internalEmails)
        {
            try
            {
                await _emailService.SendEmailWithAttachment(
     recipientEmail,
     $"Leave Approval Request - {employee.Name} ({employee.Employee_Id}) - #{leave.Id}",
     $@"
<html>
<body style='font-family:Calibri,Arial,sans-serif;font-size:14px;color:#333;'>

<p>Dear Sir/Madam,</p>

<p>
I hope you are doing well.
</p>

<p>
This is to inform you that <b>{employee.Name}</b>
(Employee ID: <b>{employee.Employee_Id}</b>) has submitted a leave application
for the period from <b>{fromDate:dd-MMM-yyyy}</b>
to <b>{toDate:dd-MMM-yyyy}</b>.
</p>

<p>
<b>Reason for Leave:</b>
</p>

<div style='margin-left:20px;'>
{formattedReason}
</div>

<p>
I kindly request you to review the leave application and
consider the request for approval.
</p>

<p>
Thank you for your time and consideration.
</p>

<p>
Regards,<br/>
<b>{employee.Name}</b><br/>
Employee ID: {employee.Employee_Id}
</p>

<hr/>

<h3>Leave Application Details</h3>

<table border='1'
       cellpadding='8'
       cellspacing='0'
       style='border-collapse:collapse;width:100%;'>

<tr>
    <td><b>Employee Name</b></td>
    <td>{employee.Name}</td>
</tr>

<tr>
    <td><b>Employee ID</b></td>
    <td>{employee.Employee_Id}</td>
</tr>

<tr>
    <td><b>Designation</b></td>
    <td>{designation}</td>
</tr>

<tr>
    <td><b>Project Name</b></td>
    <td>{projectName}</td>
</tr>

<tr>
    <td><b>Probation Status</b></td>
    <td>{probationStatus}</td>
</tr>

<tr>
    <td><b>Leave Type</b></td>
    <td>{dto.LeaveType}</td>
</tr>

<tr>
    <td><b>From Date</b></td>
    <td>{fromDate:dd-MMM-yyyy}</td>
</tr>

<tr>
    <td><b>To Date</b></td>
    <td>{toDate:dd-MMM-yyyy}</td>
</tr>

<tr>
    <td><b>Applied On</b></td>
    <td>{leave.CreatedAt.ToLocalTime():dd-MMM-yyyy hh:mm:ss tt}</td>
</tr>

</table>

<br/>

<p>
Please log in to the EMS application using the link below:
</p>

<p>
<a href='https://hrms.pirnav.com/login' target='_blank'>
EMS Login Portal
</a>
</p>

<p>
After logging in, navigate to:
<br/>
<b>Leave Management → Pending Requests</b>
</p>

<p>
Please review the application and take the necessary action.
</p>

<p>
Thank you for your time and consideration.
</p>

<p>
Regards,<br/>
<b>PIRNAV EMS</b><br/>
Employee Management System<br/>
Pirnav Software Solutions Pvt. Ltd.
</p>

</body>
</html>",
     attachmentPhysicalPath ?? string.Empty
 );
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send leave notification email to {recipientEmail}: {ex.Message}");
            }
        }

        if (externalEmails != null && externalEmails.Any())
        {
            foreach (var externalEmail in externalEmails)
            {
                // ============================================================
                // APPROVE AS LEAVE URL
                // ============================================================

                var approveAsLeaveLink =
      $"{baseUrl}/api/EmployeeLeave/mail-action?leaveId={leave.Id}&action=ApproveAsLeave&token={approvalToken}&approverEmail={externalEmail}";

                var approveAsWFHLink =
                    $"{baseUrl}/api/EmployeeLeave/mail-action?leaveId={leave.Id}&action=ApproveAsWFH&token={approvalToken}&approverEmail={externalEmail}";

                var rejectLink =
                    $"{baseUrl}/api/EmployeeLeave/mail-action?leaveId={leave.Id}&action=Reject&token={approvalToken}&approverEmail={externalEmail}";
                try
                {
                    await _emailService.SendEmailWithAttachment(
                    externalEmail,
                    $"Leave Approval Required - {employee.Name} - Leave #{leave.Id}",
                    $@"
<html>

<body style='font-family:Calibri,Arial,sans-serif;font-size:14px;color:#333;'>

<p>Dear Sir/Madam,</p>

<p>
I hope you are doing well.
</p>

<p>
This is to inform you that <b>{employee.Name}</b>
(Employee ID: <b>{employee.Employee_Id}</b>) has submitted a leave application
for the period from <b>{fromDate:dd-MMM-yyyy}</b>
to <b>{toDate:dd-MMM-yyyy}</b>.
</p>

<p>
<b>Reason for Leave:</b>
</p>

<div style='margin-left:20px;'>
{formattedReason}
</div>

<p>
I kindly request you to review the leave application and
consider the request for approval.
</p>

<p>
Thank you for your time and consideration.
</p>

<p>
Regards,<br/>
<b>{employee.Name}</b><br/>
Employee ID: {employee.Employee_Id}
</p>

<hr/>

<h3>Leave Application Details</h3>

<table border='1'
       cellpadding='8'
       cellspacing='0'
       style='border-collapse:collapse;width:100%;'>

<tr>
    <td><b>Employee Name</b></td>
    <td>{employee.Name}</td>
</tr>

<tr>
    <td><b>Employee ID</b></td>
    <td>{employee.Employee_Id}</td>
</tr>

<tr>
    <td><b>Leave Type</b></td>
    <td>{dto.LeaveType}</td>
</tr>

<tr>
    <td><b>From Date</b></td>
    <td>{fromDate:dd-MMM-yyyy}</td>
</tr>

<tr>
    <td><b>To Date</b></td>
    <td>{toDate:dd-MMM-yyyy}</td>
</tr>

<tr>
    <td><b>Applied On</b></td>
    <td>{leave.CreatedAt.ToLocalTime():dd-MMM-yyyy hh:mm:ss tt}</td>
</tr>

</table>

<br/>

<p>
Please review the leave application and select the appropriate action below:
</p>

<br/>

<a href='{approveAsLeaveLink}'
style='background-color:green;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;margin-right:10px;display:inline-block;'>
Approve as Leave
</a>

<a href='{approveAsWFHLink}'
style='background-color:#007bff;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;margin-right:10px;display:inline-block;'>
Approve as WFH
</a>

<a href='{rejectLink}'
style='background-color:red;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;display:inline-block;'>
Reject
</a>

<br/>
<br/>

<p>
After selecting the appropriate option, the leave application
will be updated accordingly in the EMS application.
</p>

<p>
Thank you for your time and consideration.
</p>

<p>
Regards,<br/>
<b>PIRNAV EMS</b><br/>
Employee Management System<br/>
Pirnav Software Solutions Pvt. Ltd.
</p>

</body>

</html>",
                    attachmentPhysicalPath ?? string.Empty
                );
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to send external leave notification email to {externalEmail}: {ex.Message}");
                }
            }
        }

        _context.AdminNotifications.Add(new AdminNotification
        {
            Title = "Leave Request",

            Message = $"{employee.Name} applied for leave",

            UserRole = "Manager",

            IsRead = false,

            CreatedAt = DateTime.UtcNow,

            OrganizationId = employee.OrganizationId
        });

        await _context.SaveChangesAsync();

        return new OkObjectResult(new
        {
            message = "Leave applied successfully"
        });
    }


    private async Task UpdateAttendanceForApprovedLeave(
    EmployeeLeave leave,
    int paidLeaveDays,
    int lopDays)
    {
        var currentDate = leave.FromDate.Date;

        while (currentDate <= leave.ToDate.Date)
        {
            // Skip weekends
            if (currentDate.DayOfWeek == DayOfWeek.Saturday ||
                currentDate.DayOfWeek == DayOfWeek.Sunday)
            {
                currentDate = currentDate.AddDays(1);
                continue;
            }

            // Skip holidays
            var isHoliday = await _context.Holidays
                .AnyAsync(h => h.Holiday_Date.Date == currentDate);

            if (isHoliday)
            {
                currentDate = currentDate.AddDays(1);
                continue;
            }

            var attendance = await _context.Attendance
                .FirstOrDefaultAsync(a =>
                    a.Employee_Id == leave.EmployeeId &&
                    a.Attendance_Date.Date == currentDate);

            if (attendance == null)
            {
                attendance = new Attendance
                {
                    Employee_Id = leave.EmployeeId,
                    Attendance_Date = currentDate
                };

                _context.Attendance.Add(attendance);
            }

            if (paidLeaveDays > 0)
            {
                attendance.Status = "OL";
                paidLeaveDays--;
            }
            else if (lopDays > 0)
            {
                attendance.Status = "LOP";
                lopDays--;
            }

            currentDate = currentDate.AddDays(1);
        }

        await _context.SaveChangesAsync();
    }

    private async Task UpdateAttendanceForApprovedWFH(
    EmployeeLeave leave)
    {
        var currentDate = leave.FromDate.Date;

        while (currentDate <= leave.ToDate.Date)
        {
            // Skip Saturday and Sunday
            if (currentDate.DayOfWeek == DayOfWeek.Saturday ||
                currentDate.DayOfWeek == DayOfWeek.Sunday)
            {
                currentDate = currentDate.AddDays(1);
                continue;
            }

            // Skip holidays
            var isHoliday = await _context.Holidays
                .AnyAsync(h => h.Holiday_Date.Date == currentDate);

            if (isHoliday)
            {
                currentDate = currentDate.AddDays(1);
                continue;
            }

            var attendance = await _context.Attendance
                .FirstOrDefaultAsync(a =>
                    a.Employee_Id == leave.EmployeeId &&
                    a.Attendance_Date.Date == currentDate);

            if (attendance == null)
            {
                attendance = new Attendance
                {
                    Employee_Id = leave.EmployeeId,
                    Attendance_Date = currentDate
                };

                _context.Attendance.Add(attendance);
            }

            // Final approved type is WFH
            attendance.Status = "WFH";

            currentDate = currentDate.AddDays(1);
        }

        await _context.SaveChangesAsync();
    }

    public async Task<IActionResult> UpdateStatus(
     LeaveApprovalDto dto,
     ClaimsPrincipal user)
    {
        var leave = await _context.EmployeeLeaves
    .FirstOrDefaultAsync(x => x.Id == dto.RequestId);

        if (leave == null)
            return new NotFoundObjectResult("Leave not found");

        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
        if (orgId.HasValue && leave.OrganizationId.HasValue && leave.OrganizationId.Value != orgId.Value)
        {
            return new NotFoundObjectResult("Leave not found");
        }
        else if (adminIds != null && adminIds.Any() && !string.IsNullOrWhiteSpace(leave.EmployeeId))
        {
            var isMember = await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
                .AnyAsync(e => e.Employee_Id == leave.EmployeeId);
            if (!isMember) return new NotFoundObjectResult("Leave not found");
        }

        if (leave.Status != null &&
            leave.Status.StartsWith("Approved"))
        {
            return new BadRequestObjectResult("Already approved");
        }

        if (leave.Status == "Rejected")
        {
            return new BadRequestObjectResult("Already rejected");
        }

        if (dto.Decision != "ApproveAsLeave" &&
            dto.Decision != "ApproveAsWFH" &&
            dto.Decision != "Reject")
        {
            return new BadRequestObjectResult(
                "Invalid approval decision.");
        }

        // Existing approver identification continues below...
        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

        string approverName = "";

        // ----------------------------------------------------
        // First check Employees
        // ----------------------------------------------------

        var loggedInEmployee = await _context.Employees
            .FirstOrDefaultAsync(x => x.Email.ToLower() == email);

        if (loggedInEmployee != null)
        {
            approverName = loggedInEmployee.Name;
        }
        else
        {
            // ------------------------------------------------
            // If not an employee, check Admins table
            // ------------------------------------------------

            var admin = await _context.Admins
                .FirstOrDefaultAsync(x => x.Email.ToLower() == email);

            if (admin == null)
                return new UnauthorizedObjectResult("User not found");

            // If Admin table has Name column
            // approverName = admin.Name;

            // Otherwise use email
            approverName = admin.Email?
     .Split('@')[0]
     .Trim();
        }

        // Take only first name
        approverName = approverName
            .Trim()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? approverName;
        //var role = loggedInUser.RoleName?.Trim();

        ////if (!string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase) &&
        ////    !string.Equals(role, "HR", StringComparison.OrdinalIgnoreCase))
        ////{
        ////    return new BadRequestObjectResult(
        ////        "Only Manager or HR can approve leave");
        ////}
        //Console.WriteLine($"Original Name = {approver.Name}");
        //Console.WriteLine($"First Name = {approverName}");

        //// Save approver details


        leave.ApprovedBy = approverName;
        leave.ApprovedOn = DateTime.UtcNow;

        leave.ApprovalRemarks = dto.ApprovalRemark;
        //if (string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase))
        //{
        //    leave.ManagerStatus = status;
        //}

        //if (string.Equals(role, "HR", StringComparison.OrdinalIgnoreCase))
        //{
        //    leave.HRStatus = status;
        //}
        var employee = await _context.Employees
    .FirstOrDefaultAsync(x => x.Employee_Id == leave.EmployeeId);
        if (dto.Decision == "ApproveAsLeave")
        {
            leave.Status = $"Approved By {approverName}";
            leave.ApprovedType = "Leave";
            leave.LeaveType = leave.ApprovedType;
            if (employee == null)
            {
                return new BadRequestObjectResult(
                    "Employee not found.");
            }

            DateTime joiningDate = employee.JoiningDate.Date;

            // 6 months probation
            DateTime probationEndDate = joiningDate.AddMonths(6);


            // =====================================================
            // CASE 1: ENTIRE LEAVE IS DURING PROBATION
            // =====================================================

            if (leave.ToDate.Date < probationEndDate)
            {
                int lopDays = await CalculateLeaveDaysForProbation(
                    leave.FromDate,
                    leave.ToDate);

                leave.PaidLeaveDays = 0;
                leave.LOPDays = lopDays;

                await UpdateAttendanceForApprovedLeave(
                    leave,
                    0,
                    lopDays);
            }

            // =====================================================
            // CASE 2: LEAVE CROSSES PROBATION END DATE
            // Example:
            // Probation ends Aug 10
            // Leave Aug 8 - Aug 12
            // Aug 8-9 = LOP
            // Aug 10-12 = normal leave policy
            // =====================================================

            else if (leave.FromDate.Date < probationEndDate &&
                     leave.ToDate.Date >= probationEndDate)
            {
                DateTime probationLeaveEnd =
                    probationEndDate.AddDays(-1);

                int probationLopDays =
                    await CalculateLeaveDaysForProbation(
                        leave.FromDate,
                        probationLeaveEnd);

                // Normal leave starts from probation completion date
                var originalFromDate = leave.FromDate;

                leave.FromDate = probationEndDate;

                var result =
                    await _leaveBalanceService.ApproveLeaveAsync(leave);

                // Restore original leave date
                leave.FromDate = originalFromDate;

                leave.PaidLeaveDays =
                    result.PaidLeaves;

                leave.LOPDays =
                    probationLopDays + result.LopDays;

                // We will handle attendance separately below
                await UpdateProbationCrossingLeaveAttendance(
                    leave,
                    probationEndDate,
                    result.PaidLeaves,
                    result.LopDays);
            }

            // =====================================================
            // CASE 3: PROBATION ALREADY COMPLETED
            // Existing logic
            // =====================================================

            else
            {
                var result =
                    await _leaveBalanceService.ApproveLeaveAsync(leave);

                leave.PaidLeaveDays =
                    result.PaidLeaves;

                leave.LOPDays =
                    result.LopDays;

                await UpdateAttendanceForApprovedLeave(
                    leave,
                    result.PaidLeaves,
                    result.LopDays);
            }


            // Continue your existing notification code here...
            _context.UserNotifications.Add(new UserNotification
            {
                Employee_Id = leave.EmployeeId,
                Title = "Leave Approved",
                Message = $"Your leave request has been approved by {approverName}.",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            // Fixed email addresses
            var targetOrgId = leave.OrganizationId ?? employee?.OrganizationId ?? orgId;
            var leaveSettings = GetLeaveSettings(targetOrgId);

            var emailList = leaveSettings.ExternalEmails?
                .Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(IsValidEmail)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? new List<string>();

            // Fetch eligible employees belonging to configured roles with effective Leave Management permission (ModuleId = 60)
            var roleEmails = await GetLeaveNotificationRecipientsAsync(leaveSettings, targetOrgId, adminIds);

            // Add role emails
            emailList.AddRange(roleEmails);

            // Add employee email
            if (employee != null && IsValidEmail(employee.Email))
            {
                emailList.Add(employee.Email!.Trim());
            }

            // Remove duplicate email IDs
            emailList = emailList
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string body = $@"
<h3>Leave Request Approved</h3>

<p>Dear Team,</p>

<p>The following leave request has been approved.</p>

<table border='1' cellpadding='8' cellspacing='0' style='border-collapse:collapse;'>
    <tr>
        <td><b>Employee Name</b></td>
        <td>{leave.EmployeeName}</td>
    </tr>
    <tr>
        <td><b>Employee ID</b></td>
        <td>{leave.EmployeeId}</td>
    </tr>
    <tr>
        <td><b>Leave Type</b></td>
        <td>{leave.LeaveType}</td>
    </tr>
    <tr>
        <td><b>From Date</b></td>
        <td>{leave.FromDate:dd-MMM-yyyy}</td>
    </tr>
    <tr>
        <td><b>To Date</b></td>
        <td>{leave.ToDate:dd-MMM-yyyy}</td>
    </tr>
    <tr>
        <td><b>Reason</b></td>
        <td>{leave.Reason}</td>
    </tr>
    <tr>
        <td><b>Approved By</b></td>
        <td>{approverName}</td>
    </tr>
    <tr>
        <td><b>Approved On</b></td>
        <td>{DateTime.Now:dd-MMM-yyyy hh:mm tt}</td>
    </tr>
</table>

<br/>

<p>Regards,<br/>EMS Team</p>";

            // Send email to everyone

            var notification = GetNotificationSettings(targetOrgId);

            if (notification.EnableEmailNotifications &&
                notification.EnableLeaveEmails)
            {

                foreach (var mail in emailList)
                {
                    try
                    {
                        await _emailService.SendEmailAsync(
                            mail,
                            "Leave Approved",
                            body);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Failed to send email to {mail}: {ex.Message}");
                    }
                }
            }

            //await RecalculateLeaveBalance(leave.EmployeeId);

            return new OkObjectResult($"Leave approved by {approverName}");
        }
        else if (dto.Decision == "ApproveAsWFH")
        {
            leave.Status = $"Approved As WFH By {approverName}";
            leave.ApprovedType = "WFH";
            leave.LeaveType = leave.ApprovedType;

            await UpdateAttendanceForApprovedWFH(leave);

            _context.UserNotifications.Add(new UserNotification
            {
                Employee_Id = leave.EmployeeId,
                Title = "Work From Home Approved",
                Message = $"Your request has been approved as Work From Home by {approverName}.",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            return new OkObjectResult(
                $"Request approved as Work From Home by {approverName}");
        }
        else
        {
            // ============================================================
            // 3. REJECT LEAVE
            // ============================================================

            if (string.IsNullOrWhiteSpace(dto.ApprovalRemark))
            {
                return new BadRequestObjectResult(new
                {
                    message = "Please provide a reason for rejecting the leave."
                });
            }

            leave.Status = $"Rejected By {approverName}";
            leave.ApprovalRemarks = dto.ApprovalRemark.Trim();
            leave.ApprovedBy = approverName;
            leave.ApprovedOn = DateTime.UtcNow;
            leave.ApprovedType = null;

            await _context.SaveChangesAsync();

            // Fixed email addresses
            var targetOrgId = leave.OrganizationId ?? employee?.OrganizationId ?? orgId;
            var leaveSettings = GetLeaveSettings(targetOrgId);

            var emailList = leaveSettings.ExternalEmails?
                .Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(IsValidEmail)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? new List<string>();

            // Fetch eligible employees belonging to configured roles with effective Leave Management permission (ModuleId = 60)
            var roleEmails = await GetLeaveNotificationRecipientsAsync(leaveSettings, targetOrgId, adminIds);

            emailList.AddRange(roleEmails);

            // Add employee email
            if (employee != null &&
                IsValidEmail(employee.Email))
            {
                emailList.Add(employee.Email!.Trim());
            }

            emailList = emailList
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string body = $@"
<h3>Leave Request Rejected</h3>

<p>Dear Team,</p>

<p>The following leave request has been rejected.</p>

<table border='1'
       cellpadding='8'
       cellspacing='0'
       style='border-collapse:collapse;'>

<tr>
<td><b>Employee Name</b></td>
<td>{leave.EmployeeName}</td>
</tr>

<tr>
<td><b>Employee ID</b></td>
<td>{leave.EmployeeId}</td>
</tr>

<tr>
<td><b>Leave Type</b></td>
<td>{leave.LeaveType}</td>
</tr>

<tr>
<td><b>From Date</b></td>
<td>{leave.FromDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>To Date</b></td>
<td>{leave.ToDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>Reason</b></td>
<td>{leave.Reason}</td>
</tr>

<tr>
<td><b>Approval Remark</b></td>
<td>{leave.ApprovalRemarks}</td>
</tr>

<tr>
<td><b>Rejected By</b></td>
<td>{approverName}</td>
</tr>

<tr>
<td><b>Rejected On</b></td>
<td>{DateTime.Now:dd-MMM-yyyy hh:mm tt}</td>
</tr>

</table>

<br/>

<p>Regards,<br/>EMS Team</p>";
            var notification = GetNotificationSettings(targetOrgId);

            if (notification.EnableEmailNotifications &&
                notification.EnableLeaveEmails)
            {
                foreach (var mail in emailList)
                {
                    try
                    {
                        await _emailService.SendEmailAsync(
                            mail,
                            "Leave Rejected",
                            body);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(
                            $"Failed to send email to {mail}: {ex.Message}");
                    }
                }
            }

            return new OkObjectResult(
                $"Leave rejected by {approverName}");
        }
    }
    private async Task<int> CalculateLeaveDaysForProbation(
    DateTime fromDate,
    DateTime toDate)
    {
        int lopDays = 0;

        for (DateTime date = fromDate.Date;
             date <= toDate.Date;
             date = date.AddDays(1))
        {
            // Skip weekends
            if (date.DayOfWeek == DayOfWeek.Saturday ||
                date.DayOfWeek == DayOfWeek.Sunday)
            {
                continue;
            }

            // Skip holidays
            bool isHoliday = await _context.Holidays
                .AnyAsync(h =>
                    h.Holiday_Date.Date == date.Date);

            if (isHoliday)
            {
                continue;
            }

            lopDays++;
        }

        return lopDays;
    }

    private async Task UpdateProbationCrossingLeaveAttendance(
    EmployeeLeave leave,
    DateTime probationEndDate,
    int paidLeaveDays,
    int normalLopDays)
    {
        var currentDate = leave.FromDate.Date;

        while (currentDate <= leave.ToDate.Date)
        {
            // Skip weekends
            if (currentDate.DayOfWeek == DayOfWeek.Saturday ||
                currentDate.DayOfWeek == DayOfWeek.Sunday)
            {
                currentDate = currentDate.AddDays(1);
                continue;
            }

            // Skip holidays
            bool isHoliday = await _context.Holidays
                .AnyAsync(h =>
                    h.Holiday_Date.Date == currentDate);

            if (isHoliday)
            {
                currentDate = currentDate.AddDays(1);
                continue;
            }

            var attendance = await _context.Attendance
                .FirstOrDefaultAsync(a =>
                    a.Employee_Id == leave.EmployeeId &&
                    a.Attendance_Date.Date == currentDate);

            if (attendance == null)
            {
                attendance = new Attendance
                {
                    Employee_Id = leave.EmployeeId,
                    Attendance_Date = currentDate
                };

                _context.Attendance.Add(attendance);
            }


            // ==============================================
            // BEFORE PROBATION COMPLETION
            // ==============================================

            if (currentDate < probationEndDate)
            {
                attendance.Status = "LOP";
            }

            // ==============================================
            // AFTER PROBATION COMPLETION
            // ==============================================

            else
            {
                if (paidLeaveDays > 0)
                {
                    attendance.Status = "OL";
                    paidLeaveDays--;
                }
                else if (normalLopDays > 0)
                {
                    attendance.Status = "LOP";
                    normalLopDays--;
                }
            }

            currentDate = currentDate.AddDays(1);
        }

        await _context.SaveChangesAsync();
    }
    public async Task<IActionResult> GetAllLeaves(ClaimsPrincipal user)
    {
        var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync(user);
        var today = DateTime.Today;

        var query = _context.EmployeeLeaves.AsQueryable();
        if (orgId.HasValue && orgId.Value > 0)
        {
            query = query.Where(x => x.OrganizationId == orgId.Value);
        }
        else if (tenantEmployeeIds != null && tenantEmployeeIds.Any())
        {
            query = query.Where(x => tenantEmployeeIds.Contains(x.EmployeeId));
        }
        else
        {
            return new OkObjectResult(new List<object>());
        }

        var leaves = await query
            .OrderByDescending(x =>
                x.Status.StartsWith("Approved") &&
                x.FromDate.Date <= today &&
                x.ToDate.Date >= today)
            .ThenByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id,
                EmployeeId = x.EmployeeId,
                EmployeeName = x.EmployeeName,

                Designation = _context.EmployeePersonalInfos
                    .Where(pi => pi.Employee_Id == x.EmployeeId)
                    .Select(pi => pi.Designation)
                    .FirstOrDefault() ?? "Not Specified",

                ProjectName = _context.TeamMembers
                    .Where(tm => tm.EmployeeId == x.EmployeeId)
                    .Join(
                        _context.Teams,
                        tm => tm.TeamId,
                        t => t.Id,
                        (tm, t) => t.ProjectId)
                    .Join(
                        _context.Projects,
                        projectId => projectId,
                        p => p.Id,
                        (projectId, p) => p.Project_Name)
                    .FirstOrDefault() ?? "Not Assigned",

                ProbationStatus =
                    DateTime.Today >=
                    _context.Employees
                        .Where(e => e.Employee_Id == x.EmployeeId)
                        .Select(e => e.JoiningDate)
                        .FirstOrDefault()
                        .AddMonths(6)
                        ? "Completed"
                        : "Not Completed",

                x.LeaveType,
                x.FromDate,
                x.ToDate,
                x.Reason,
                x.Status,
                x.ApprovedBy,

                AppliedDate = x.CreatedAt,
                ApprovedDate = x.ApprovedOn,

                AttachmentFileName = x.AttachmentFileName,
                AttachmentPath = x.AttachmentPath
            })
            .ToListAsync();

        return new OkObjectResult(leaves);
    }

    public async Task<IActionResult> GetMyLeaves(ClaimsPrincipal user)
    {
        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

        var employee = await _context.Employees
            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

        if (employee == null)
        {
            return new BadRequestObjectResult("Employee not found");
        }

        var today = DateTime.Today;

        var designation = await _context.EmployeePersonalInfos
            .AsNoTracking()
            .Where(x => x.Employee_Id == employee.Employee_Id)
            .Select(x => x.Designation)
            .FirstOrDefaultAsync();

        designation ??= "Not Specified";

        var projectName = await _context.TeamMembers
            .AsNoTracking()
            .Where(tm => tm.EmployeeId == employee.Employee_Id)
            .Join(
                _context.Teams,
                tm => tm.TeamId,
                t => t.Id,
                (tm, t) => t.ProjectId)
            .Join(
                _context.Projects,
                projectId => projectId,
                p => p.Id,
                (projectId, p) => p.Project_Name)
            .FirstOrDefaultAsync();

        projectName ??= "Not Assigned";

        DateTime probationEndDate =
            employee.JoiningDate.Date.AddMonths(6);

        string probationStatus =
            DateTime.Today >= probationEndDate
                ? "Completed"
                : "Not Completed";

        var leaves = await _context.EmployeeLeaves
            .Where(l => l.EmployeeId == employee.Employee_Id)
            .OrderByDescending(l =>
                l.Status.StartsWith("Approved") &&
                l.FromDate.Date <= today &&
                l.ToDate.Date >= today)
            .ThenByDescending(l => l.CreatedAt)
            .Select(l => new
            {
                l.Id,
                EmployeeId = l.EmployeeId,
                EmployeeName = l.EmployeeName,

                Designation = designation,
                ProjectName = projectName,
                ProbationStatus = probationStatus,

                l.LeaveType,
                l.FromDate,
                l.ToDate,
                l.Reason,
                l.Status,
                l.ApprovedBy,
                AppliedDate = l.CreatedAt,
                ApprovedDate = l.ApprovedOn,

                l.AttachmentFileName,
                l.AttachmentPath
            })
            .ToListAsync();

        return new OkObjectResult(leaves);
    }

    //public async Task<IActionResult> GetBalance(ClaimsPrincipal user)

    //{

    //    // STEP 1: GET EMAIL FROM TOKEN

    //    var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

    //    if (string.IsNullOrEmpty(email))

    //        return new UnauthorizedObjectResult("Invalid token");

    //    // STEP 2: GET EMPLOYEE

    //    var employee = await _context.Employees

    //    .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

    //    if (employee == null)

    //        return new BadRequestObjectResult("Employee not found");

    //    // STEP 3: GET LEAVE BALANCE

    //    var balance = await _context.EmployeeLeaveBalances

    //        .FirstOrDefaultAsync(b => b.Employee_Id == employee.Employee_Id);

    //    if (balance == null)

    //    {

    //        balance = new EmployeeLeaveBalance

    //        {

    //            Employee_Id = employee.Employee_Id

    //            // totals will use DB default values

    //        };

    //        _context.EmployeeLeaveBalances.Add(balance);

    //        await _context.SaveChangesAsync();

    //    }

    //    // STEP 4: RETURN DATA

    //    return new OkObjectResult(new

    //    {

    //        Earned = new

    //        {

    //            Total = balance.Earned_Total,

    //            Used = balance.Earned_Used,

    //            Remaining = balance.Earned_Total - balance.Earned_Used

    //        },

    //        Casual = new

    //        {

    //            Total = balance.Casual_Total,

    //            Used = balance.Casual_Used,

    //            Remaining = balance.Casual_Total - balance.Casual_Used

    //        },

    //        Sick = new

    //        {

    //            Total = balance.Sick_Total,

    //            Used = balance.Sick_Used,

    //            Remaining = balance.Sick_Total - balance.Sick_Used

    //        }

    //    });

    //}

    public async Task<IActionResult> GetEmployeeLeaveDetails(string employeeId, ClaimsPrincipal user)
    {
        var isInTenant = await CurrentUserHelper.IsEmployeeInTenantAsync(_context, user, employeeId);
        if (!isInTenant)
            return new NotFoundObjectResult("Employee not found");

        var employee = await _context.Employees
            .FirstOrDefaultAsync(x => x.Employee_Id == employeeId);

        if (employee == null)
            return new NotFoundObjectResult("Employee not found");

        //var balance = await _context.EmployeeLeaveBalances
        //    .FirstOrDefaultAsync(x => x.Employee_Id == employeeId);

        //if (balance == null)
        //{
        //    balance = new EmployeeLeaveBalance
        //    {
        //        Employee_Id = employeeId
        //    };

        //    _context.EmployeeLeaveBalances.Add(balance);
        //    await _context.SaveChangesAsync();
        //}

        var leaveHistory = await _context.EmployeeLeaves
            .Where(x => x.EmployeeId == employeeId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id,
                x.LeaveType,
                x.FromDate,
                x.ToDate,
                x.Reason,
                x.Status,
                x.ApprovedBy,
                x.ApprovedOn,
                x.CreatedAt,
                x.ApprovalRemarks
            })
            .ToListAsync();

        return new OkObjectResult(new
        {
            EmployeeId = employee.Employee_Id,
            EmployeeName = employee.Name,
            Department = employee.Department,
            Email = employee.Email,

            //LeaveBalance = new
            //{
            //    Earned = new
            //    {
            //        Total = balance.Earned_Total,
            //        Used = balance.Earned_Used,
            //        Remaining = balance.Earned_Total - balance.Earned_Used
            //    },

            //    Casual = new
            //    {
            //        Total = balance.Casual_Total,
            //        Used = balance.Casual_Used,
            //        Remaining = balance.Casual_Total - balance.Casual_Used
            //    },

            //    Sick = new
            //    {
            //        Total = balance.Sick_Total,
            //        Used = balance.Sick_Used,
            //        Remaining = balance.Sick_Total - balance.Sick_Used
            //    }
            //},

            TotalLeavesApplied = leaveHistory.Count,

            LeaveHistory = leaveHistory
        });
    }
    public async Task<byte[]> ExportLeavesExcel(ClaimsPrincipal user)
    {
        var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync(user);

        var query = _context.EmployeeLeaves.AsNoTracking();
        if (orgId.HasValue && orgId.Value > 0)
        {
            query = query.Where(l => l.OrganizationId == orgId.Value);
        }
        else if (tenantEmployeeIds != null && tenantEmployeeIds.Any())
        {
            query = query.Where(l => tenantEmployeeIds.Contains(l.EmployeeId));
        }
        else
        {
            query = query.Where(l => false);
        }

        var leaves = await query.ToListAsync();

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Employee Leaves");

        // Headers
        worksheet.Cell(1, 1).Value = "Employee ID";
        worksheet.Cell(1, 2).Value = "Employee Name";
        worksheet.Cell(1, 3).Value = "Leave Type";
        worksheet.Cell(1, 4).Value = "From Date";
        worksheet.Cell(1, 5).Value = "To Date";
        worksheet.Cell(1, 6).Value = "Reason";
        worksheet.Cell(1, 7).Value = "Status";
        worksheet.Cell(1, 8).Value = "Applied On";

        var headerRange = worksheet.Range(1, 1, 1, 8);
        headerRange.Style.Font.Bold = true;

        int row = 2;

        foreach (var leave in leaves)
        {
            worksheet.Cell(row, 1).Value = leave.EmployeeId;
            worksheet.Cell(row, 2).Value = leave.EmployeeName;
            worksheet.Cell(row, 3).Value = leave.LeaveType;
            worksheet.Cell(row, 4).Value = leave.FromDate;
            worksheet.Cell(row, 5).Value = leave.ToDate;
            worksheet.Cell(row, 6).Value = leave.Reason;
            worksheet.Cell(row, 7).Value = leave.Status;
            worksheet.Cell(row, 8).Value = leave.CreatedAt;

            row++;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }



    public async Task<IActionResult> Delete(int id, ClaimsPrincipal user)
    {
        var leave = await _context.EmployeeLeaves.FindAsync(id);

        if (leave == null)
            return new NotFoundObjectResult("Leave not found");

        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
        if (orgId.HasValue && leave.OrganizationId.HasValue && leave.OrganizationId.Value != orgId.Value)
        {
            return new NotFoundObjectResult("Leave not found");
        }
        else if (adminIds != null && adminIds.Any() && !string.IsNullOrWhiteSpace(leave.EmployeeId))
        {
            var isMember = await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
                .AnyAsync(e => e.Employee_Id == leave.EmployeeId);
            if (!isMember) return new NotFoundObjectResult("Leave not found");
        }

        _context.EmployeeLeaves.Remove(leave);

        await _context.SaveChangesAsync();

        return new OkObjectResult("Leave deleted");
    }
    public async Task<IActionResult> CancelLeave(int id, ClaimsPrincipal user)
    {
        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

        var employee = await _context.Employees
            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

        if (employee == null)
            return new BadRequestObjectResult("Employee not found");

        var leave = await _context.EmployeeLeaves
            .FirstOrDefaultAsync(l => l.Id == id &&
                                      l.EmployeeId == employee.Employee_Id);

        if (leave == null)
            return new NotFoundObjectResult("Leave not found");

        // Already cancelled
        if (leave.Status != null &&
            leave.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
        {
            return new BadRequestObjectResult("Leave is already cancelled.");
        }

        // Already rejected
        if (leave.Status != null &&
            leave.Status.StartsWith("Rejected", StringComparison.OrdinalIgnoreCase))
        {
            return new BadRequestObjectResult("Rejected leave cannot be cancelled.");
        }

        // Already approved
        if (leave.Status != null &&
            leave.Status.StartsWith("Approved", StringComparison.OrdinalIgnoreCase))
        {
            return new BadRequestObjectResult("Approved leave cannot be cancelled.");
        }

        // Only pending leave can be cancelled
        leave.Status = "Cancelled";
        leave.ManagerStatus = "Cancelled";
        leave.HRStatus = "Cancelled";
        leave.ApprovedBy = null;
        leave.ApprovedOn = null;
        leave.PaidLeaveDays = 0;
        leave.LOPDays = 0;

        await _context.SaveChangesAsync();

        return new OkObjectResult("Leave cancelled successfully.");
    }
    private async Task<int> CalculateWorkingDays(DateTime fromDate, DateTime toDate)
    {
        int days = 0;

        for (var date = fromDate.Date; date <= toDate.Date; date = date.AddDays(1))
        {
            if (date.DayOfWeek == DayOfWeek.Saturday ||
                date.DayOfWeek == DayOfWeek.Sunday)
                continue;

            var isHoliday = await _context.Holidays
                .AnyAsync(h => h.Holiday_Date.Date == date.Date);

            if (isHoliday)
                continue;

            days++;
        }

        return days;
    }

    private async Task<int> CalculateSandwichLeaveDays(
    string employeeId,
    DateTime fromDate,
    DateTime toDate)
    {
        // CASE 1:
        // Count ALL days inside the selected leave range
        // (including weekends and holidays)

        int leaveDays = (toDate.Date - fromDate.Date).Days + 1;

        // CASE 2:
        // Check previous approved leave
        var previousLeave = await _context.EmployeeLeaves
            .Where(x =>
                x.EmployeeId == employeeId &&
              x.Status.StartsWith("Approved") &&
                x.ToDate.Date < fromDate.Date)
            .OrderByDescending(x => x.ToDate)
            .FirstOrDefaultAsync();

        if (previousLeave != null)
        {
            var gapStart = previousLeave.ToDate.Date.AddDays(1);
            var gapEnd = fromDate.Date.AddDays(-1);

            if (gapStart <= gapEnd)
            {
                bool sandwichGap = true;

                for (var d = gapStart; d <= gapEnd; d = d.AddDays(1))
                {
                    bool isWeekend =
                        d.DayOfWeek == DayOfWeek.Saturday ||
                        d.DayOfWeek == DayOfWeek.Sunday;

                    bool isHoliday = await _context.Holidays
                        .AnyAsync(h => h.Holiday_Date.Date == d.Date);

                    if (!isWeekend && !isHoliday)
                    {
                        sandwichGap = false;
                        break;
                    }
                }

                if (sandwichGap)
                {
                    leaveDays += (gapEnd - gapStart).Days + 1;
                }
            }
        }

        // CASE 3:
        // Check next approved leave
        var nextLeave = await _context.EmployeeLeaves
            .Where(x =>
                x.EmployeeId == employeeId &&
               x.Status.StartsWith("Approved") &&
                x.FromDate.Date > toDate.Date)
            .OrderBy(x => x.FromDate)
            .FirstOrDefaultAsync();

        if (nextLeave != null)
        {
            var gapStart = toDate.Date.AddDays(1);
            var gapEnd = nextLeave.FromDate.Date.AddDays(-1);

            if (gapStart <= gapEnd)
            {
                bool sandwichGap = true;

                for (var d = gapStart; d <= gapEnd; d = d.AddDays(1))
                {
                    bool isWeekend =
                        d.DayOfWeek == DayOfWeek.Saturday ||
                        d.DayOfWeek == DayOfWeek.Sunday;

                    bool isHoliday = await _context.Holidays
                        .AnyAsync(h => h.Holiday_Date.Date == d.Date);

                    if (!isWeekend && !isHoliday)
                    {
                        sandwichGap = false;
                        break;
                    }
                }

                if (sandwichGap)
                {
                    leaveDays += (gapEnd - gapStart).Days + 1;
                }
            }
        }

        return leaveDays;
    }
    //private async Task RecalculateLeaveBalance(string employeeId)
    //{
    //    var balance = await _context.EmployeeLeaveBalances
    //        .FirstOrDefaultAsync(x => x.Employee_Id == employeeId);

    //    if (balance == null)
    //        return;

    //    balance.Casual_Used = 0;
    //    balance.Sick_Used = 0;
    //    balance.Earned_Used = 0;

    //    var approvedLeaves = await _context.EmployeeLeaves
    //        .Where(x =>
    //            x.EmployeeId == employeeId &&
    //            x.Status.StartsWith("Approved"))
    //        .ToListAsync();

    //    foreach (var leave in approvedLeaves)
    //    {
    //        int days = await CalculateSandwichLeaveDays(
    //            employeeId,
    //            leave.FromDate,
    //            leave.ToDate);

    //        switch (leave.LeaveType?.Trim().ToLower())
    //        {
    //            case "casual":
    //                balance.Casual_Used += days;
    //                break;

    //            case "sick":
    //                balance.Sick_Used += days;
    //                break;

    //            case "earned":
    //            case "earned leave":
    //                balance.Earned_Used += days;
    //                break;
    //        }
    //    }

    //    await _context.SaveChangesAsync();
    //}
    public async Task<IActionResult> ApplyWFH(
      WorkFromHomeDto dto,
      ClaimsPrincipal user)
    {
        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

        var employee = await _context.Employees
            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

        if (employee == null)
        {
            return new BadRequestObjectResult(new
            {
                message = "Employee not found"
            });

        }
        var personalInfo = await _context.EmployeePersonalInfos
    .AsNoTracking()
    .FirstOrDefaultAsync(x =>
        x.Employee_Id == employee.Employee_Id);

        var designation = personalInfo?.Designation ?? "Not Specified";

        // Get project name
        var projectName = await _context.TeamMembers
            .AsNoTracking()
            .Where(tm => tm.EmployeeId == employee.Employee_Id)
            .Join(
                _context.Teams,
                tm => tm.TeamId,
                t => t.Id,
                (tm, t) => t.ProjectId)
            .Join(
                _context.Projects,
                projectId => projectId,
                p => p.Id,
                (projectId, p) => p.Project_Name)
            .FirstOrDefaultAsync();

        projectName ??= "Not Assigned";

        // Get probation status
        DateTime joiningDate = employee.JoiningDate.Date;
        DateTime probationEndDate = joiningDate.AddMonths(6);

        bool probationCompleted =
            DateTime.Today >= probationEndDate;

        string probationStatus =
            probationCompleted
                ? "Completed"
                : "Not Completed";
        // Attachment validation
        if (dto.Attachment != null)
        {
            var allowedExtensions = new[]
            {
        ".pdf",
        ".jpg",
        ".jpeg",
        ".png",
        ".webp"
    };

            var extension =
                Path.GetExtension(dto.Attachment.FileName)
                    .ToLowerInvariant();

            if (!allowedExtensions.Contains(extension))
            {
                return new BadRequestObjectResult(new
                {
                    message = "Only PDF and image files are allowed."
                });
            }

            // Maximum file size = 5 MB
            if (dto.Attachment.Length > 5 * 1024 * 1024)
            {
                return new BadRequestObjectResult(new
                {
                    message = "Attachment size cannot exceed 5 MB."
                });
            }
        }
        string? attachmentFileName = null;
        string? attachmentPath = null;
        string? attachmentPhysicalPath = null;

        if (dto.Attachment != null && dto.Attachment.Length > 0)
        {
            var uploadFolder = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                "uploads",
                "leave-attachments"
            );

            if (!Directory.Exists(uploadFolder))
                Directory.CreateDirectory(uploadFolder);

            var extension =
                Path.GetExtension(dto.Attachment.FileName)
                    .ToLowerInvariant();

            var uniqueFileName =
                $"{Guid.NewGuid()}{extension}";

            var physicalPath =
                Path.Combine(uploadFolder, uniqueFileName);

            using (var stream = new FileStream(
                physicalPath,
                FileMode.Create))
            {
                await dto.Attachment.CopyToAsync(stream);
            }

            attachmentFileName =
                Path.GetFileName(dto.Attachment.FileName);

            attachmentPath =
                $"/uploads/leave-attachments/{uniqueFileName}";
            attachmentPhysicalPath = physicalPath;
        }

        var fromDate = dto.FromDate.Date;
        var toDate = dto.ToDate.Date;
        var formattedReason = (dto.Reason ?? string.Empty)
    .Replace("\r\n", "<br/>")
    .Replace("\n", "<br/>");
        var returnReason = $@"Dear Sir/Madam,

I hope you are doing well.

{dto.Reason}

I kindly request you to consider and approve my Work From Home application.

Thank you for your time and consideration.

Regards,
{employee.Name}
Employee ID: {employee.Employee_Id}";

        if (fromDate > toDate)
        {
            return new BadRequestObjectResult(new
            {
                message = "From Date cannot be greater than To Date."
            });
        }

        if (fromDate < DateTime.Today)
        {
            return new BadRequestObjectResult(new
            {
                message = "Cannot apply Work From Home for past dates."
            });
        }

        var alreadyApplied = await _context.WorkFromHomeRequests
            .AsNoTracking()
            .AnyAsync(x =>
                x.EmployeeId == employee.Employee_Id &&
                x.Status != "Rejected" &&
                x.Status != "Cancelled" &&
                fromDate <= x.ToDate.Date &&
                toDate >= x.FromDate.Date);

        if (alreadyApplied)
        {
            return new BadRequestObjectResult(new
            {
                message = "You have already applied Work From Home for these dates."
            });
        }

        var approvalToken = Guid.NewGuid().ToString();

        var wfh = new WorkFromHomeRequest
        {
            OrganizationId = employee.OrganizationId ?? CurrentUserHelper.GetOrganizationId(user),
            EmployeeId = employee.Employee_Id,
            EmployeeName = employee.Name,
            LeaveType = dto.LeaveType,
            FromDate = fromDate,
            ToDate = toDate,
            Reason = returnReason,

            AttachmentFileName = attachmentFileName,
            AttachmentPath = attachmentPath,
            Status = "Pending",
            ManagerStatus = "Pending",
            HRStatus = "Pending",
            ApprovalToken = approvalToken,
            AppliedOn = DateTime.UtcNow
        };

        await _context.WorkFromHomeRequests.AddAsync(wfh);
        await _context.SaveChangesAsync();

        //==========================================================
        // Dynamic Leave Settings
        //==========================================================

        var (tenantOrgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
        var targetOrgId = employee.OrganizationId ?? tenantOrgId;
        var leaveSettings = TryGetLeaveSettings(targetOrgId);

        var internalEmails = await GetWfhNotificationRecipientsAsync(targetOrgId, adminIds);

        var externalEmails = leaveSettings?.ExternalEmails?
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(IsValidEmail)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList()
            ?? new List<string>();

        string baseUrl = "https://peoplehrsync.com";

        var notification = GetNotificationSettings(targetOrgId);

        if (!notification.EnableEmailNotifications ||
            !notification.EnableWFHEmails)
        {
            _context.AdminNotifications.Add(new AdminNotification
            {
                Title = "WFH Request",
                Message = $"{employee.Name} applied for Work From Home",
                UserRole = "Manager",
                IsRead = false,
                CreatedAt = DateTime.UtcNow,
                OrganizationId = employee.OrganizationId
            });

            await _context.SaveChangesAsync();

            return new OkObjectResult(new
            {
                message = "Work From Home applied successfully.",
                employeeName = employee.Name,
                employeeId = employee.Employee_Id,
                designation = designation,
                projectName = projectName,
                probationStatus = probationStatus,
                leaveType = dto.LeaveType,
                fromDate = fromDate,
                toDate = toDate,
                reason = returnReason
            });
        }
        //==========================================================
        // Internal Mail
        //==========================================================

        foreach (var recipientEmail in internalEmails)
        {
            try
            {
                await _emailService.SendEmailWithAttachment(
      recipientEmail,
      $"WFH Approval Request - {employee.Name} ({employee.Employee_Id}) - #{wfh.Id}",
      $@"
<html>
<body style='font-family:Calibri,Arial,sans-serif;font-size:14px;color:#333;'>

<p>Dear Sir/Madam,</p>

<p>
I hope you are doing well.
</p>

<p>
This is to inform you that <b>{employee.Name}</b>
(Employee ID: <b>{employee.Employee_Id}</b>) has submitted a
Work From Home application for the period from
<b>{fromDate:dd-MMM-yyyy}</b>
to
<b>{toDate:dd-MMM-yyyy}</b>.
</p>

<p>
<b>Reason for Work From Home:</b>
</p>

<div style='margin-left:20px;'>
{formattedReason}
</div>

<p>
I kindly request you to review the Work From Home application
and consider the request for approval.
</p>

<p>
Thank you for your time and consideration.
</p>

<p>
Regards,<br/>
<b>{employee.Name}</b><br/>
Employee ID: {employee.Employee_Id}
</p>

<hr/>

<h3>Work From Home Application Details</h3>

<table border='1'
       cellpadding='8'
       cellspacing='0'
       style='border-collapse:collapse;width:100%;'>

<tr>
    <td><b>Employee Name</b></td>
    <td>{employee.Name}</td>
</tr>

<tr>
    <td><b>Employee ID</b></td>
    <td>{employee.Employee_Id}</td>
</tr>

<tr>
    <td><b>WFH Type</b></td>
    <td>{dto.LeaveType}</td>
</tr>

<tr>
    <td><b>From Date</b></td>
    <td>{fromDate:dd-MMM-yyyy}</td>
</tr>

<tr>
    <td><b>To Date</b></td>
    <td>{toDate:dd-MMM-yyyy}</td>
</tr>

<tr>
    <td><b>Applied On</b></td>
    <td>{wfh.AppliedOn?.ToLocalTime():dd-MMM-yyyy hh:mm:ss tt}</td>
</tr>

</table>

<br/>

<p>
Please log in to the EMS application using the link below:
</p>

<p>
<a href='https://hrms.pirnav.com/login' target='_blank'>
EMS Login Portal
</a>
</p>

<p>
After logging in, navigate to:
<br/>
<b>Work From Home → Pending Requests</b>
</p>

<p>
Please review the application and take the necessary action.
</p>

<p>
Thank you for your time and consideration.
</p>

<p>
Regards,<br/>
<b>PIRNAV EMS</b><br/>
Employee Management System<br/>
Pirnav Software Solutions Pvt. Ltd.
</p>

</body>
</html>",
      attachmentPhysicalPath ?? string.Empty
  );
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send WFH notification email to {recipientEmail}: {ex.Message}");
            }
        }
        //==========================================================
        // External Mail
        //==========================================================

        foreach (var externalEmail in externalEmails)
        {
            // ============================================================
            // APPROVE AS WFH
            // ============================================================

            var approveAsWFHLink =
                $"{baseUrl}/api/WorkFromHome/mail-action?requestId={wfh.Id}&action=ApproveAsWFH&token={approvalToken}&approverEmail={externalEmail}";

            var approveAsLeaveLink =
                $"{baseUrl}/api/WorkFromHome/mail-action?requestId={wfh.Id}&action=ApproveAsLeave&token={approvalToken}&approverEmail={externalEmail}";

            var rejectLink =
                $"{baseUrl}/api/WorkFromHome/mail-action?requestId={wfh.Id}&action=Reject&token={approvalToken}&approverEmail={externalEmail}";

            try
            {
                await _emailService.SendEmailWithAttachment(

    externalEmail,

    $"WFH Approval Required - {employee.Name} - Request #{wfh.Id}",

    $@"
<html>
<body style='font-family:Calibri,Arial,sans-serif;font-size:14px;color:#333;'>

<p>Dear Sir/Madam,</p>

<p>
I hope you are doing well.
</p>

<p>
This is to inform you that <b>{employee.Name}</b>
(Employee ID: <b>{employee.Employee_Id}</b>) has submitted a
Work From Home application for the period from
<b>{fromDate:dd-MMM-yyyy}</b>
to
<b>{toDate:dd-MMM-yyyy}</b>.
</p>

<p>
<b>Reason for Work From Home:</b>
</p>

<div style='margin-left:20px;'>
{formattedReason}
</div>

<p>
I kindly request you to review the Work From Home application
and consider the request for approval.
</p>

<p>
Thank you for your time and consideration.
</p>

<p>
Regards,<br/>
<b>{employee.Name}</b><br/>
Employee ID: {employee.Employee_Id}
</p>

<hr/>

<h3>Work From Home Application Details</h3>

<table border='1'
       cellpadding='8'
       cellspacing='0'
       style='border-collapse:collapse;width:100%;'>

<tr>
    <td><b>Employee Name</b></td>
    <td>{employee.Name}</td>
</tr>

<tr>
    <td><b>Employee ID</b></td>
    <td>{employee.Employee_Id}</td>
</tr>

<tr>
    <td><b>WFH Type</b></td>
    <td>{dto.LeaveType}</td>
</tr>

<tr>
    <td><b>From Date</b></td>
    <td>{fromDate:dd-MMM-yyyy}</td>
</tr>

<tr>
    <td><b>To Date</b></td>
    <td>{toDate:dd-MMM-yyyy}</td>
</tr>

<tr>
    <td><b>Applied On</b></td>
    <td>{wfh.AppliedOn?.ToLocalTime():dd-MMM-yyyy hh:mm:ss tt}</td>
</tr>

</table>

<br/>

<p>
Please review the Work From Home application and select the appropriate action below:
</p>

<br/>

<a href='{approveAsWFHLink}'
style='background-color:green;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;margin-right:10px;display:inline-block;'>
Approve as WFH
</a>

<a href='{approveAsLeaveLink}'
style='background-color:#007bff;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;margin-right:10px;display:inline-block;'>
Approve as Leave
</a>

<a href='{rejectLink}'
style='background-color:red;color:white;padding:12px 20px;text-decoration:none;border-radius:5px;display:inline-block;'>
Reject
</a>

<br/>
<br/>

<p>
After selecting the appropriate option, the Work From Home application
will be updated accordingly in the EMS application.
</p>

<p>
Thank you for your time and consideration.
</p>

<p>
Regards,<br/>
<b>PIRNAV EMS</b><br/>
Employee Management System<br/>
Pirnav Software Solutions Pvt. Ltd.
</p>

</body>
</html>",

    attachmentPhysicalPath ?? string.Empty
    );
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send external WFH notification email to {externalEmail}: {ex.Message}");
            }
        }

        // ==========================================================
        // Admin Notification
        // ==========================================================

        _context.AdminNotifications.Add(new AdminNotification
        {
            Title = "WFH Request",

            Message = $"{employee.Name} applied for Work From Home",

            UserRole = "Manager",

            IsRead = false,

            CreatedAt = DateTime.UtcNow,

            OrganizationId = employee.OrganizationId
        });

        await _context.SaveChangesAsync();

        return new OkObjectResult(new
        {
            message = "Work From Home applied successfully."
        });
    }

    public async Task<IActionResult> GetAllWFH(ClaimsPrincipal user)
    {
        try
        {
            var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync(user);

            var query = _context.WorkFromHomeRequests.AsQueryable();
            if (orgId.HasValue && orgId.Value > 0)
            {
                query = query.Where(x => x.OrganizationId == orgId.Value);
            }
            else if (tenantEmployeeIds != null && tenantEmployeeIds.Any())
            {
                query = query.Where(x => tenantEmployeeIds.Contains(x.EmployeeId));
            }
            else
            {
                return new OkObjectResult(new List<object>());
            }

            var requests = await query
                .Where(x =>
                    (x.ApprovedType == null ||
                     x.ApprovedType != "Leave")
                    &&
                    !_context.EmployeeLeaves.Any(l =>
                        l.EmployeeId == x.EmployeeId &&
                        l.Status != "Rejected" &&
                        l.Status != "Cancelled" &&
                        x.FromDate.Date <= l.ToDate.Date &&
                        x.ToDate.Date >= l.FromDate.Date))
                .OrderByDescending(x => x.AppliedOn)
                .Select(x => new
                {
                    Id = x.Id,
                    EmployeeId = x.EmployeeId,
                    EmployeeName = x.EmployeeName,

                    Designation = _context.EmployeePersonalInfos
                        .Where(pi => pi.Employee_Id == x.EmployeeId)
                        .Select(pi => pi.Designation)
                        .FirstOrDefault() ?? "Not Specified",

                    ProjectName = _context.TeamMembers
                        .Where(tm => tm.EmployeeId == x.EmployeeId)
                        .Join(
                            _context.Teams,
                            tm => tm.TeamId,
                            t => t.Id,
                            (tm, t) => t.ProjectId)
                        .Join(
                            _context.Projects,
                            projectId => projectId,
                            p => p.Id,
                            (projectId, p) => p.Project_Name)
                        .FirstOrDefault() ?? "Not Assigned",

                    ProbationStatus =
                        DateTime.Today >=
                        _context.Employees
                            .Where(e => e.Employee_Id == x.EmployeeId)
                            .Select(e => e.JoiningDate)
                            .FirstOrDefault()
                            .AddMonths(6)
                            ? "Completed"
                            : "Not Completed",

                    LeaveType = x.LeaveType,
                    FromDate = x.FromDate,
                    ToDate = x.ToDate,
                    Reason = x.Reason,
                    Status = x.Status,
                    ApprovedBy = x.ApprovedBy,
                    AppliedDate = x.AppliedOn,
                    ApprovedDate = x.ApprovedOn,
                    AttachmentFileName = x.AttachmentFileName,
                    AttachmentPath = x.AttachmentPath
                })
                .ToListAsync();

            return new OkObjectResult(requests);
        }
        catch (Exception ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    private static readonly ConcurrentDictionary<int, SemaphoreSlim> MismatchRecordLocks = new();
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> MismatchEmployeeLocks = new(StringComparer.OrdinalIgnoreCase);

    private sealed class LocationMismatchRejectionMetadata
    {
        public string RejectionReason { get; set; } = string.Empty;
        public string? PreviousAttendanceStatus { get; set; }
        public int? CreatedLeaveId { get; set; }
        public string? RejectedBy { get; set; }
        public DateTime RejectedAtUtc { get; set; }
    }

    private static SemaphoreSlim GetMismatchRecordLock(int attendanceId) =>
        MismatchRecordLocks.GetOrAdd(attendanceId, _ => new SemaphoreSlim(1, 1));

    private static SemaphoreSlim GetMismatchEmployeeLock(string employeeId) =>
        MismatchEmployeeLocks.GetOrAdd(employeeId.Trim(), _ => new SemaphoreSlim(1, 1));

    private static string LocationMismatchWarningKey(int attendanceId) => $"LocationMismatchWarning_{attendanceId}";
    private static string LocationMismatchEmployeeWarningKey(string employeeId) => $"LocationMismatchFirstWarning_{employeeId.Trim()}";
    private static string LocationMismatchRejectionKey(int attendanceId) => $"LocationMismatchRejection_{attendanceId}";

    private static string NormalizeMismatchStatus(string? locationStatus)
    {
        if (string.Equals(locationStatus, "APPROVED", StringComparison.OrdinalIgnoreCase))
        {
            return "Approved";
        }

        if (string.Equals(locationStatus, "REJECTED", StringComparison.OrdinalIgnoreCase))
        {
            return "Rejected";
        }

        return "Pending";
    }

    private static T? TryDeserializeMetadata<T>(string? rawValue) where T : class
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(rawValue);
        }
        catch
        {
            return null;
        }
    }

    private async Task UpsertSystemSettingAsync(
        string settingKey,
        string settingValue,
        string groupName,
        string description,
        string? actorIdentifier)
    {
        var existing = await _context.SystemSettings.FirstOrDefaultAsync(s => s.SettingKey == settingKey);
        if (existing != null)
        {
            existing.SettingValue = settingValue;
            existing.GroupName = groupName;
            existing.Description = description;
            existing.UpdatedAt = DateTime.UtcNow;
            existing.UpdatedBy = actorIdentifier;
            return;
        }

        _context.SystemSettings.Add(new SystemSetting
        {
            SettingKey = settingKey,
            SettingValue = settingValue,
            GroupName = groupName,
            Description = description,
            UpdatedAt = DateTime.UtcNow,
            UpdatedBy = actorIdentifier
        });
    }

    private static string? ResolveActorIdentifier(ClaimsPrincipal user) =>
        user.FindFirst(ClaimTypes.Email)?.Value?.Trim()
        ?? user.FindFirst("AdminId")?.Value
        ?? user.FindFirst("EmployeeId")?.Value;

    // varsha - Retrieve attendance location mismatch records for Admin Leave Management
    public async Task<IActionResult> GetAllLocationMismatches(ClaimsPrincipal user) // varsha
    { // varsha
        try // varsha
        { // varsha
            var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync(user); // varsha

            if (tenantEmployeeIds == null || !tenantEmployeeIds.Any()) // varsha
            { // varsha
                return new OkObjectResult(new List<AttendanceLocationMismatchResponseDto>()); // varsha
            } // varsha

            var mismatches = await ( // varsha
                from a in _context.Attendance.AsNoTracking() // varsha
                join e in _context.Employees.AsNoTracking() // varsha
                    on a.Employee_Id equals e.Employee_Id // varsha
                where tenantEmployeeIds.Contains(a.Employee_Id) && // varsha
                      (a.IsLocationMismatch || // varsha
                       (a.LocationStatus != null && // varsha
                        (a.LocationStatus.ToUpper() == "MISMATCH" || // varsha
                         a.LocationStatus.ToUpper() == "APPROVED" || // varsha
                         a.LocationStatus.ToUpper() == "REJECTED"))) // varsha
                orderby a.Attendance_Date descending, (a.Check_Out ?? a.Check_In) descending, a.Id descending // varsha
                select new // varsha
                { // varsha
                    a.Id, // varsha
                    EmployeeName = !string.IsNullOrWhiteSpace(e.Name) ? e.Name : (e.Email ?? a.Employee_Id), // varsha
                    EmployeeId = a.Employee_Id, // varsha
                    Reason = string.IsNullOrWhiteSpace(a.LocationChangeReason) ? null : a.LocationChangeReason, // varsha
                    a.Attendance_Date, // varsha
                    a.Check_In, // varsha
                    a.Check_Out, // varsha
                    a.LocationStatus, // varsha
                    a.CheckInLatitude, // varsha
                    a.CheckInLongitude, // varsha
                    a.CheckOutLatitude, // varsha
                    a.CheckOutLongitude // varsha
                } // varsha
            ).ToListAsync(); // varsha

            if (mismatches.Count == 0)
            {
                return new OkObjectResult(new List<AttendanceLocationMismatchResponseDto>());
            }

            var firstMismatchIdByEmployee = mismatches
                .GroupBy(m => m.EmployeeId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderBy(m => m.Attendance_Date)
                          .ThenBy(m => m.Check_Out ?? m.Check_In ?? m.Attendance_Date)
                          .ThenBy(m => m.Id)
                          .First().Id,
                    StringComparer.OrdinalIgnoreCase);

            var recordWarningKeys = mismatches
                .Select(m => LocationMismatchWarningKey(m.Id))
                .ToList();

            var employeeWarningKeys = mismatches
                .Select(m => m.EmployeeId)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(LocationMismatchEmployeeWarningKey)
                .ToList();

            var rejectionKeys = mismatches
                .Where(m => string.Equals(m.LocationStatus, "REJECTED", StringComparison.OrdinalIgnoreCase))
                .Select(m => LocationMismatchRejectionKey(m.Id))
                .ToList();

            var allSettingKeys = recordWarningKeys
                .Concat(employeeWarningKeys)
                .Concat(rejectionKeys)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var matchingSettings = allSettingKeys.Count == 0
                ? new List<SystemSetting>()
                : await _context.SystemSettings.AsNoTracking()
                    .Where(s => allSettingKeys.Contains(s.SettingKey))
                    .ToListAsync();

            var settingsByKey = matchingSettings
                .GroupBy(s => s.SettingKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var warnedEmployeeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var mismatch in mismatches)
            {
                if (settingsByKey.ContainsKey(LocationMismatchEmployeeWarningKey(mismatch.EmployeeId)) ||
                    settingsByKey.ContainsKey(LocationMismatchWarningKey(mismatch.Id)))
                {
                    warnedEmployeeIds.Add(mismatch.EmployeeId);
                }
            }

            var result = mismatches.Select(m =>
            {
                string status = NormalizeMismatchStatus(m.LocationStatus);
                bool isFirstMismatch = firstMismatchIdByEmployee.TryGetValue(m.EmployeeId, out int firstId) && firstId == m.Id;
                bool warningSent = settingsByKey.ContainsKey(LocationMismatchWarningKey(m.Id));
                bool employeeWarningSent = warnedEmployeeIds.Contains(m.EmployeeId);
                bool canSendWarning = string.Equals(status, "Pending", StringComparison.OrdinalIgnoreCase)
                    && isFirstMismatch
                    && !employeeWarningSent;

                string? rejectionReason = null;
                if (string.Equals(status, "Rejected", StringComparison.OrdinalIgnoreCase) &&
                    settingsByKey.TryGetValue(LocationMismatchRejectionKey(m.Id), out var rejectionSetting))
                {
                    var rejectionMetadata = TryDeserializeMetadata<LocationMismatchRejectionMetadata>(rejectionSetting.SettingValue);
                    rejectionReason = string.IsNullOrWhiteSpace(rejectionMetadata?.RejectionReason)
                        ? null
                        : rejectionMetadata.RejectionReason.Trim();
                }

                return new AttendanceLocationMismatchResponseDto // varsha
                { // varsha
                    Id = m.Id, // varsha
                    EmployeeName = m.EmployeeName, // varsha
                    EmployeeId = m.EmployeeId, // varsha
                    Reason = m.Reason, // varsha
                    Date = m.Attendance_Date.ToString("yyyy-MM-dd"), // varsha
                    Distance = FormatMismatchDistance(m.CheckInLatitude, m.CheckInLongitude, m.CheckOutLatitude, m.CheckOutLongitude), // varsha
                    WarningSent = warningSent, // varsha
                    Status = status,
                    RejectionReason = rejectionReason,
                    IsFirstMismatch = isFirstMismatch,
                    EmployeeWarningSent = employeeWarningSent,
                    CanSendWarning = canSendWarning
                }; // varsha
            }).ToList(); // varsha

            return new OkObjectResult(result); // varsha
        } // varsha
        catch (Exception ex) // varsha
        { // varsha
            return new BadRequestObjectResult(new { message = ex.Message }); // varsha
        } // varsha
    } // varsha

    // varsha - Calculate geographical distance in km between check-in and check-out coordinates
    private static string? FormatMismatchDistance(decimal? checkInLat, decimal? checkInLon, decimal? checkOutLat, decimal? checkOutLon) // varsha
    { // varsha
        if (!checkInLat.HasValue || !checkInLon.HasValue || !checkOutLat.HasValue || !checkOutLon.HasValue) // varsha
        { // varsha
            return null; // varsha
        } // varsha

        var lat1 = (double)checkInLat.Value; // varsha
        var lon1 = (double)checkInLon.Value; // varsha
        var lat2 = (double)checkOutLat.Value; // varsha
        var lon2 = (double)checkOutLon.Value; // varsha

        if (!double.IsFinite(lat1) || !double.IsFinite(lon1) || !double.IsFinite(lat2) || !double.IsFinite(lon2)) // varsha
        { // varsha
            return null; // varsha
        } // varsha

        if (lat1 == 0 || lon1 == 0 || lat2 == 0 || lon2 == 0) // varsha
        { // varsha
            return null; // varsha
        } // varsha

        if (lat1 < -90 || lat1 > 90 || lat2 < -90 || lat2 > 90 || lon1 < -180 || lon1 > 180 || lon2 < -180 || lon2 > 180) // varsha
        { // varsha
            return null; // varsha
        } // varsha

        var distanceKm = GeoHelper.CalculateDistance(lat1, lon1, lat2, lon2); // varsha
        if (!double.IsFinite(distanceKm) || distanceKm < 0) // varsha
        { // varsha
            return null; // varsha
        } // varsha

        return $"{distanceKm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} km"; // varsha
    } // varsha

    // varsha - Shared validation and tenant context resolution for mismatch actions
    private async Task<(IActionResult? ErrorResult, Attendance? Attendance, Employee? Employee, int? OrgId)> ValidateLocationMismatchActionAsync(int id, ClaimsPrincipal user) // varsha
    { // varsha
        if (user?.Identity == null || !user.Identity.IsAuthenticated) // varsha
        { // varsha
            return (new UnauthorizedObjectResult(new { message = "Authentication is required." }), null, null, null); // varsha
        } // varsha

        if (id <= 0) // varsha
        { // varsha
            return (new BadRequestObjectResult(new { message = "Invalid mismatch record ID." }), null, null, null); // varsha
        } // varsha

        bool isSuperAdmin = IsSuperAdminUser(user); // varsha
        bool isAdmin = await CurrentUserHelper.IsAdminUserAsync(_context, user); // varsha
        bool hasLeaveEdit = await _permissionService.HasPermission(user, ModuleIds.LeaveManagement, "edit"); // varsha
        bool hasAttendanceEdit = await _permissionService.HasPermission(user, ModuleIds.Attendance, "edit"); // varsha

        if (!isSuperAdmin && !isAdmin && !hasLeaveEdit && !hasAttendanceEdit) // varsha
        { // varsha
            return (new ObjectResult(new { message = "You are not authorized to manage attendance location mismatches." }) // varsha
            { // varsha
                StatusCode = StatusCodes.Status403Forbidden // varsha
            }, null, null, null); // varsha
        } // varsha

        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user); // varsha

        if (!isSuperAdmin && !orgId.HasValue && (adminIds == null || !adminIds.Any())) // varsha
        { // varsha
            return (new ObjectResult(new { message = "Tenant context could not be resolved." }) // varsha
            { // varsha
                StatusCode = StatusCodes.Status403Forbidden // varsha
            }, null, null, null); // varsha
        } // varsha

        var attendance = await _context.Attendance // varsha
            .AsNoTracking() // varsha
            .FirstOrDefaultAsync(a => a.Id == id); // varsha

        if (attendance == null) // varsha
        { // varsha
            return (new NotFoundObjectResult(new { message = "Attendance mismatch record not found." }), null, null, null); // varsha
        } // varsha

        Employee? employee = null; // varsha
        if (isSuperAdmin) // varsha
        { // varsha
            employee = await _context.Employees // varsha
                .AsNoTracking() // varsha
                .FirstOrDefaultAsync(e => e.Employee_Id == attendance.Employee_Id); // varsha
        } // varsha
        else // varsha
        { // varsha
            employee = await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds) // varsha
                .AsNoTracking() // varsha
                .FirstOrDefaultAsync(e => e.Employee_Id == attendance.Employee_Id); // varsha
        } // varsha

        if (employee == null) // varsha
        { // varsha
            return (new NotFoundObjectResult(new { message = "Attendance mismatch record not found." }), null, null, null); // varsha
        } // varsha

        bool isMismatchRecord = attendance.IsLocationMismatch || // varsha
            string.Equals(attendance.LocationStatus, "MISMATCH", StringComparison.OrdinalIgnoreCase) || // varsha
            string.Equals(attendance.LocationStatus, "APPROVED", StringComparison.OrdinalIgnoreCase) || // varsha
            string.Equals(attendance.LocationStatus, "REJECTED", StringComparison.OrdinalIgnoreCase); // varsha

        if (!isMismatchRecord) // varsha
        { // varsha
            return (new BadRequestObjectResult(new { message = "The selected attendance record is not a location mismatch." }), null, null, null); // varsha
        } // varsha

        return (null, attendance, employee, orgId ?? employee.OrganizationId); // varsha
    } // varsha

    // varsha - Resolve first name or email prefix of the admin/approver acting on a mismatch
    private async Task<string> ResolveMismatchApproverNameAsync(ClaimsPrincipal user) // varsha
    { // varsha
        string fullName = await ResolveRevokerNameAsync(user); // varsha
        return fullName // varsha
            .Trim() // varsha
            .Split(' ', StringSplitOptions.RemoveEmptyEntries) // varsha
            .FirstOrDefault() ?? "Admin"; // varsha
    } // varsha

    // varsha - Approve an attendance location mismatch and preserve normal attendance for that date
    public async Task<IActionResult> ApproveLocationMismatch(int id, ClaimsPrincipal user) // varsha
    { // varsha
        var (errorResult, attendanceSnapshot, employee, _) = await ValidateLocationMismatchActionAsync(id, user); // varsha
        if (errorResult != null || attendanceSnapshot == null || employee == null) // varsha
        { // varsha
            return errorResult!; // varsha
        } // varsha

        var recordLock = GetMismatchRecordLock(id);
        await recordLock.WaitAsync();

        try
        {
            var strategy = _context.Database.CreateExecutionStrategy(); // varsha

            return await strategy.ExecuteAsync<IActionResult>(async () => // varsha
            { // varsha
                _context.ChangeTracker.Clear(); // varsha
                await using var transaction = await _context.Database.BeginTransactionAsync(); // varsha

                try // varsha
                { // varsha
                    var attendance = await _context.Attendance.FirstOrDefaultAsync(a => a.Id == id); // varsha
                    if (attendance == null) // varsha
                    { // varsha
                        await transaction.RollbackAsync(); // varsha
                        return new NotFoundObjectResult(new { message = "Attendance mismatch record not found." }); // varsha
                    } // varsha

                    if (string.Equals(attendance.LocationStatus, "APPROVED", StringComparison.OrdinalIgnoreCase)) // varsha
                    { // varsha
                        await transaction.RollbackAsync(); // varsha
                        return new BadRequestObjectResult(new { message = "This attendance location mismatch has already been approved." }); // varsha
                    } // varsha

                    if (string.Equals(attendance.LocationStatus, "REJECTED", StringComparison.OrdinalIgnoreCase)) // varsha
                    { // varsha
                        await transaction.RollbackAsync(); // varsha
                        return new BadRequestObjectResult(new { message = "Cannot approve an attendance location mismatch that has already been rejected." }); // varsha
                    } // varsha

                    string preservedStatus = attendance.Status ?? string.Empty; // varsha
                    if (string.IsNullOrWhiteSpace(preservedStatus) || // varsha
                        string.Equals(preservedStatus, "Absent", StringComparison.OrdinalIgnoreCase) || // varsha
                        string.Equals(preservedStatus, "A", StringComparison.OrdinalIgnoreCase) || // varsha
                        string.Equals(preservedStatus, "OL", StringComparison.OrdinalIgnoreCase) || // varsha
                        string.Equals(preservedStatus, "On Leave", StringComparison.OrdinalIgnoreCase) || // varsha
                        string.Equals(preservedStatus, "Leave", StringComparison.OrdinalIgnoreCase) || // varsha
                        string.Equals(preservedStatus, "LOP", StringComparison.OrdinalIgnoreCase)) // varsha
                    { // varsha
                        preservedStatus = "Present"; // varsha
                    } // varsha

                    attendance.LocationStatus = "APPROVED"; // varsha
                    attendance.Status = preservedStatus; // varsha

                    _context.UserNotifications.Add(new UserNotification // varsha
                    { // varsha
                        Employee_Id = attendance.Employee_Id, // varsha
                        Title = "Attendance Location Mismatch Approved", // varsha
                        Message = $"Your attendance location mismatch for {attendance.Attendance_Date:dd/MM/yyyy} has been approved.", // varsha
                        IsRead = false, // varsha
                        CreatedAt = DateTime.UtcNow // varsha
                    }); // varsha

                    await _context.SaveChangesAsync(); // varsha
                    await transaction.CommitAsync(); // varsha

                    return new OkObjectResult(new // varsha
                    { // varsha
                        message = "Attendance mismatch approved successfully.", // varsha
                        id = attendance.Id, // varsha
                        status = "Approved", // varsha
                        attendanceStatus = attendance.Status,
                        locationStatus = attendance.LocationStatus // varsha
                    }); // varsha
                } // varsha
                catch (Exception ex) // varsha
                { // varsha
                    await transaction.RollbackAsync(); // varsha
                    return new ObjectResult(new { message = $"Unable to approve attendance mismatch: {ex.Message}" }) // varsha
                    { // varsha
                        StatusCode = StatusCodes.Status500InternalServerError // varsha
                    }; // varsha
                } // varsha
            }); // varsha
        }
        finally
        {
            recordLock.Release();
        }
    } // varsha

    // varsha - Reject an attendance location mismatch and mark attendance as LOP (Loss of Pay)
    public Task<IActionResult> RejectLocationMismatch(int id, ClaimsPrincipal user) // varsha
    { // varsha
        return RejectLocationMismatch(id, null, user);
    } // varsha

    public async Task<IActionResult> RejectLocationMismatch(int id, string? rejectionReason, ClaimsPrincipal user)
    {
        string trimmedRejectionReason = rejectionReason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedRejectionReason))
        {
            return new BadRequestObjectResult(new { message = "Rejection reason is required." });
        }

        var (errorResult, attendanceSnapshot, employee, _) = await ValidateLocationMismatchActionAsync(id, user); // varsha
        if (errorResult != null || attendanceSnapshot == null || employee == null) // varsha
        { // varsha
            return errorResult!; // varsha
        } // varsha

        var recordLock = GetMismatchRecordLock(id);
        await recordLock.WaitAsync();

        IActionResult dbResult;
        DateTime targetDate = attendanceSnapshot.Attendance_Date.Date;
        string appliedAttendanceStatus = "LOP";

        try
        {
            string approverName = await ResolveMismatchApproverNameAsync(user); // varsha
            string? actorIdentifier = ResolveActorIdentifier(user);
            var strategy = _context.Database.CreateExecutionStrategy(); // varsha

            dbResult = await strategy.ExecuteAsync<IActionResult>(async () => // varsha
            { // varsha
                _context.ChangeTracker.Clear(); // varsha
                await using var transaction = await _context.Database.BeginTransactionAsync(); // varsha

                try // varsha
                { // varsha
                    var attendance = await _context.Attendance.FirstOrDefaultAsync(a => a.Id == id); // varsha
                    if (attendance == null) // varsha
                    { // varsha
                        await transaction.RollbackAsync(); // varsha
                        return new NotFoundObjectResult(new { message = "Attendance mismatch record not found." }); // varsha
                    } // varsha

                    if (string.Equals(attendance.LocationStatus, "REJECTED", StringComparison.OrdinalIgnoreCase)) // varsha
                    { // varsha
                        await transaction.RollbackAsync(); // varsha
                        return new BadRequestObjectResult(new { message = "This attendance location mismatch has already been rejected." }); // varsha
                    } // varsha

                    if (string.Equals(attendance.LocationStatus, "APPROVED", StringComparison.OrdinalIgnoreCase)) // varsha
                    { // varsha
                        await transaction.RollbackAsync(); // varsha
                        return new BadRequestObjectResult(new { message = "Cannot reject an attendance location mismatch that has already been approved." }); // varsha
                    } // varsha

                    targetDate = attendance.Attendance_Date.Date; // varsha
                    string? previousAttendanceStatus = attendance.Status;

                    attendance.LocationStatus = "REJECTED"; // varsha
                    attendance.Status = "LOP";
                    appliedAttendanceStatus = attendance.Status;

                    var rejectionMetadata = new LocationMismatchRejectionMetadata
                    {
                        RejectionReason = trimmedRejectionReason,
                        PreviousAttendanceStatus = previousAttendanceStatus,
                        CreatedLeaveId = null,
                        RejectedBy = approverName,
                        RejectedAtUtc = DateTime.UtcNow
                    };

                    await UpsertSystemSettingAsync(
                        LocationMismatchRejectionKey(attendance.Id),
                        JsonSerializer.Serialize(rejectionMetadata),
                        "LocationMismatchRejection",
                        $"Rejection metadata for attendance mismatch #{attendance.Id}",
                        actorIdentifier);

                    _context.UserNotifications.Add(new UserNotification // varsha
                    { // varsha
                        Employee_Id = attendance.Employee_Id, // varsha
                        Title = "Attendance Location Mismatch Rejected", // varsha
                        Message = $"Your attendance location mismatch for {targetDate:dd/MM/yyyy} was rejected and marked as LOP (Loss of Pay). Reason: {trimmedRejectionReason}", // varsha
                        IsRead = false, // varsha
                        CreatedAt = DateTime.UtcNow // varsha
                    }); // varsha

                    await _context.SaveChangesAsync(); // varsha
                    await transaction.CommitAsync(); // varsha

                    return new OkObjectResult(new // varsha
                    { // varsha
                        id = attendance.Id, // varsha
                        attendanceStatus = attendance.Status, // varsha
                        locationStatus = attendance.LocationStatus // varsha
                    }); // varsha
                } // varsha
                catch (Exception ex) // varsha
                { // varsha
                    await transaction.RollbackAsync(); // varsha
                    return new ObjectResult(new { message = $"Unable to reject attendance mismatch: {ex.Message}" }) // varsha
                    { // varsha
                        StatusCode = StatusCodes.Status500InternalServerError // varsha
                    }; // varsha
                } // varsha
            }); // varsha
        }
        finally
        {
            recordLock.Release();
        }

        if (dbResult is not OkObjectResult)
        {
            return dbResult;
        }

        bool emailSent = false;
        string? emailError = null;

        if (!string.Equals(employee.Status?.Trim(), "Active", StringComparison.OrdinalIgnoreCase))
        {
            emailError = "Employee is inactive.";
        }
        else if (!IsValidEmail(employee.Email))
        {
            emailError = "Employee email address is missing or invalid.";
        }
        else
        {
            string employeeDisplayName = !string.IsNullOrWhiteSpace(employee.Name)
                ? employee.Name.Trim()
                : employee.Employee_Id;
            string formattedDate = targetDate.ToString("dd-MMM-yyyy", System.Globalization.CultureInfo.InvariantCulture);
            string encodedName = System.Net.WebUtility.HtmlEncode(employeeDisplayName);
            string encodedRejectionReason = System.Net.WebUtility.HtmlEncode(trimmedRejectionReason)
                .Replace("\r\n", "<br/>")
                .Replace("\n", "<br/>");

            const string subject = "Attendance Location Mismatch – Rejection Notification";
            string body = string.Concat(
                "<div style='font-family: Segoe UI, Arial, sans-serif; color: #1f2937; line-height: 1.6;'>",
                $"<p>Dear {encodedName},</p>",
                $"<p>Your attendance location mismatch request for <strong>{formattedDate}</strong> has been rejected by the HR/Admin team.</p>",
                $"<p><strong>Reason for Rejection:</strong><br/>{encodedRejectionReason}</p>",
                "<p>As your request has been rejected, your attendance for the above-mentioned date has been marked as LOP (Loss of Pay).</p>",
                "<p>Please contact HR/Admin if you need any clarification.</p>",
                "<p>Regards,<br/>HR/Admin Team</p>",
                "</div>");

            try
            {
                await _emailService.SendEmailAsync(employee.Email!.Trim(), subject, body);
                emailSent = true;
            }
            catch (Exception ex)
            {
                emailError = ex.Message;
                Console.WriteLine($"Failed to send location mismatch rejection email to {employee.Email}: {ex.Message}");
            }
        }

        return new OkObjectResult(new
        {
            message = emailSent
                ? "Attendance mismatch rejected successfully. The employee's attendance has been marked as LOP (Loss of Pay)."
                : $"Attendance mismatch rejected and attendance marked as LOP (Loss of Pay), but the rejection notification email could not be sent: {emailError}",
            id = id,
            status = "Rejected",
            attendanceStatus = appliedAttendanceStatus,
            locationStatus = "REJECTED",
            rejectionReason = trimmedRejectionReason,
            emailSent,
            emailError
        });
    }

    // varsha - Send a warning email to the employee for an attendance location mismatch without altering attendance or leave status
    public async Task<IActionResult> SendLocationMismatchWarning(int id, ClaimsPrincipal user) // varsha
    { // varsha
        var (errorResult, attendanceSnapshot, employee, _) = await ValidateLocationMismatchActionAsync(id, user); // varsha
        if (errorResult != null || attendanceSnapshot == null || employee == null) // varsha
        { // varsha
            return errorResult!; // varsha
        } // varsha

        var employeeLock = GetMismatchEmployeeLock(employee.Employee_Id);
        await employeeLock.WaitAsync();

        try
        {
            var attendance = await _context.Attendance
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == id);

            if (attendance == null)
            {
                return new NotFoundObjectResult(new { message = "Attendance mismatch record not found." });
            }

            if (string.Equals(attendance.LocationStatus, "APPROVED", StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return new BadRequestObjectResult(new { message = "Cannot send a warning for an attendance location mismatch that has already been approved." }); // varsha
            } // varsha

            if (string.Equals(attendance.LocationStatus, "REJECTED", StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return new BadRequestObjectResult(new { message = "Cannot send a warning for an attendance location mismatch that has already been rejected." }); // varsha
            } // varsha

            var employeeMismatches = await _context.Attendance
                .AsNoTracking()
                .Where(a =>
                    a.Employee_Id == employee.Employee_Id &&
                    (a.IsLocationMismatch ||
                     (a.LocationStatus != null &&
                      (a.LocationStatus.ToUpper() == "MISMATCH" ||
                       a.LocationStatus.ToUpper() == "APPROVED" ||
                       a.LocationStatus.ToUpper() == "REJECTED"))))
                .Select(a => new
                {
                    a.Id,
                    a.Attendance_Date,
                    a.Check_In,
                    a.Check_Out
                })
                .ToListAsync();

            var earliestMismatch = employeeMismatches
                .OrderBy(a => a.Attendance_Date)
                .ThenBy(a => a.Check_Out ?? a.Check_In ?? a.Attendance_Date)
                .ThenBy(a => a.Id)
                .FirstOrDefault();

            if (earliestMismatch == null || earliestMismatch.Id != attendance.Id)
            {
                return new BadRequestObjectResult(new
                {
                    message = "Warning can only be sent for the employee's first location mismatch."
                });
            }

            string employeeWarningKey = LocationMismatchEmployeeWarningKey(employee.Employee_Id);
            string warningSettingKey = LocationMismatchWarningKey(attendance.Id);
            var allEmployeeWarningKeys = employeeMismatches
                .Select(m => LocationMismatchWarningKey(m.Id))
                .Append(employeeWarningKey)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            bool alreadyWarned = await _context.SystemSettings // varsha
                .AsNoTracking() // varsha
                .AnyAsync(s => allEmployeeWarningKeys.Contains(s.SettingKey)); // varsha

            if (alreadyWarned) // varsha
            { // varsha
                return new ConflictObjectResult(new { message = "A first-time warning email has already been sent to this employee." }); // varsha
            } // varsha

            if (!string.Equals(employee.Status?.Trim(), "Active", StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return new BadRequestObjectResult(new { message = "Cannot send warning email to an inactive employee." }); // varsha
            } // varsha

            if (!IsValidEmail(employee.Email)) // varsha
            { // varsha
                return new BadRequestObjectResult(new { message = "Employee email address is missing or invalid." }); // varsha
            } // varsha

            string employeeDisplayName = !string.IsNullOrWhiteSpace(employee.Name) // varsha
                ? employee.Name.Trim() // varsha
                : employee.Employee_Id; // varsha
            string formattedDate = attendance.Attendance_Date.ToString("dd-MMM-yyyy", System.Globalization.CultureInfo.InvariantCulture); // varsha
            string? distanceText = FormatMismatchDistance(
                attendance.CheckInLatitude,
                attendance.CheckInLongitude,
                attendance.CheckOutLatitude,
                attendance.CheckOutLongitude);
            string encodedName = System.Net.WebUtility.HtmlEncode(employeeDisplayName); // varsha
            string encodedEmployeeId = System.Net.WebUtility.HtmlEncode(employee.Employee_Id);
            string optionalDistanceRow = string.IsNullOrWhiteSpace(distanceText)
                ? string.Empty
                : $"<tr><td><strong>Distance</strong></td><td>{System.Net.WebUtility.HtmlEncode(distanceText)}</td></tr>";
            string optionalReasonRow = string.IsNullOrWhiteSpace(attendance.LocationChangeReason)
                ? string.Empty
                : $"<tr><td><strong>Submitted Reason</strong></td><td>{System.Net.WebUtility.HtmlEncode(attendance.LocationChangeReason.Trim()).Replace("\r\n", "<br/>").Replace("\n", "<br/>")}</td></tr>";

            const string subject = "Attendance Location Mismatch – Warning"; // varsha
            string body = string.Concat( // varsha
                "<div style='font-family: Segoe UI, Arial, sans-serif; color: #1f2937; line-height: 1.6;'>", // varsha
                $"<p>Dear {encodedName},</p>", // varsha
                $"<p>A location mismatch was detected during your attendance check-in/check-out on <strong>{formattedDate}</strong>.</p>", // varsha
                "<table border='1' cellpadding='8' cellspacing='0' style='border-collapse: collapse; margin: 16px 0; border-color: #d1d5db;'>",
                $"<tr><td><strong>Employee ID</strong></td><td>{encodedEmployeeId}</td></tr>",
                $"<tr><td><strong>Date</strong></td><td>{formattedDate}</td></tr>",
                optionalDistanceRow,
                optionalReasonRow,
                "</table>",
                "<p>Please ensure that you mark your attendance from the permitted work location and follow the company's attendance policy.</p>", // varsha
                "<p>Please treat this as a warning and ensure that this issue does not happen again.</p>", // varsha
                "<p>Repeated location mismatches may result in further action as per company policy.</p>", // varsha
                "<p>Regards,<br/>HR/Admin Team</p>", // varsha
                "</div>"); // varsha

            try // varsha
            { // varsha
                await _emailService.SendEmailAsync(employee.Email!.Trim(), subject, body); // varsha
            } // varsha
            catch (Exception ex) // varsha
            { // varsha
                return new ObjectResult(new { message = $"Failed to send warning email: {ex.Message}" }) // varsha
                { // varsha
                    StatusCode = StatusCodes.Status500InternalServerError // varsha
                }; // varsha
            } // varsha

            string? actorIdentifier = ResolveActorIdentifier(user);
            string sentTimestamp = DateTime.UtcNow.ToString("O");

            await UpsertSystemSettingAsync(
                warningSettingKey,
                sentTimestamp,
                "LocationMismatchWarning",
                $"Warning email sent to {employee.Email!.Trim()} for attendance mismatch #{attendance.Id}",
                actorIdentifier);

            await UpsertSystemSettingAsync(
                employeeWarningKey,
                JsonSerializer.Serialize(new { attendanceId = attendance.Id, sentAtUtc = sentTimestamp }),
                "LocationMismatchWarning",
                $"First-time mismatch warning email sent to employee {employee.Employee_Id} ({employee.Email!.Trim()})",
                actorIdentifier);

            _context.UserNotifications.Add(new UserNotification // varsha
            { // varsha
                Employee_Id = attendance.Employee_Id, // varsha
                Title = "Attendance Location Mismatch Warning", // varsha
                Message = $"A warning email has been issued regarding your attendance location mismatch on {formattedDate}.", // varsha
                IsRead = false, // varsha
                CreatedAt = DateTime.UtcNow // varsha
            }); // varsha

            await _context.SaveChangesAsync(); // varsha

            return new OkObjectResult(new // varsha
            { // varsha
                message = "Warning email sent successfully.", // varsha
                id = attendance.Id, // varsha
                warningSent = true, // varsha
                employeeWarningSent = true,
                canSendWarning = false
            }); // varsha
        }
        finally
        {
            employeeLock.Release();
        }
    } // varsha

    public async Task<IActionResult> GetMyWFH(ClaimsPrincipal user)
    {
        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

        var employee = await _context.Employees
            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

        if (employee == null)
            return new BadRequestObjectResult("Employee not found");

        var designation = await _context.EmployeePersonalInfos
            .AsNoTracking()
            .Where(x => x.Employee_Id == employee.Employee_Id)
            .Select(x => x.Designation)
            .FirstOrDefaultAsync();

        designation ??= "Not Specified";

        var projectName = await _context.TeamMembers
            .AsNoTracking()
            .Where(tm => tm.EmployeeId == employee.Employee_Id)
            .Join(
                _context.Teams,
                tm => tm.TeamId,
                t => t.Id,
                (tm, t) => t.ProjectId)
            .Join(
                _context.Projects,
                projectId => projectId,
                p => p.Id,
                (projectId, p) => p.Project_Name)
            .FirstOrDefaultAsync();

        projectName ??= "Not Assigned";

        DateTime probationEndDate =
            employee.JoiningDate.Date.AddMonths(6);

        string probationStatus =
            DateTime.Today >= probationEndDate
                ? "Completed"
                : "Not Completed";

        var requests = await _context.WorkFromHomeRequests
     .Where(x =>
         x.EmployeeId == employee.Employee_Id &&
         (x.ApprovedType == null || x.ApprovedType != "Leave") &&
         !_context.EmployeeLeaves.Any(l =>
             l.EmployeeId == employee.Employee_Id &&
             l.Status != "Rejected" &&
             l.Status != "Cancelled" &&
             x.FromDate.Date <= l.ToDate.Date &&
             x.ToDate.Date >= l.FromDate.Date))
                     .OrderByDescending(x => x.AppliedOn)
            .Select(x => new
            {
                x.Id,

                EmployeeId = x.EmployeeId,
                EmployeeName = x.EmployeeName,

                Designation = designation,
                ProjectName = projectName,
                ProbationStatus = probationStatus,

                LeaveType = x.LeaveType,

                FromDate = x.FromDate,
                ToDate = x.ToDate,

                Reason = x.Reason,

                x.AttachmentFileName,
                x.AttachmentPath,

                x.Status,
                x.ApprovedBy,
                x.ApprovedOn,
                x.AppliedOn,
                x.ApprovalRemarks
            })
            .ToListAsync();

        return new OkObjectResult(requests);
    }
    public async Task<IActionResult> UpdateWFHStatus(
     int id,
     string status,
     string? approvalRemark,
     ClaimsPrincipal user)
    {
        var request = await _context.WorkFromHomeRequests
            .FirstOrDefaultAsync(x => x.Id == id);

        if (request == null)
            return new NotFoundObjectResult("WFH request not found");

        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
        if (orgId.HasValue && request.OrganizationId.HasValue && request.OrganizationId.Value != orgId.Value)
        {
            return new NotFoundObjectResult("WFH request not found");
        }
        else if (adminIds != null && adminIds.Any() && !string.IsNullOrWhiteSpace(request.EmployeeId))
        {
            var isMember = await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
                .AnyAsync(e => e.Employee_Id == request.EmployeeId);
            if (!isMember) return new NotFoundObjectResult("WFH request not found");
        }


        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

        string approverName = "";

        // Check Employees
        var loggedInEmployee = await _context.Employees
            .FirstOrDefaultAsync(x => x.Email.ToLower() == email);

        if (loggedInEmployee != null)
        {
            approverName = loggedInEmployee.Name;
        }
        else
        {
            // Check Admins
            var admin = await _context.Admins
                .FirstOrDefaultAsync(x => x.Email.ToLower() == email);

            if (admin == null)
                return new UnauthorizedObjectResult("User not found");

            // show only before @
            approverName = admin.Email.Split('@')[0];
        }

        // Employee names -> first name only
        if (!approverName.Contains("@"))
        {
            approverName = approverName
                .Trim()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault() ?? approverName;
        }

        var employee = await _context.Employees
            .FirstOrDefaultAsync(x => x.Employee_Id == request.EmployeeId);

        var targetOrgId = request.OrganizationId ?? employee?.OrganizationId ?? orgId;
        var leaveSettings = TryGetLeaveSettings(targetOrgId);

        var emailList = leaveSettings?.ExternalEmails?
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(IsValidEmail)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList()
            ?? new List<string>();

        var roleEmails = await GetWfhNotificationRecipientsAsync(targetOrgId, adminIds);

        emailList.AddRange(roleEmails);

        if (employee != null && IsValidEmail(employee.Email))
        {
            emailList.Add(employee.Email!.Trim());
        }

        emailList = emailList
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (request.Status != null &&
    request.Status.StartsWith("Approved", StringComparison.OrdinalIgnoreCase))
        {
            return new BadRequestObjectResult("Already approved");
        }
        if (status.Equals("ApproveAsWFH", StringComparison.OrdinalIgnoreCase))
        {
            // Same type as requested: WFH
            request.Status = $"Approved By {approverName}";

            request.LeaveType = "WFH";
            request.ApprovedType = "WFH";

            request.ApprovedBy = approverName;
            request.ApprovedOn = DateTime.UtcNow;

            await UpdateAttendanceForApprovedWFHRequest(request);

            _context.UserNotifications.Add(new UserNotification
            {
                Employee_Id = request.EmployeeId,
                Title = "WFH Approved",
                Message = $"Your Work From Home request has been approved as WFH by {approverName}.",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });


            await _context.SaveChangesAsync();

            string body = $@"
<h3>Work From Home Request Approved</h3>

<p>Dear Team,</p>

<p>The following Work From Home request has been approved.</p>

<table border='1' cellpadding='8' cellspacing='0'
style='border-collapse:collapse;'>

<tr>
<td><b>Employee Name</b></td>
<td>{request.EmployeeName}</td>
</tr>

<tr>
<td><b>Employee ID</b></td>
<td>{request.EmployeeId}</td>
</tr>

<tr>
<td><b>WFH Type</b></td>
<td>{request.LeaveType}</td>
</tr>

<tr>
<td><b>From Date</b></td>
<td>{request.FromDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>To Date</b></td>
<td>{request.ToDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>Reason</b></td>
<td>{request.Reason}</td>
</tr>

<tr>
<td><b>Approved By</b></td>
<td>{approverName}</td>
</tr>

<tr>
<td><b>Approved On</b></td>
<td>{DateTime.Now:dd-MMM-yyyy hh:mm tt}</td>
</tr>

</table>

<br/>

<p>Regards,<br/>EMS Team</p>";

            var notification = GetNotificationSettings(targetOrgId);

            if (notification.EnableEmailNotifications &&
                notification.EnableWFHEmails)
            {

                foreach (var mail in emailList)
                {
                    try
                    {
                        await _emailService.SendEmailAsync(
                            mail,
                            "Work From Home Approved",
                            body);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Email failed for {mail}: {ex.Message}");
                    }
                }
            }

            await _context.SaveChangesAsync();

            return new OkObjectResult(
                $"Work From Home approved by {approverName}");
        }
        else if (status.Equals("ApproveAsLeave",
      StringComparison.OrdinalIgnoreCase))
        {
            // Approve WFH request as Leave

            if (employee == null)
            {
                return new BadRequestObjectResult(
                    "Employee not found.");
            }

            var existingLeave = await _context.EmployeeLeaves
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == request.EmployeeId &&
                    x.FromDate.Date == request.FromDate.Date &&
                    x.ToDate.Date == request.ToDate.Date &&
                    x.Status != "Rejected" &&
                    x.Status != "Cancelled");

            if (existingLeave != null)
            {
                return new BadRequestObjectResult(
                    "Leave already exists for these dates.");
            }

            var leave = new EmployeeLeave
            {
                OrganizationId = request.OrganizationId ?? orgId,
                EmployeeId = request.EmployeeId,
                EmployeeName = request.EmployeeName,

                LeaveType = "Leave",

                FromDate = request.FromDate,
                ToDate = request.ToDate,

                Reason = request.Reason,

                Status = "Approved",
                ManagerStatus = "Approved",
                HRStatus = "Approved",

                ApprovedBy = approverName,
                ApprovedOn = DateTime.UtcNow,

                AppliedDate = DateOnly.FromDateTime(
    request.AppliedOn ?? DateTime.UtcNow),

                ApprovalToken = request.ApprovalToken,

                CreatedAt = DateTime.UtcNow,

                PaidLeaveDays = 0,
                LOPDays = 0
            };

            var result =
                await _leaveBalanceService.ApproveLeaveAsync(leave);

            leave.PaidLeaveDays = result.PaidLeaves;
            leave.LOPDays = result.LopDays;

            await _context.EmployeeLeaves.AddAsync(leave);

            request.Status =
                $"Approved As Leave By {approverName}";

            request.ApprovedBy = approverName;
            request.ApprovedOn = DateTime.UtcNow;

            await UpdateAttendanceForApprovedLeave(
                leave,
                result.PaidLeaves,
                result.LopDays);

            _context.UserNotifications.Add(new UserNotification
            {
                Employee_Id = request.EmployeeId,

                Title = "WFH Request Approved As Leave",

                Message =
                    $"Your Work From Home request has been approved as Leave by {approverName}.",

                IsRead = false,

                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            return new OkObjectResult(
                $"WFH request approved as Leave by {approverName}");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(approvalRemark))
            {
                return new BadRequestObjectResult(new
                {
                    message = "Please provide a reason for rejecting the Work From Home request."
                });
            }

            // Save approver's rejection reason
            request.ApprovalRemarks = approvalRemark.Trim();

            request.Status = $"Rejected By {approverName}";

            request.ApprovedBy = approverName;
            request.ApprovedOn = DateTime.UtcNow;

            _context.UserNotifications.Add(new UserNotification
            {
                Employee_Id = request.EmployeeId,
                Title = "WFH Rejected",
                Message =
                    $"Your Work From Home request has been rejected by {approverName}. " +
                    $"Reason: {request.ApprovalRemarks}",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            string body = $@"
<h3>Work From Home Request Rejected</h3>

<p>Dear Team,</p>

<p>The following Work From Home request has been rejected.</p>

<table border='1' cellpadding='8' cellspacing='0'
       style='border-collapse:collapse;'>

<tr>
<td><b>Employee Name</b></td>
<td>{request.EmployeeName}</td>
</tr>

<tr>
<td><b>Employee ID</b></td>
<td>{request.EmployeeId}</td>
</tr>

<tr>
<td><b>WFH Type</b></td>
<td>{request.LeaveType}</td>
</tr>

<tr>
<td><b>From Date</b></td>
<td>{request.FromDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>To Date</b></td>
<td>{request.ToDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>Reason</b></td>
<td>{request.Reason}</td>
</tr>

<tr>
<td><b>Approval Remark</b></td>
<td>{request.ApprovalRemarks}</td>
</tr>

<tr>
<td><b>Rejected By</b></td>
<td>{approverName}</td>
</tr>

<tr>
<td><b>Rejected On</b></td>
<td>{DateTime.Now:dd-MMM-yyyy hh:mm tt}</td>
</tr>

</table>

<br/>

<p>Regards,<br/>EMS Team</p>";

            var notification = GetNotificationSettings(targetOrgId);

            if (notification.EnableEmailNotifications &&
                notification.EnableWFHEmails)
            {
                foreach (var mail in emailList)
                {
                    try
                    {
                        await _emailService.SendEmailAsync(
                            mail,
                            "Work From Home Rejected",
                            body);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(
                            $"Email failed for {mail}: {ex.Message}");
                    }
                }
            }

            await _context.SaveChangesAsync();

            return new OkObjectResult(
                $"Work From Home rejected by {approverName}");
        }
    }
    public async Task<IActionResult> CancelWFH(

    int id,

    ClaimsPrincipal user)

    {

        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();

        var employee = await _context.Employees

            .FirstOrDefaultAsync(e => e.Email.ToLower() == email);

        if (employee == null)

            return new BadRequestObjectResult("Employee not found");

        var request = await _context.WorkFromHomeRequests

            .FirstOrDefaultAsync(x =>

                x.Id == id &&

                x.EmployeeId == employee.Employee_Id);

        if (request == null)

            return new NotFoundObjectResult("WFH request not found");

        if (request.Status != "Pending")

            return new BadRequestObjectResult(

                "Only pending WFH can be cancelled");

        request.Status = "Cancelled";

        await _context.SaveChangesAsync();

        return new OkObjectResult("WFH cancelled successfully");

    }

    private async Task UpdateAttendanceForApprovedWFHRequest(
    WorkFromHomeRequest request)
    {
        for (var date = request.FromDate.Date;
             date <= request.ToDate.Date;
             date = date.AddDays(1))
        {
            // Skip Saturday and Sunday
            if (date.DayOfWeek == DayOfWeek.Saturday ||
                date.DayOfWeek == DayOfWeek.Sunday)
            {
                continue;
            }

            var attendance = await _context.Attendance
                .FirstOrDefaultAsync(a =>
                    a.Employee_Id == request.EmployeeId &&
                    a.Attendance_Date.Date == date);

            if (attendance == null)
            {
                attendance = new Attendance
                {
                    Employee_Id = request.EmployeeId,
                    Attendance_Date = date,
                    Status = "WFH",
                    WorkingMinutes = 0,
                    TotalBreakMinutes = 0
                };

                _context.Attendance.Add(attendance);
            }
            else
            {
                attendance.Status = "WFH";
            }
        }
    }

    public async Task<IActionResult> MailAction(
      int leaveId,
      string action,
      string token,
      string approverEmail)
    {
        var leave = await _context.EmployeeLeaves
            .FirstOrDefaultAsync(x => x.Id == leaveId);

        if (leave == null)
            return new NotFoundObjectResult("Leave not found");

        // ============================================================
        // TOKEN VALIDATION
        // ============================================================

        if (string.IsNullOrWhiteSpace(token) ||
            leave.ApprovalToken != token)
        {
            return new UnauthorizedObjectResult(
                "Invalid or expired approval token.");
        }

        // ============================================================
        // ALREADY PROCESSED
        // ============================================================

        if (!string.Equals(
            leave.Status,
            "Pending",
            StringComparison.OrdinalIgnoreCase))
        {
            return new BadRequestObjectResult(
                "Leave already processed");
        }

        // ============================================================
        // VALIDATE ACTION
        // ============================================================

        if (!action.Equals(
                "ApproveAsLeave",
                StringComparison.OrdinalIgnoreCase)
            &&
            !action.Equals(
                "ApproveAsWFH",
                StringComparison.OrdinalIgnoreCase)
            &&
            !action.Equals(
                "Reject",
                StringComparison.OrdinalIgnoreCase))
        {
            return new BadRequestObjectResult(
                "Invalid action. Use ApproveAsLeave, ApproveAsWFH or Reject.");
        }

        // ============================================================
        // APPROVE AS LEAVE
        // ============================================================

        if (action.Equals(
            "ApproveAsLeave",
            StringComparison.OrdinalIgnoreCase))
        {
            leave.Status = $"Approved As Leave By {approverEmail}";
            // Keep this only if ApprovedType exists in your model
            leave.ApprovedType = "Leave";

            var result =
                await _leaveBalanceService
                    .ApproveLeaveAsync(leave);

            leave.PaidLeaveDays =
                result.PaidLeaves;

            leave.LOPDays =
                result.LopDays;
        }

        // ============================================================
        // APPROVE AS WFH
        // ============================================================

        else if (action.Equals(
            "ApproveAsWFH",
            StringComparison.OrdinalIgnoreCase))
        {
            leave.Status =
                $"Approved As WFH By {approverEmail}";

            // Keep this only if ApprovedType exists
            leave.ApprovedType = "WFH";
            leave.LeaveType = "WFH";

            await UpdateAttendanceForApprovedWFH(leave);
        }

        // ============================================================
        // REJECT
        // ============================================================

        else if (action.Equals(
            "Reject",
            StringComparison.OrdinalIgnoreCase))
        {
            leave.Status =
                $"Rejected By {approverEmail}";
        }

        // ============================================================
        // COMMON APPROVAL INFORMATION
        // ============================================================

        leave.ApprovedBy = approverEmail;
        leave.ApprovedOn = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        // ============================================================
        // RESULT TEXT
        // ============================================================

        string resultText;

        if (action.Equals(
            "ApproveAsWFH",
            StringComparison.OrdinalIgnoreCase))
        {
            resultText = "Approved as Work From Home";
        }
        else if (action.Equals(
            "ApproveAsLeave",
            StringComparison.OrdinalIgnoreCase))
        {
            resultText = "Approved as Leave";
        }
        else
        {
            resultText = "Rejected";
        }

        // ============================================================
        // GET EMPLOYEE
        // ============================================================

        var employee = await _context.Employees
            .FirstOrDefaultAsync(x =>
                x.Employee_Id == leave.EmployeeId);

        // ============================================================
        // SEND RESULT EMAIL TO EMPLOYEE + CONFIGURED ELIGIBLE ROLES
        // ============================================================

        var targetOrgId = leave.OrganizationId ?? employee?.OrganizationId;
        var leaveSettings = TryGetLeaveSettings(targetOrgId);
        var recipientEmails = await GetLeaveNotificationRecipientsAsync(leaveSettings, targetOrgId);

        // Add employee email
        if (employee != null &&
            IsValidEmail(employee.Email))
        {
            recipientEmails.Add(employee.Email!.Trim());
        }

        // Remove duplicate emails
        recipientEmails = recipientEmails
            .Where(IsValidEmail)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        string employeeMailBody = $@"
<h3>Leave Request {resultText}</h3>

<p>Dear Team,</p>

<p>
The following leave request has been
<b>{resultText}</b>
by the external approver.
</p>

<table border='1'
       cellpadding='8'
       cellspacing='0'
       style='border-collapse:collapse;'>

<tr>
<td><b>Employee Name</b></td>
<td>{leave.EmployeeName}</td>
</tr>

<tr>
<td><b>Employee ID</b></td>
<td>{leave.EmployeeId}</td>
</tr>

<tr>
<td><b>Leave Type</b></td>
<td>{leave.LeaveType}</td>
</tr>

<tr>
<td><b>From Date</b></td>
<td>{leave.FromDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>To Date</b></td>
<td>{leave.ToDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>Reason</b></td>
<td>{leave.Reason}</td>
</tr>

<tr>
<td><b>Decision</b></td>
<td>{resultText}</td>
</tr>

<tr>
<td><b>Approved By</b></td>
<td>{leave.ApprovedBy}</td>
</tr>

<tr>
<td><b>Approved On</b></td>
<td>{leave.ApprovedOn:dd-MMM-yyyy hh:mm tt}</td>
</tr>

</table>

<br/>

<p>Regards,<br/>EMS Team</p>
";

        // Send email to employee + configured eligible roles
        foreach (var email in recipientEmails)
        {
            try
            {
                await _emailService.SendEmailAsync(
                    email,
                    $"Leave Request {resultText} | #{leave.Id}",
                    employeeMailBody);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send leave mail-action notification to {email}: {ex.Message}");
            }
        }
        return new OkObjectResult(
            $"Leave request {resultText} successfully");
    }
    public async Task<IActionResult> WFHMailAction(
       int requestId,
       string action,
       string token,
       string approverEmail)
    {
        var request = await _context.WorkFromHomeRequests
            .FirstOrDefaultAsync(x => x.Id == requestId);

        if (request == null)
            return new NotFoundObjectResult(
                "WFH request not found");

        // ============================================================
        // TOKEN VALIDATION
        // ============================================================

        if (string.IsNullOrWhiteSpace(token) ||
            request.ApprovalToken != token)
        {
            return new UnauthorizedObjectResult(
                "Invalid or expired approval token.");
        }

        // ============================================================
        // ALREADY PROCESSED
        // ============================================================

        if (!string.Equals(
            request.Status,
            "Pending",
            StringComparison.OrdinalIgnoreCase))
        {
            return new BadRequestObjectResult(
                "WFH request already processed");
        }

        // ============================================================
        // VALIDATE ACTION
        // ============================================================

        if (!action.Equals(
                "ApproveAsWFH",
                StringComparison.OrdinalIgnoreCase)
            &&
            !action.Equals(
                "ApproveAsLeave",
                StringComparison.OrdinalIgnoreCase)
            &&
            !action.Equals(
                "Reject",
                StringComparison.OrdinalIgnoreCase))
        {
            return new BadRequestObjectResult(
                "Invalid action. Use ApproveAsWFH, ApproveAsLeave or Reject.");
        }

        // ============================================================
        // APPROVE AS WFH
        // ============================================================

        if (action.Equals(
            "ApproveAsWFH",
            StringComparison.OrdinalIgnoreCase))
        {
            request.Status =
                $"Approved As WFH By {approverEmail}";

            request.ApprovedType = "WFH";
            request.LeaveType = "WFH";

            request.ApprovedBy =
                approverEmail;

            request.ApprovedOn =
                DateTime.UtcNow;

            // Create/update attendance as WFH
            await UpdateAttendanceForApprovedWFHRequest(request);

            _context.UserNotifications.Add(
                new UserNotification
                {
                    Employee_Id = request.EmployeeId,

                    Title = "WFH Approved",

                    Message =
                        $"Your Work From Home request has been approved as WFH by {approverEmail}.",

                    IsRead = false,

                    CreatedAt = DateTime.UtcNow
                });
        }

        // ============================================================
        // APPROVE WFH AS LEAVE
        // ============================================================

        else if (action.Equals(
            "ApproveAsLeave",
            StringComparison.OrdinalIgnoreCase))
        {
            var leave = new EmployeeLeave
            {
                OrganizationId = request.OrganizationId,
                EmployeeId =
        request.EmployeeId,

                EmployeeName =
        request.EmployeeName,

                FromDate =
        request.FromDate,

                ToDate =
        request.ToDate,

                Reason =
        request.Reason,

                LeaveType =
        "Leave",

                ApprovedType =
        "Leave",

                Status =
    $"Approved As Leave By {approverEmail}",

                ApprovedBy =
        approverEmail,

                ApprovedOn =
        DateTime.UtcNow,

                AppliedDate = request.AppliedOn.HasValue
        ? DateOnly.FromDateTime(request.AppliedOn.Value)
        : DateOnly.FromDateTime(DateTime.UtcNow),

                CreatedAt = request.AppliedOn ?? DateTime.UtcNow
            };// Calculate leave balance
            var result =
                await _leaveBalanceService
                    .ApproveLeaveAsync(leave);

            leave.PaidLeaveDays =
                result.PaidLeaves;

            leave.LOPDays =
                result.LopDays;

            _context.EmployeeLeaves.Add(leave);

            // Update original WFH request
            request.Status =
                $"Approved As Leave By {approverEmail}";
            request.LeaveType = "Leave";
            request.ApprovedType = "Leave";

            request.ApprovedBy =
                approverEmail;

            request.ApprovedOn =
                DateTime.UtcNow;

            _context.UserNotifications.Add(
                new UserNotification
                {
                    Employee_Id =
                        request.EmployeeId,

                    Title =
                        "WFH Request Approved as Leave",

                    Message =
                        $"Your Work From Home request has been approved as Leave by {approverEmail}.",

                    IsRead = false,

                    CreatedAt = DateTime.UtcNow
                });
        }

        // ============================================================
        // REJECT
        // ============================================================

        else if (action.Equals(
            "Reject",
            StringComparison.OrdinalIgnoreCase))
        {
            request.Status =
                $"Rejected By {approverEmail}";

            request.ApprovedBy =
                approverEmail;

            request.ApprovedOn =
                DateTime.UtcNow;

            _context.UserNotifications.Add(
                new UserNotification
                {
                    Employee_Id =
                        request.EmployeeId,

                    Title =
                        "WFH Rejected",

                    Message =
                        $"Your Work From Home request has been rejected by {approverEmail}.",

                    IsRead = false,

                    CreatedAt = DateTime.UtcNow
                });
        }

        await _context.SaveChangesAsync();

        // ============================================================
        // RESULT TEXT
        // ============================================================

        string resultText;

        if (action.Equals(
            "ApproveAsWFH",
            StringComparison.OrdinalIgnoreCase))
        {
            resultText =
                "Approved as Work From Home";
        }
        else if (action.Equals(
            "ApproveAsLeave",
            StringComparison.OrdinalIgnoreCase))
        {
            resultText =
                "Approved as Leave";
        }
        else
        {
            resultText =
                "Rejected";
        }

        // ============================================================
        // GET EMPLOYEE
        // ============================================================

        var employee = await _context.Employees
            .FirstOrDefaultAsync(x =>
                x.Employee_Id == request.EmployeeId);

        // ============================================================
        // SEND RESULT EMAIL TO EMPLOYEE + CONFIGURED ELIGIBLE ROLES
        // ============================================================

        var targetOrgId = request.OrganizationId ?? employee?.OrganizationId;
        var recipientEmails = await GetWfhNotificationRecipientsAsync(targetOrgId);

        // Add employee email
        if (employee != null &&
            IsValidEmail(employee.Email))
        {
            recipientEmails.Add(employee.Email!.Trim());
        }

        // Remove duplicate emails
        recipientEmails = recipientEmails
            .Where(IsValidEmail)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        string employeeMailBody = $@"
<h3>Work From Home Request {resultText}</h3>

<p>Dear Team,</p>

<p>
The following Work From Home request has been
<b>{resultText}</b>
by the external approver.
</p>

<table border='1'
       cellpadding='8'
       cellspacing='0'
       style='border-collapse:collapse;'>

<tr>
<td><b>Employee Name</b></td>
<td>{request.EmployeeName}</td>
</tr>

<tr>
<td><b>Employee ID</b></td>
<td>{request.EmployeeId}</td>
</tr>

<tr>
<td><b>WFH Type</b></td>
<td>{request.LeaveType}</td>
</tr>

<tr>
<td><b>From Date</b></td>
<td>{request.FromDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>To Date</b></td>
<td>{request.ToDate:dd-MMM-yyyy}</td>
</tr>

<tr>
<td><b>Reason</b></td>
<td>{request.Reason}</td>
</tr>

<tr>
<td><b>Decision</b></td>
<td>{resultText}</td>
</tr>

<tr>
<td><b>Approved By</b></td>
<td>{request.ApprovedBy}</td>
</tr>

<tr>
<td><b>Approved On</b></td>
<td>{request.ApprovedOn:dd-MMM-yyyy hh:mm tt}</td>
</tr>

</table>

<br/>

<p>Regards,<br/>EMS Team</p>
";

        // Send to Employee + configured eligible roles
        foreach (var email in recipientEmails)
        {
            try
            {
                await _emailService.SendEmailAsync(
                    email,
                    $"Work From Home Request {resultText} | #{request.Id}",
                    employeeMailBody);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send WFH mail-action notification to {email}: {ex.Message}");
            }
        }
        return new OkObjectResult(
            $"WFH request {resultText} successfully");
    }

    private static bool IsSuperAdminUser(ClaimsPrincipal user)
    {
        var roleClaim = user.FindFirst(ClaimTypes.Role)?.Value
                        ?? user.FindFirst("role")?.Value;
        return string.Equals(roleClaim, "SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
               user.HasClaim(c => c.Type == "SuperAdminId");
    }

    private static bool IsRevocableStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return false;
        return status.StartsWith("Approved", StringComparison.OrdinalIgnoreCase) ||
               status.StartsWith("Rejected", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<bool> IsRecordInTenantAsync(
        int? recordOrganizationId,
        string? employeeId,
        int? orgId,
        List<int> adminIds)
    {
        if (recordOrganizationId.HasValue)
        {
            return orgId.HasValue && recordOrganizationId.Value == orgId.Value;
        }

        if (string.IsNullOrWhiteSpace(employeeId))
        {
            return false;
        }

        return await CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
            .AnyAsync(e => e.Employee_Id == employeeId);
    }
    public async Task<IActionResult> RevokeLeave(int id, string? revokeRemark, ClaimsPrincipal user)
    {
        if (user?.Identity == null || !user.Identity.IsAuthenticated)
        {
            return new UnauthorizedResult();
        }

        bool isSuperAdmin = IsSuperAdminUser(user);
        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

        if (!isSuperAdmin && !orgId.HasValue && (adminIds == null || !adminIds.Any()))
        {
            return new ObjectResult(new { message = "Tenant context could not be resolved." })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }

        var leave = await _context.EmployeeLeaves
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);

        if (leave == null)
            return new NotFoundObjectResult("Leave not found");

        if (!isSuperAdmin && !await IsRecordInTenantAsync(leave.OrganizationId, leave.EmployeeId, orgId, adminIds))
        {
            return new NotFoundObjectResult("Leave not found");
        }

        if (!IsRevocableStatus(leave.Status))
        {
            return new BadRequestObjectResult("Only approved or rejected leaves can be revoked.");
        }

        bool wasApproved = leave.Status!.StartsWith("Approved", StringComparison.OrdinalIgnoreCase);
        var trimmedRemark = string.IsNullOrWhiteSpace(revokeRemark) ? null : revokeRemark.Trim();
        var restoredLeaveType = !string.IsNullOrWhiteSpace(leave.RequestedType)
            ? leave.RequestedType
            : leave.LeaveType;

        var strategy = _context.Database.CreateExecutionStrategy();

        var result = await strategy.ExecuteAsync<IActionResult>(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                IQueryable<EmployeeLeave> targetQuery = _context.EmployeeLeaves.Where(l =>
                    l.Id == id &&
                    l.Status != null &&
                    (l.Status.StartsWith("Approved") || l.Status.StartsWith("Rejected")));

                if (!isSuperAdmin)
                {
                    targetQuery = targetQuery.Where(l =>
                        (l.OrganizationId.HasValue && orgId.HasValue && l.OrganizationId.Value == orgId.Value) ||
                        (!l.OrganizationId.HasValue && !string.IsNullOrWhiteSpace(l.EmployeeId) &&
                         CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
                             .Any(e => e.Employee_Id == l.EmployeeId)));
                }

                int affectedRows = await targetQuery.ExecuteUpdateAsync(setters => setters
                    .SetProperty(l => l.Status, "Pending")
                    .SetProperty(l => l.ManagerStatus, "Pending")
                    .SetProperty(l => l.HRStatus, "Pending")
                    .SetProperty(l => l.ApprovedBy, (string?)null)
                    .SetProperty(l => l.ApprovedOn, (DateTime?)null)
                    .SetProperty(l => l.ApprovalRemarks, trimmedRemark)
                    .SetProperty(l => l.ApprovedType, (string?)null)
                    .SetProperty(l => l.PaidLeaveDays, 0)
                    .SetProperty(l => l.LOPDays, 0)
                    .SetProperty(l => l.LeaveType, restoredLeaveType));

                if (affectedRows == 0)
                {
                    await transaction.RollbackAsync();
                    return new BadRequestObjectResult("Only approved or rejected leaves can be revoked.");
                }

                // Restore deducted paid leave balance when the request was approved as Leave
                if (wasApproved &&
                    leave.PaidLeaveDays > 0 &&
                    !string.Equals(leave.ApprovedType, "WFH", StringComparison.OrdinalIgnoreCase))
                {
                    await _leaveBalanceService.RestoreLeaveAsync(leave);
                }

                if (!string.IsNullOrWhiteSpace(leave.EmployeeId))
                {
                    if (wasApproved)
                    {
                        await RevertApprovedAttendanceAsync(
                            leave.EmployeeId,
                            leave.FromDate,
                            leave.ToDate,
                            "OL", "LOP", "WFH");
                    }

                    _context.UserNotifications.Add(new UserNotification
                    {
                        Employee_Id = leave.EmployeeId,
                        Title = wasApproved ? "Leave Approval Revoked" : "Leave Rejection Revoked",
                        Message = $"Your {(wasApproved ? "approved" : "rejected")} leave request ({leave.FromDate:dd-MMM-yyyy} to {leave.ToDate:dd-MMM-yyyy}) has been revoked and reset to Pending.",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow
                    });
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return new OkObjectResult(new
                {
                    message = "Leave request revoked and reset to Pending.",
                    status = "Pending"
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        });

        if (result is OkObjectResult && !string.IsNullOrWhiteSpace(leave.EmployeeId))
        {
            await SendRevokeCancellationEmailAsync(
                isWfh: false,
                wasApproved: wasApproved,
                employeeId: leave.EmployeeId,
                employeeName: leave.EmployeeName,
                requestType: restoredLeaveType ?? "Leave",
                fromDate: leave.FromDate,
                toDate: leave.ToDate,
                previousStatus: leave.Status ?? (wasApproved ? "Approved" : "Rejected"),
                revokeRemark: trimmedRemark,
                user: user);
        }

        return result;
    }

    public async Task<IActionResult> RevokeWFH(int id, string? revokeRemark, ClaimsPrincipal user)
    {
        if (user?.Identity == null || !user.Identity.IsAuthenticated)
        {
            return new UnauthorizedResult();
        }

        bool isSuperAdmin = IsSuperAdminUser(user);
        var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

        if (!isSuperAdmin && !orgId.HasValue && (adminIds == null || !adminIds.Any()))
        {
            return new ObjectResult(new { message = "Tenant context could not be resolved." })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }

        var request = await _context.WorkFromHomeRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);

        if (request == null)
            return new NotFoundObjectResult("WFH request not found");

        if (!isSuperAdmin && !await IsRecordInTenantAsync(request.OrganizationId, request.EmployeeId, orgId, adminIds))
        {
            return new NotFoundObjectResult("WFH request not found");
        }

        if (!IsRevocableStatus(request.Status))
        {
            return new BadRequestObjectResult("Only approved or rejected WFH requests can be revoked.");
        }

        bool wasApproved = request.Status!.StartsWith("Approved", StringComparison.OrdinalIgnoreCase);
        var trimmedRemark = string.IsNullOrWhiteSpace(revokeRemark) ? null : revokeRemark.Trim();
        var restoredLeaveType = string.IsNullOrWhiteSpace(request.RequestedType) ? "WFH" : request.RequestedType;
        bool wasApprovedAsLeave = wasApproved && (string.Equals(request.ApprovedType, "Leave", StringComparison.OrdinalIgnoreCase) ||
            request.Status.StartsWith("Approved As Leave", StringComparison.OrdinalIgnoreCase));

        var strategy = _context.Database.CreateExecutionStrategy();

        var result = await strategy.ExecuteAsync<IActionResult>(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                IQueryable<WorkFromHomeRequest> targetQuery = _context.WorkFromHomeRequests.Where(w =>
                    w.Id == id &&
                    w.Status != null &&
                    (w.Status.StartsWith("Approved") || w.Status.StartsWith("Rejected")));

                if (!isSuperAdmin)
                {
                    targetQuery = targetQuery.Where(w =>
                        (w.OrganizationId.HasValue && orgId.HasValue && w.OrganizationId.Value == orgId.Value) ||
                        (!w.OrganizationId.HasValue && !string.IsNullOrWhiteSpace(w.EmployeeId) &&
                         CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
                             .Any(e => e.Employee_Id == w.EmployeeId)));
                }

                int affectedRows = await targetQuery.ExecuteUpdateAsync(setters => setters
                    .SetProperty(w => w.Status, "Pending")
                    .SetProperty(w => w.ManagerStatus, "Pending")
                    .SetProperty(w => w.HRStatus, "Pending")
                    .SetProperty(w => w.ApprovedBy, (string?)null)
                    .SetProperty(w => w.ApprovedOn, (DateTime?)null)
                    .SetProperty(w => w.ApprovalRemarks, trimmedRemark)
                    .SetProperty(w => w.ApprovedType, (string?)null)
                    .SetProperty(w => w.LeaveType, restoredLeaveType));

                if (affectedRows == 0)
                {
                    await transaction.RollbackAsync();
                    return new BadRequestObjectResult("Only approved or rejected WFH requests can be revoked.");
                }

                // If WFH was approved as Leave, uniquely identify and remove the linked EmployeeLeave and restore its balance
                if (wasApprovedAsLeave)
                {
                    IQueryable<EmployeeLeave> linkedQuery = _context.EmployeeLeaves.Where(l =>
                        l.EmployeeId == request.EmployeeId &&
                        l.FromDate.Date == request.FromDate.Date &&
                        l.ToDate.Date == request.ToDate.Date &&
                        l.LeaveType == "Leave");

                    if (!isSuperAdmin)
                    {
                        linkedQuery = linkedQuery.Where(l =>
                            (l.OrganizationId.HasValue && orgId.HasValue && l.OrganizationId.Value == orgId.Value) ||
                            (!l.OrganizationId.HasValue && !string.IsNullOrWhiteSpace(l.EmployeeId) &&
                             CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds)
                                 .Any(e => e.Employee_Id == l.EmployeeId)));
                    }

                    if (string.Equals(request.ApprovedType, "Leave", StringComparison.OrdinalIgnoreCase))
                    {
                        // Path A: WFHMailAction sets ApprovedType = "Leave", Status = "Approved As Leave By {email}", ApprovalToken = null
                        linkedQuery = linkedQuery.Where(l =>
                            l.ApprovedType == "Leave" &&
                            l.Status != null &&
                            l.Status.StartsWith("Approved As Leave") &&
                            l.ApprovedBy == request.ApprovedBy &&
                            (!request.OrganizationId.HasValue || l.OrganizationId == request.OrganizationId.Value));
                    }
                    else
                    {
                        // Path B: UpdateWFHStatus leaves ApprovedType = null, sets Status = "Approved", copies ApprovalToken
                        linkedQuery = linkedQuery.Where(l =>
                            l.ApprovedType == null &&
                            l.Status == "Approved" &&
                            l.ApprovedBy == request.ApprovedBy &&
                            (request.OrganizationId.HasValue
                                ? l.OrganizationId == request.OrganizationId.Value
                                : (!orgId.HasValue || l.OrganizationId == orgId.Value)));

                        if (!string.IsNullOrWhiteSpace(request.ApprovalToken))
                        {
                            linkedQuery = linkedQuery.Where(l => l.ApprovalToken == request.ApprovalToken);
                        }
                    }

                    var matches = await linkedQuery.ToListAsync();
                    if (matches.Count != 1)
                    {
                        await transaction.RollbackAsync();
                        return new BadRequestObjectResult("Unable to uniquely identify linked leave record for this WFH request.");
                    }

                    var linkedLeave = matches[0];
                    if (linkedLeave.PaidLeaveDays > 0)
                    {
                        await _leaveBalanceService.RestoreLeaveAsync(linkedLeave);
                    }

                    _context.EmployeeLeaves.Remove(linkedLeave);
                }

                if (wasApproved)
                {
                    await RevertApprovedAttendanceAsync(
                        request.EmployeeId,
                        request.FromDate,
                        request.ToDate,
                        "WFH", "OL", "LOP");
                }

                _context.UserNotifications.Add(new UserNotification
                {
                    Employee_Id = request.EmployeeId,
                    Title = wasApproved ? "WFH Approval Revoked" : "WFH Rejection Revoked",
                    Message = $"Your {(wasApproved ? "approved" : "rejected")} Work From Home request ({request.FromDate:dd-MMM-yyyy} to {request.ToDate:dd-MMM-yyyy}) has been revoked and reset to Pending.",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow
                });

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return new OkObjectResult(new
                {
                    message = "WFH request revoked and reset to Pending.",
                    status = "Pending"
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        });

        if (result is OkObjectResult && !string.IsNullOrWhiteSpace(request.EmployeeId))
        {
            await SendRevokeCancellationEmailAsync(
                isWfh: true,
                wasApproved: wasApproved,
                employeeId: request.EmployeeId,
                employeeName: request.EmployeeName,
                requestType: restoredLeaveType,
                fromDate: request.FromDate,
                toDate: request.ToDate,
                previousStatus: request.Status ?? (wasApproved ? "Approved" : "Rejected"),
                revokeRemark: trimmedRemark,
                user: user);
        }

        return result;
    }

    private async Task RevertApprovedAttendanceAsync(
        string employeeId,
        DateTime fromDate,
        DateTime toDate,
        params string[] targetStatuses)
    {
        var start = fromDate.Date;
        var end = toDate.Date;

        var attendanceRows = await _context.Attendance
            .Where(a =>
                a.Employee_Id == employeeId &&
                a.Attendance_Date.Date >= start &&
                a.Attendance_Date.Date <= end &&
                a.Status != null &&
                targetStatuses.Contains(a.Status))
            .ToListAsync();

        foreach (var row in attendanceRows)
        {
            // Remove synthetic attendance rows created solely by approval; preserve rows with actual punches
            if (row.Check_In == null && row.Check_Out == null && row.WorkingMinutes == 0)
            {
                _context.Attendance.Remove(row);
            }
            else
            {
                row.Status = "Present";
            }
        }
    }

    private async Task<string> ResolveRevokerNameAsync(ClaimsPrincipal user)
    {
        var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();
        if (!string.IsNullOrWhiteSpace(email))
        {
            var emp = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Email != null && x.Email.ToLower() == email);

            if (emp != null && !string.IsNullOrWhiteSpace(emp.Name))
            {
                return emp.Name.Trim();
            }

            var admin = await _context.Admins
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Email != null && x.Email.ToLower() == email);

            if (admin != null && !string.IsNullOrWhiteSpace(admin.Email))
            {
                return admin.Email.Split('@')[0].Trim();
            }
        }

        return user.FindFirst(ClaimTypes.Name)?.Value?.Trim()
               ?? user.FindFirst(ClaimTypes.Email)?.Value?.Trim()
               ?? "Admin";
    }

    private async Task SendRevokeCancellationEmailAsync(
        bool isWfh,
        bool wasApproved,
        string employeeId,
        string? employeeName,
        string requestType,
        DateTime fromDate,
        DateTime toDate,
        string previousStatus,
        string? revokeRemark,
        ClaimsPrincipal user)
    {
        try
        {
            var notification = GetNotificationSettings();
            bool isEnabled = notification.EnableEmailNotifications &&
                             (isWfh ? notification.EnableWFHEmails : notification.EnableLeaveEmails);

            if (!isEnabled)
            {
                return;
            }

            var employee = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);

            if (employee == null || string.IsNullOrWhiteSpace(employee.Email))
            {
                return;
            }

            string revokerName = await ResolveRevokerNameAsync(user);
            string displayName = string.IsNullOrWhiteSpace(employeeName)
                ? (employee.Name ?? employeeId)
                : employeeName;

            string kindLabel = isWfh ? "WFH" : "Leave";
            string kindFull = isWfh ? "Work From Home" : "leave";

            string subject = wasApproved
                ? $"{kindLabel} Approval Cancelled – Action Required"
                : $"{kindLabel} Rejection Cancelled – Request Under Review";

            string heading = wasApproved
                ? $"{kindLabel} Approval Cancelled"
                : $"{kindLabel} Rejection Cancelled";

            string intro = wasApproved
                ? $"Your previously approved {kindFull} request has been cancelled and reopened for review."
                : $"Your previously rejected {kindFull} request has been cancelled and reopened for review.";

            string encodedRemark = string.IsNullOrWhiteSpace(revokeRemark)
                ? "None"
                : System.Net.WebUtility.HtmlEncode(revokeRemark);

            string body = $@"
<h3>{heading}</h3>

<p>Dear {System.Net.WebUtility.HtmlEncode(displayName)},</p>

<p>{intro}</p>

<table border='1' cellpadding='8' cellspacing='0' style='border-collapse:collapse;'>
    <tr>
        <td><b>Employee Name</b></td>
        <td>{System.Net.WebUtility.HtmlEncode(displayName)}</td>
    </tr>
    <tr>
        <td><b>Employee ID</b></td>
        <td>{System.Net.WebUtility.HtmlEncode(employeeId)}</td>
    </tr>
    <tr>
        <td><b>Request Type</b></td>
        <td>{System.Net.WebUtility.HtmlEncode(requestType)}</td>
    </tr>
    <tr>
        <td><b>From Date</b></td>
        <td>{fromDate:dd-MMM-yyyy}</td>
    </tr>
    <tr>
        <td><b>To Date</b></td>
        <td>{toDate:dd-MMM-yyyy}</td>
    </tr>
    <tr>
        <td><b>Previous Decision</b></td>
        <td>{System.Net.WebUtility.HtmlEncode(previousStatus)}</td>
    </tr>
    <tr>
        <td><b>Current Status</b></td>
        <td>Pending</td>
    </tr>
    <tr>
        <td><b>Revoked By</b></td>
        <td>{System.Net.WebUtility.HtmlEncode(revokerName)}</td>
    </tr>
    <tr>
        <td><b>Revoke Remark</b></td>
        <td>{encodedRemark}</td>
    </tr>
</table>

<br/>

<p>Regards,<br/>EMS Team</p>";

            await _emailService.SendEmailAsync(
                employee.Email,
                subject,
                body);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to send revoke cancellation email for {employeeId}: {ex.Message}");
        }
    }



}




