using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MySqlConnector;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace EmployeeManagementSystem.Services
{
    public class SuperAdminService : ISuperAdminService
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext? _masterDb;
        private readonly IConfiguration _configuration;
        private readonly IAuditLogService _auditLogService;
        private readonly IWebHostEnvironment _environment;

        public SuperAdminService(
            AppDbContext context,
            IConfiguration configuration,
            IAuditLogService auditLogService,
            IWebHostEnvironment environment,
            MasterDbContext? masterDb = null)
        {
            _context = context;
            _configuration = configuration;
            _auditLogService = auditLogService;
            _environment = environment;
            _masterDb = masterDb;
        }

        // =========================================================
        // 1. SUPER ADMIN LOGIN
        // =========================================================
        public async Task<object> Login(SuperAdminLoginDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Password))
            {
                return new
                {
                    Success = false,
                    ErrorCode = "INVALID_CREDENTIALS",
                    Message = "Email and password are required."
                };
            }

            SuperAdmin? admin = null;
            bool isFromMaster = false;
            if (_masterDb != null)
            {
                try
                {
                    admin = await _masterDb.SuperAdmins
                        .FirstOrDefaultAsync(x => x.Email.ToLower() == dto.Email.Trim().ToLower());
                    if (admin != null) isFromMaster = true;
                }
                catch { }
            }

            if (admin == null)
            {
                try
                {
                    admin = await _context.SuperAdmins
                        .FirstOrDefaultAsync(x => x.Email.ToLower() == dto.Email.Trim().ToLower());
                }
                catch { }
            }

            if (admin == null)
            {
                return new
                {
                    Success = false,
                    ErrorCode = "INVALID_CREDENTIALS",
                    Message = "Invalid email or password."
                };
            }

            // Verify password (supports BCrypt hash as well as legacy/direct match)
            bool isPasswordValid = false;
            if (!string.IsNullOrWhiteSpace(admin.PasswordHash))
            {
                if (admin.PasswordHash.StartsWith("$2a$") || admin.PasswordHash.StartsWith("$2b$") || admin.PasswordHash.StartsWith("$2y$"))
                {
                    try
                    {
                        isPasswordValid = BCrypt.Net.BCrypt.Verify(dto.Password, admin.PasswordHash);
                    }
                    catch
                    {
                        isPasswordValid = admin.PasswordHash == dto.Password;
                    }
                }
                else
                {
                    isPasswordValid = admin.PasswordHash == dto.Password;
                }
            }

            if (!isPasswordValid)
            {
                return new
                {
                    Success = false,
                    ErrorCode = "INVALID_CREDENTIALS",
                    Message = "Invalid email or password."
                };
            }

            if (!admin.IsActive)
            {
                return new
                {
                    Success = false,
                    ErrorCode = "ACCOUNT_INACTIVE",
                    Message = "Your account is inactive. Please contact your administrator."
                };
            }

            var claims = new[]
            {
                new Claim("SuperAdminId", admin.SuperAdminId.ToString()),
                new Claim(ClaimTypes.NameIdentifier, admin.SuperAdminId.ToString()),
                new Claim(ClaimTypes.Name, admin.FullName),
                new Claim(ClaimTypes.Email, admin.Email),
                new Claim(ClaimTypes.Role, admin.Role),
                new Claim("OrganizationCode", "master")
            };

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]!));

            var creds = new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256);

            // Read session timeout from system settings (default to 120 minutes if not configured)
            SystemSetting? timeoutSetting = null;
            if (_masterDb != null)
            {
                try
                {
                    timeoutSetting = await _masterDb.SystemSettings
                        .AsNoTracking()
                        .FirstOrDefaultAsync(s => s.SettingKey == "SessionTimeoutMinutes");
                }
                catch { }
            }
            if (timeoutSetting == null)
            {
                try
                {
                    timeoutSetting = await _context.SystemSettings
                        .AsNoTracking()
                        .FirstOrDefaultAsync(s => s.SettingKey == "SessionTimeoutMinutes");
                }
                catch { }
            }

            int timeoutMinutes = int.TryParse(timeoutSetting?.SettingValue, out int parsedTimeout) && parsedTimeout > 0
                ? parsedTimeout
                : 120;

            var token = new JwtSecurityToken(
                issuer: _configuration["Jwt:Issuer"],
                audience: _configuration["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(timeoutMinutes),
                signingCredentials: creds);

            admin.LastLogin = DateTime.UtcNow;
            if (isFromMaster && _masterDb != null)
            {
                try { await _masterDb.SaveChangesAsync(); } catch { }
            }
            else
            {
                try { await _context.SaveChangesAsync(); } catch { }
            }

            // Log successful login
            await _auditLogService.LogAsync(
                action: "Login",
                module: "SuperAdmin",
                entityId: admin.SuperAdminId.ToString(),
                description: $"Super Admin {admin.FullName} ({admin.Email}) logged in successfully.",
                user: new ClaimsPrincipal(new ClaimsIdentity(claims, "SuperAdminAuth"))
            );

            return new
            {
                Success = true,
                Message = "Login Successful",
                Token = new JwtSecurityTokenHandler().WriteToken(token),
                Data = new
                {
                    admin.SuperAdminId,
                    admin.FullName,
                    admin.Email,
                    admin.Role,
                    OrganizationCode = "master"
                }
            };
        }

        // =========================================================
        // 2. EXISTING DASHBOARD (Preserved 100% Backward Compatibility)
        // =========================================================
        public async Task<SuperAdminDashboardDto> GetDashboard()
        {
            var today = DateTime.UtcNow.Date;

            // ✅ Get all non-deleted organizations
            var organizations = await _context.Organizations
                .AsNoTracking()
                .Where(o => !o.IsDeleted)
                .ToListAsync();

            // ✅ Get all organization subscriptions
            var subscriptions = await _context.OrganizationSubscriptions
                .AsNoTracking()
                .ToListAsync();

            var allAdmins = await _context.Admins
                .AsNoTracking()
                .Where(a => a.OrganizationId != null)
                .ToListAsync();

            var employeeCounts = new List<dynamic>();
            try
            {
                var counts = await _context.Employees
                    .Where(e => e.OrganizationId != null)
                    .GroupBy(e => e.OrganizationId)
                    .Select(g => new
                    {
                        OrganizationId = g.Key,
                        Count = g.Count()
                    })
                    .ToListAsync();
                foreach (var c in counts) employeeCounts.Add(c);
            }
            catch
            {
                // In multi-tenancy, employees live in tenant DBs
            }

            var result = new SuperAdminDashboardDto
            {
                // ✅ Organization-based counts
                TotalClients = organizations.Count,
                ActiveClients = organizations.Count(x => x.Status == "Active"),
                InactiveClients = organizations.Count(x => x.Status != "Active")
            };

            // ✅ IMPORTANT: One loop per organization (Strictly OrganizationSubscription)
            foreach (var organization in organizations)
            {
                // Get latest subscription for THIS organization only
                var subscription = subscriptions
                    .Where(x => x.OrganizationId == organization.Id)
                    .OrderByDescending(x => x.Id)
                    .FirstOrDefault();

                int currentUsers = await GetTenantEmployeeCountAsync(organization);

                int maxUsers = 0;
                int remainingUsers = 0;
                int daysRemaining = 0;

                DateTime? startDate = null;
                DateTime? endDate = null;

                string subscriptionStatus = "No Subscription";

                if (subscription != null)
                {
                    maxUsers = subscription.MaxUsers;
                    remainingUsers = Math.Max(0, maxUsers - currentUsers);
                    startDate = subscription.StartDate;
                    endDate = subscription.EndDate;

                    daysRemaining = Math.Max(0, (subscription.EndDate.Date - today).Days);

                    if (subscription.EndDate.Date < today)
                    {
                        subscriptionStatus = "Expired";
                    }
                    else if (subscription.StartDate.Date > today)
                    {
                        subscriptionStatus = "Upcoming";
                    }
                    else if (!subscription.IsActive)
                    {
                        subscriptionStatus = "Inactive";
                    }
                    else if (daysRemaining <= 7)
                    {
                        subscriptionStatus = "Expiring Soon";
                    }
                    else
                    {
                        subscriptionStatus = "Active";
                    }
                }

                result.Clients.Add(
                    new ClientDashboardItemDto
                    {
                        // Organization ID instead of Admin ID
                        ClientId = organization.Id,

                        Email = organization.Email,

                        IsActive = organization.Status == "Active",

                        MaxUsers = maxUsers,

                        CurrentUsers = currentUsers,

                        RemainingUsers = remainingUsers,

                        StartDate = startDate,

                        EndDate = endDate,

                        SubscriptionStatus = subscriptionStatus,

                        DaysRemaining = daysRemaining
                    });
            }

            // ✅ These counts are now ONE PER ORGANIZATION
            result.ActiveSubscriptions =
                result.Clients.Count(x =>
                    x.SubscriptionStatus == "Active");

            result.ExpiredSubscriptions =
                result.Clients.Count(x =>
                    x.SubscriptionStatus == "Expired");

            result.ExpiringSoon =
                result.Clients.Count(x =>
                    x.SubscriptionStatus == "Expiring Soon");

            result.NoSubscription =
                result.Clients.Count(x =>
                    x.SubscriptionStatus == "No Subscription");

            // ✅ User totals
            result.TotalAllowedUsers =
                result.Clients.Sum(x => x.MaxUsers);

            result.TotalCurrentUsers =
                result.Clients.Sum(x => x.CurrentUsers);

            result.TotalRemainingUsers =
                result.Clients.Sum(x => x.RemainingUsers);

            // ✅ Sort organizations
            result.Clients = result.Clients
                .OrderByDescending(x => x.IsActive)
                .ThenBy(x => x.Email)
                .ToList();

            return result;
        }   // =========================================================
        // 3. ENHANCED DASHBOARD (Real Database Aggregations)
        // =========================================================
        public async Task<SuperAdminEnhancedDashboardDto> GetEnhancedDashboard()
        {
            var baseDashboard = await GetDashboard();

            // Organizations metrics
            var totalOrgs = await _context.Organizations.CountAsync(o => !o.IsDeleted);
            var activeOrgs = await _context.Organizations.CountAsync(o => !o.IsDeleted && o.Status == "Active");
            var inactiveOrgs = totalOrgs - activeOrgs;

            // Admin metrics
            var totalAdmins = await _context.Admins.CountAsync();
            var activeAdmins = await _context.Admins.CountAsync(a => a.IsActive);
            var inactiveAdmins = totalAdmins - activeAdmins;

            // Employee metrics across active organizations
            var activeOrgList = await _context.Organizations.AsNoTracking().Where(o => !o.IsDeleted && o.Status == "Active").ToListAsync();
            int totalEmployees = 0;
            foreach (var aOrg in activeOrgList)
            {
                totalEmployees += await GetTenantEmployeeCountAsync(aOrg);
            }
            var activeEmployees = totalEmployees;
            var blockedEmployees = 0;
            var inactiveEmployees = 0;

            // Onboarding metrics (tenant data fallback in multi-tenancy)
            var pendingOnboarding = 0;
            var completedOnboarding = 0;
            var totalUsers = 0;
            try
            {
                pendingOnboarding = await _context.OnboardingCandidates.CountAsync(c => c.Status == "Pending");
                completedOnboarding = await _context.OnboardingCandidates.CountAsync(c => c.Status == "Approved");
                totalUsers = await _context.Users.CountAsync();
            }
            catch
            {
                // In multi-tenancy, onboarding candidates and users belong to tenant databases
            }

            // Recent Organizations
            var recentOrgs = await _context.Organizations
                .AsNoTracking()
                .Where(o => !o.IsDeleted)
                .OrderByDescending(o => o.CreatedDate)
                .Take(5)
                .Select(o => new RecentOrganizationItemDto
                {
                    Id = o.Id,
                    OrganizationName = o.OrganizationName,
                    Email = o.Email,
                    Status = o.Status,
                    EmployeeCount = 0,
                    CreatedDate = o.CreatedDate
                })
                .ToListAsync();

            foreach (var rOrg in recentOrgs)
            {
                rOrg.EmployeeCount = await GetTenantEmployeeCountAsync(rOrg.Id);
            }

            // Recent Admins
            var recentAdmins = await _context.Admins
                .AsNoTracking()
                .OrderByDescending(a => a.Id)
                .Take(5)
                .Select(a => new RecentAdminItemDto
                {
                    Id = a.Id,
                    Email = a.Email,
                    FullName = a.FullName,
                    OrganizationName = a.OrganizationName,
                    IsActive = a.IsActive,
                    CreatedAt = a.CreatedAt
                })
                .ToListAsync();

            // Recent Employees
            var recentEmployees = new List<RecentEmployeeItemDto>();
            try
            {
                recentEmployees = await _context.Employees
                    .AsNoTracking()
                    .OrderByDescending(e => e.Id)
                    .Take(5)
                    .Select(e => new RecentEmployeeItemDto
                    {
                        Id = e.Id,
                        EmployeeId = e.Employee_Id,
                        Name = e.Name,
                        Email = e.Email,
                        Department = e.Department,
                        RoleName = e.RoleName,
                        Status = e.Status,
                        JoiningDate = e.JoiningDate
                    })
                    .ToListAsync();
            }
            catch
            {
                // In multi-tenancy, employees belong to tenant databases
            }

            // Recent Activities from AuditLogs (Only Admin/Client actions, excluding SuperAdmin's own actions)
            var recentActivities = new List<RecentActivityItemDto>();
            try
            {
                recentActivities = await _context.AuditLogs
                    .AsNoTracking()
                    .Where(a => (a.UserRole == null || a.UserRole != "SuperAdmin") && a.Module != "SuperAdmin")
                    .OrderByDescending(a => a.CreatedAt)
                    .Take(7)
                    .Select(a => new RecentActivityItemDto
                    {
                        Id = a.Id,
                        Action = a.Action,
                        Activity = a.Description ?? $"{a.Action} on {a.Module}",
                        User = a.UserName ?? a.UserId,
                        Module = a.Module,
                        CreatedAt = a.CreatedAt
                    })
                    .ToListAsync();

                // If audit logs are few, supplement from ActivityLogs
                if (recentActivities.Count < 5)
                {
                    var fallbackActivities = await _context.ActivityLogs
                        .AsNoTracking()
                        .OrderByDescending(a => a.CreatedAt)
                        .Take(5)
                        .Select(a => new RecentActivityItemDto
                        {
                            Id = a.Id,
                            Action = "System Activity",
                            Activity = a.Activity,
                            User = "System",
                            Module = "General",
                            CreatedAt = a.CreatedAt
                        })
                        .ToListAsync();

                    recentActivities.AddRange(fallbackActivities);
                    recentActivities = recentActivities.OrderByDescending(x => x.CreatedAt).Take(7).ToList();
                }
            }
            catch
            {
                // In multi-tenancy, audit logs belong to tenant databases
            }

            // Pending Approvals
            var pendingApprovals = new List<PendingApprovalItemDto>();
            try
            {
                var pendingCandidates = await _context.OnboardingCandidates
                    .AsNoTracking()
                    .Where(c => c.Status == "Pending")
                    .OrderByDescending(c => c.Id)
                    .Take(5)
                    .ToListAsync();

                foreach (var c in pendingCandidates)
                {
                    pendingApprovals.Add(new PendingApprovalItemDto
                    {
                        Type = "Onboarding",
                        Identifier = c.OnboardingId,
                        Description = $"Candidate onboarding pending: {c.FullName}",
                        RequestedBy = c.Email,
                        DateRequested = DateTime.UtcNow
                    });
                }
            }
            catch
            {
                // In multi-tenancy, onboarding candidates belong to tenant databases
            }

            try
            {
                var pendingResignations = await _context.EmployeeResignations
                    .AsNoTracking()
                    .Where(r => r.OverallStatus == "Pending")
                    .OrderByDescending(r => r.ResignationId)
                    .Take(5)
                    .ToListAsync();

                foreach (var r in pendingResignations)
                {
                    pendingApprovals.Add(new PendingApprovalItemDto
                    {
                        Type = "Resignation",
                        Identifier = r.Employee_Id,
                        Description = $"Resignation request from Employee {r.Employee_Id}",
                        RequestedBy = r.Employee_Id,
                        DateRequested = r.ResignationDate
                    });
                }
            }
            catch
            {
                // In multi-tenancy, employee resignations belong to tenant databases
            }

            return new SuperAdminEnhancedDashboardDto
            {
                TotalOrganizations = totalOrgs > 0 ? totalOrgs : baseDashboard.TotalClients,
                ActiveOrganizations = totalOrgs > 0 ? activeOrgs : baseDashboard.ActiveClients,
                InactiveOrganizations = totalOrgs > 0 ? inactiveOrgs : baseDashboard.InactiveClients,

                TotalAdmins = totalAdmins,
                ActiveAdmins = activeAdmins,
                InactiveAdmins = inactiveAdmins,

                TotalEmployees = totalEmployees,
                ActiveEmployees = activeEmployees,
                InactiveEmployees = inactiveEmployees,
                BlockedEmployees = blockedEmployees,

                PendingOnboardingEmployees = pendingOnboarding,
                CompletedOnboardingEmployees = completedOnboarding,
                TotalUsers = totalUsers,

                ActiveSubscriptions = baseDashboard.ActiveSubscriptions,
                ExpiredSubscriptions = baseDashboard.ExpiredSubscriptions,
                ExpiringSoon = baseDashboard.ExpiringSoon,
                NoSubscription = baseDashboard.NoSubscription,

                TotalAllowedUsers = baseDashboard.TotalAllowedUsers,
                TotalCurrentUsers = baseDashboard.TotalCurrentUsers,
                TotalRemainingUsers = baseDashboard.TotalRemainingUsers,

                RecentOrganizations = recentOrgs,
                RecentAdmins = recentAdmins,
                RecentEmployees = recentEmployees,
                RecentActivities = recentActivities,
                PendingApprovals = pendingApprovals,
                Clients = baseDashboard.Clients
            };
        }

        // =========================================================
        // 4. ORGANIZATION MANAGEMENT
        // =========================================================
        public async Task<PagedResultDto<SuperAdminOrgDto>> GetOrganizations(string? search, string? status, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = pageSize > 0 ? Math.Min(100, pageSize) : 10;

            if (string.Equals(search, "string", StringComparison.OrdinalIgnoreCase)) search = null;
            if (string.Equals(status, "string", StringComparison.OrdinalIgnoreCase)) status = null;

            var query = _context.Organizations
                .AsNoTracking()
                .Where(o => !o.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim().ToLower();
                query = query.Where(o =>
                    o.OrganizationName.ToLower().Contains(search) ||
                    (o.OrganizationCode != null && o.OrganizationCode.ToLower().Contains(search)) ||
                    (o.Email != null && o.Email.ToLower().Contains(search)) ||
                    (o.ContactPerson != null && o.ContactPerson.ToLower().Contains(search)));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(o => o.Status.ToLower() == status.Trim().ToLower());
            }

            int totalCount = await query.CountAsync();

            var items = await query
                .OrderByDescending(o => o.CreatedDate)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(o => new SuperAdminOrgDto
                {
                    Id = o.Id,
                    OrganizationName = o.OrganizationName,
                    OrganizationCode = o.OrganizationCode,
                    ContactPerson = o.ContactPerson,
                    Email = o.Email,
                    PhoneNumber = o.PhoneNumber,
                    Address = o.Address,
                    City = o.City,
                    State = o.State,
                    Country = o.Country,
                    Status = o.Status,
                    DatabaseName = o.DatabaseName,
                    DbHost = o.DbHost,
                    DbPort = o.DbPort,
                    DbUser = o.DbUser,
                    AdminCount = _context.Admins.Count(a =>
      a.OrganizationId == o.Id),

                    //EmployeeCount = _context.Employees.Count(e =>
                    //    e.AdminId != null &&
                    //    _context.Admins.Any(a =>
                    //        a.Id == e.AdminId &&
                    //        a.OrganizationId == o.Id)),
                    EmployeeCount = 0,

                    Admins = _context.Admins
    .Where(a => a.OrganizationId == o.Id)
    .Select(a => new SuperAdminAdminDto
    {
        Id = a.Id,
        Email = a.Email,
        FullName = a.FullName,
        PhoneNumber = a.PhoneNumber,
        Role = a.Role,
        IsActive = a.IsActive,
        OrganizationId = a.OrganizationId,
        OrganizationName = a.OrganizationName,
        EmployeeCount = 0,
        CreatedAt = a.CreatedAt,
        LastLogin = a.LastLogin
    })
    .ToList(),

                    CreatedDate = o.CreatedDate,
                    UpdatedDate = o.UpdatedDate
                })
                .ToListAsync();

            foreach (var item in items)
            {
                item.EmployeeCount = await GetTenantEmployeeCountAsync(item.Id);
            }

            return new PagedResultDto<SuperAdminOrgDto>
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = page,
                PageSize = pageSize
            };
        }

        public async Task<SuperAdminOrgDto?> GetOrganizationById(int id)
        {
            var o = await _context.Organizations
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

            if (o == null) return null;

            var admins = await _context.Admins
                .AsNoTracking()
                .Where(a => a.OrganizationId == id)
                .Select(a => new SuperAdminAdminDto
                {
                    Id = a.Id,
                    Email = a.Email,
                    FullName = a.FullName,
                    PhoneNumber = a.PhoneNumber,
                    Role = a.Role,
                    IsActive = a.IsActive,
                    OrganizationId = a.OrganizationId,
                    OrganizationName = a.OrganizationName,
                    EmployeeCount = 0,
                    CreatedAt = a.CreatedAt,
                    LastLogin = a.LastLogin
                })
                .ToListAsync();

            return new SuperAdminOrgDto
            {
                Id = o.Id,
                OrganizationName = o.OrganizationName,
                OrganizationCode = o.OrganizationCode,
                ContactPerson = o.ContactPerson,
                Email = o.Email,
                PhoneNumber = o.PhoneNumber,
                Address = o.Address,
                City = o.City,
                State = o.State,
                Country = o.Country,
                Status = o.Status,
                DatabaseName = o.DatabaseName,
                DbHost = o.DbHost,
                DbPort = o.DbPort,
                DbUser = o.DbUser,
                AdminCount = admins.Count,
                //EmployeeCount = await _context.Employees.CountAsync(e => e.AdminId != null && _context.Admins.Any(a => a.Id == e.AdminId && a.OrganizationId == o.Id)),
                EmployeeCount = await GetTenantEmployeeCountAsync(o),
                CreatedDate = o.CreatedDate,
                UpdatedDate = o.UpdatedDate,
                Admins = admins
            };
        }

        public async Task<SuperAdminOrgDto> CreateOrganization(CreateOrganizationDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            var masterConnStr = _configuration.GetConnectionString("MasterConnection") ?? "";
            var masterBuilder = new MySqlConnectionStringBuilder(masterConnStr);

            var org = new Organization
            {
                OrganizationName = dto.OrganizationName.Trim(),
                OrganizationCode = dto.OrganizationCode?.Trim(),
                ContactPerson = dto.ContactPerson?.Trim(),
                Email = dto.Email?.Trim(),
                PhoneNumber = dto.PhoneNumber?.Trim(),
                Address = dto.Address?.Trim(),
                City = dto.City?.Trim(),
                State = dto.State?.Trim(),
                Country = dto.Country?.Trim(),
                Status = string.IsNullOrWhiteSpace(dto.Status) ? "Active" : dto.Status.Trim(),
                DatabaseName = !string.IsNullOrWhiteSpace(dto.DatabaseName)
                    ? dto.DatabaseName.Trim()
                    : (!string.IsNullOrWhiteSpace(dto.OrganizationCode)
                        ? $"ems_tenant_{dto.OrganizationCode.Trim().ToLower().Replace(" ", "_")}"
                        : $"ems_tenant_{dto.OrganizationName.Trim().ToLower().Replace(" ", "_")}"),
                DbHost = !string.IsNullOrWhiteSpace(dto.DbHost) ? dto.DbHost.Trim() : masterBuilder.Server,
                DbPort = dto.DbPort.HasValue && dto.DbPort.Value > 0 ? dto.DbPort.Value : (masterBuilder.Port > 0 ? (int)masterBuilder.Port : 3306),
                DbUser = !string.IsNullOrWhiteSpace(dto.DbUser) ? dto.DbUser.Trim() : masterBuilder.UserID,
                DbPassword = !string.IsNullOrWhiteSpace(dto.DbPassword) ? dto.DbPassword.Trim() : masterBuilder.Password,
                CreatedDate = DateTime.UtcNow,
                UpdatedDate = DateTime.UtcNow
            };

            _context.Organizations.Add(org);
            await _context.SaveChangesAsync();

            // Automatically initialize Company, CompanySettings, and BrandingSettings for the new organization
            try
            {
                var company = new Company
                {
                    OrganizationId = org.Id,
                    CompanyName = org.OrganizationName,
                    PhoneNumber = org.PhoneNumber ?? "",
                    EmailAddress = org.Email ?? "",
                    GSTNumber = "",
                    TINNumber = "",
                    PANNumber = "",
                    TotalBranches = 1,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.Company.Add(company);
                await _context.SaveChangesAsync();

                var companySettings = new CompanySettings
                {
                    OrganizationId = org.Id,
                    CompanyName = org.OrganizationName,
                    CompanyShortName = org.OrganizationCode ?? "",
                    CompanyEmail = org.Email ?? "",
                    CompanyPhone = org.PhoneNumber ?? "",
                    CompanyWebsite = "",
                    CompanyAddress = org.Address ?? "",
                    LogoUrl = "",
                    GSTNumber = "",
                    CINNumber = "",
                    UpdatedAt = DateTime.UtcNow
                };
                _context.CompanySettings.Add(companySettings);

                var branding = new BrandingSettings
                {
                    Company_Id = company.Id,
                    CompanyLogo = "",
                    LoginLogo = "",
                    SidebarLogo = "",
                    CreatedDate = DateTime.UtcNow
                };
                _context.BrandingSettings.Add(branding);
                await _context.SaveChangesAsync();
            }
            catch
            {
                // Organization record has already been created. Company/branding settings are non-critical and can be added later.
            }

            // Sync organization and baseline tables into tenant database
            await SyncOrganizationToTenantDatabaseAsync(org);

            await _auditLogService.LogAsync(
                action: "Create",
                module: "Organizations",
                entityId: org.Id.ToString(),
                description: $"Created organization '{org.OrganizationName}' (Code: {org.OrganizationCode ?? "N/A"})",
                newValue: JsonSerializer.Serialize(dto),
                user: user,
                ipAddress: ipAddress);

            await _auditLogService.CreateSuperAdminNotificationAsync(
                title: "New Organization Created",
                message: $"Organization '{org.OrganizationName}' was successfully registered.",
                type: "Success");

            return new SuperAdminOrgDto
            {
                Id = org.Id,
                OrganizationName = org.OrganizationName,
                OrganizationCode = org.OrganizationCode,
                ContactPerson = org.ContactPerson,
                Email = org.Email,
                PhoneNumber = org.PhoneNumber,
                Address = org.Address,
                City = org.City,
                State = org.State,
                Country = org.Country,
                Status = org.Status,
                DatabaseName = org.DatabaseName,
                DbHost = org.DbHost,
                DbPort = org.DbPort,
                DbUser = org.DbUser,
                AdminCount = 0,
                EmployeeCount = 0,
                CreatedDate = org.CreatedDate
            };
        }

        //public async Task<SuperAdminOrgDto?> UpdateOrganization(int id, UpdateOrganizationDto dto, ClaimsPrincipal? user, string? ipAddress)
        //{
        //    var org = await _context.Organizations.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        //    if (org == null) return null;

        //    string oldValue = JsonSerializer.Serialize(new
        //    {
        //        org.OrganizationName,
        //        org.OrganizationCode,
        //        org.ContactPerson,
        //        org.Email,
        //        org.PhoneNumber,
        //        org.Address,
        //        org.City,
        //        org.State,
        //        org.Country,
        //        org.Status
        //    });

        //    org.OrganizationName = dto.OrganizationName.Trim();
        //    org.OrganizationCode = dto.OrganizationCode?.Trim();
        //    org.ContactPerson = dto.ContactPerson?.Trim();
        //    org.Email = dto.Email?.Trim();
        //    org.PhoneNumber = dto.PhoneNumber?.Trim();
        //    org.Address = dto.Address?.Trim();
        //    org.City = dto.City?.Trim();
        //    org.State = dto.State?.Trim();
        //    org.Country = dto.Country?.Trim();
        //    if (!string.IsNullOrWhiteSpace(dto.Status))
        //    {
        //        org.Status = dto.Status.Trim();
        //    }
        //    org.UpdatedDate = DateTime.UtcNow;

        //    await _context.SaveChangesAsync();

        //    await _auditLogService.LogAsync(
        //        action: "Update",
        //        module: "Organizations",
        //        entityId: org.Id.ToString(),
        //        description: $"Updated organization '{org.OrganizationName}' (ID: {org.Id})",
        //        oldValue: oldValue,
        //        newValue: JsonSerializer.Serialize(dto),
        //        user: user,
        //        ipAddress: ipAddress);

        //    return await GetOrganizationById(org.Id);
        //}

        //public async Task<SuperAdminOrgDto?> UpdateOrganization(
        //    int id,
        //    UpdateOrganizationDto dto,
        //    ClaimsPrincipal? user,
        //    string? ipAddress)
        //{
        //    var org = await _context.Organizations
        //        .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

        //    if (org == null)
        //        return null;

        //    // Store old organization values for audit log
        //    string oldValue = JsonSerializer.Serialize(new
        //    {
        //        org.OrganizationName,
        //        org.OrganizationCode,
        //        org.ContactPerson,
        //        org.Email,
        //        org.PhoneNumber,
        //        org.Address,
        //        org.City,
        //        org.State,
        //        org.Country,
        //        org.Status
        //    });

        //    // ==========================================
        //    // 1. UPDATE ORGANIZATION
        //    // ==========================================

        //    var oldOrganizationName = org.OrganizationName;

        //    org.OrganizationName = dto.OrganizationName.Trim();
        //    org.OrganizationCode = dto.OrganizationCode?.Trim();
        //    org.ContactPerson = dto.ContactPerson?.Trim();
        //    org.Email = dto.Email?.Trim();
        //    org.PhoneNumber = dto.PhoneNumber?.Trim();
        //    org.Address = dto.Address?.Trim();
        //    org.City = dto.City?.Trim();
        //    org.State = dto.State?.Trim();
        //    org.Country = dto.Country?.Trim();

        //    if (!string.IsNullOrWhiteSpace(dto.Status))
        //    {
        //        org.Status = dto.Status.Trim();
        //    }

        //    org.UpdatedDate = DateTime.UtcNow;

        //    // ==========================================
        //    // 2. SYNC (REMOVE / UPDATE / CREATE) ORGANIZATION ADMINS
        //    // ==========================================

        //    bool hasAdminSync = (dto.Admins != null && dto.Admins.Any())
        //        || (dto.AdminIds != null && dto.AdminIds.Any())
        //        || (dto.DeletedAdminIds != null && dto.DeletedAdminIds.Any())
        //        || (dto.RemovedAdminIds != null && dto.RemovedAdminIds.Any());

        //    if (hasAdminSync)
        //    {
        //        // Fetch all admins currently linked to this organization in the database
        //        var existingOrgAdmins = await _context.Admins
        //            .Where(a => a.OrganizationId == id)
        //            .ToListAsync();

        //        // 1. Explicitly requested deletions
        //        var explicitDeleteIds = new HashSet<int>();
        //        if (dto.DeletedAdminIds != null)
        //        {
        //            foreach (var delId in dto.DeletedAdminIds.Where(x => x > 0)) explicitDeleteIds.Add(delId);
        //        }
        //        if (dto.RemovedAdminIds != null)
        //        {
        //            foreach (var remId in dto.RemovedAdminIds.Where(x => x > 0)) explicitDeleteIds.Add(remId);
        //        }
        //        if (dto.Admins != null)
        //        {
        //            foreach (var delAdmin in dto.Admins.Where(a => a.IsDeleted && a.Id.HasValue && a.Id.Value > 0))
        //            {
        //                explicitDeleteIds.Add(delAdmin.Id!.Value);
        //            }
        //        }

        //        // 2. Retained admin identifiers
        //        var retainedAdminIds = new HashSet<int>();
        //        var retainedEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        //        if (dto.AdminIds != null)
        //        {
        //            foreach (var adminId in dto.AdminIds.Where(x => x > 0))
        //            {
        //                if (!explicitDeleteIds.Contains(adminId))
        //                {
        //                    retainedAdminIds.Add(adminId);
        //                }
        //            }
        //        }

        //        if (dto.Admins != null)
        //        {
        //            foreach (var adminDto in dto.Admins.Where(a => !a.IsDeleted))
        //            {
        //                if (adminDto.Id.HasValue && adminDto.Id.Value > 0 && !explicitDeleteIds.Contains(adminDto.Id.Value))
        //                {
        //                    retainedAdminIds.Add(adminDto.Id.Value);
        //                }
        //                if (!string.IsNullOrWhiteSpace(adminDto.Email))
        //                {
        //                    retainedEmails.Add(adminDto.Email.Trim().ToLower());
        //                }
        //            }
        //        }

        //        // 3. Find admins to remove
        //        var removedAdmins = new List<Admin>();

        //        // A) Explicitly deleted admins
        //        if (explicitDeleteIds.Any())
        //        {
        //            var matchingExplicit = existingOrgAdmins.Where(a => explicitDeleteIds.Contains(a.Id)).ToList();
        //            removedAdmins.AddRange(matchingExplicit);
        //        }

        //        // B) Admins omitted from the retained list (only when a non-empty retained list was provided)
        //        if (retainedAdminIds.Any() || retainedEmails.Any())
        //        {
        //            var omitted = existingOrgAdmins.Where(a =>
        //                !retainedAdminIds.Contains(a.Id) &&
        //                !retainedEmails.Contains(a.Email.Trim().ToLower()) &&
        //                !removedAdmins.Contains(a)
        //            ).ToList();

        //            removedAdmins.AddRange(omitted);
        //        }

        //        var remainingAdmins = existingOrgAdmins
        //            .Where(a => !removedAdmins.Contains(a))
        //            .ToList();

        //        var fallbackAdmin = remainingAdmins.FirstOrDefault();

        //        // 4. Safely delete removed admins
        //        //if (removedAdmins.Any())
        //        //{
        //        //    foreach (var removedAdmin in removedAdmins)
        //        //    {
        //        //        // Clean up admin permissions
        //        //        var adminPerms = await _context.AdminPermissions
        //        //            .Where(p => p.AdminId == removedAdmin.Id)
        //        //            .ToListAsync();
        //        //        if (adminPerms.Any())
        //        //        {
        //        //            _context.AdminPermissions.RemoveRange(adminPerms);
        //        //        }

        //        //        // Clean up admin notifications
        //        //        var adminNotifs = await _context.AdminNotifications
        //        //            .Where(n => n.AdminId == removedAdmin.Id)
        //        //            .ToListAsync();
        //        //        if (adminNotifs.Any())
        //        //        {
        //        //            _context.AdminNotifications.RemoveRange(adminNotifs);
        //        //        }

        //        //        // Clean up admin subscriptions
        //        //        var adminSubs = await _context.AdminSubscriptions
        //        //            .Where(s => s.AdminId == removedAdmin.Id)
        //        //            .ToListAsync();
        //        //        if (adminSubs.Any())
        //        //        {
        //        //            _context.AdminSubscriptions.RemoveRange(adminSubs);
        //        //        }

        //        //        // Reassign any linked employees to a remaining admin
        //        //        var linkedEmployees = await _context.Employees
        //        //            .Where(e => e.AdminId == removedAdmin.Id)
        //        //            .ToListAsync();
        //        //        foreach (var emp in linkedEmployees)
        //        //        {
        //        //            emp.AdminId = fallbackAdmin?.Id;
        //        //        }

        //        //        // Reassign any linked branches to a remaining admin
        //        //        var linkedBranches = await _context.Branches
        //        //            .Where(b => b.AdminId == removedAdmin.Id)
        //        //            .ToListAsync();
        //        //        foreach (var branch in linkedBranches)
        //        //        {
        //        //            branch.AdminId = fallbackAdmin?.Id;
        //        //        }

        //        //        // Delete the admin record
        //        //        _context.Admins.Remove(removedAdmin);
        //        //    }
        //        //}

        //        // 4. Safely unassign (detach) removed admins instead of deleting them
        //        if (removedAdmins.Any())
        //        {
        //            foreach (var removedAdmin in removedAdmins)
        //            {
        //                removedAdmin.OrganizationId = null;
        //                removedAdmin.OrganizationName = null;

        //                // Unlink employees from the organization, keeping their AdminId intact
        //                var linkedEmployees = await _context.Employees
        //                    .Where(e => e.AdminId == removedAdmin.Id)
        //                    .ToListAsync();

        //                foreach (var emp in linkedEmployees)
        //                {
        //                    emp.OrganizationId = null;
        //                }
        //            }
        //        }


        //        // 5. Process updates for remaining admins and creation of new admins
        //        if (dto.Admins != null)
        //        {
        //            //foreach (var adminDto in dto.Admins.Where(a => !a.IsDeleted))
        //            //{
        //            //    string? trimmedEmail = adminDto.Email?.Trim().ToLower();

        //            //    // Find if this corresponds to an existing admin by ID or by Email
        //            //    //Admin? admin = null;
        //            //    //if (adminDto.Id.HasValue && adminDto.Id.Value > 0)
        //            //    //{
        //            //    //    admin = existingOrgAdmins.FirstOrDefault(a => a.Id == adminDto.Id.Value);
        //            //    //}
        //            //    //if (admin == null && !string.IsNullOrWhiteSpace(trimmedEmail))
        //            //    //{
        //            //    //    admin = existingOrgAdmins.FirstOrDefault(a => a.Email.Trim().ToLower() == trimmedEmail);
        //            //    //}

        //            //    Admin? admin = null;

        //            //    // ==========================================================
        //            //    // FIRST: If an Admin ID is provided, ALWAYS search globally
        //            //    // ==========================================================
        //            //    if (adminDto.Id.HasValue && adminDto.Id.Value > 0)
        //            //    {
        //            //        admin = await _context.Admins
        //            //            .FirstOrDefaultAsync(a => a.Id == adminDto.Id.Value);
        //            //    }

        //            //    // ==========================================================
        //            //    // SECOND: Only use email to find an existing admin if ID
        //            //    // was not supplied.
        //            //    // ==========================================================
        //            //    if (admin == null &&
        //            //        !adminDto.Id.HasValue &&
        //            //        !string.IsNullOrWhiteSpace(trimmedEmail))
        //            //    {
        //            //        admin = await _context.Admins
        //            //            .FirstOrDefaultAsync(a =>
        //            //                a.Email.ToLower() == trimmedEmail);
        //            //    }

        //            //    // ==========================================
        //            //    // CASE 1: EXISTING ADMIN -> UPDATE
        //            //    // ==========================================
        //            //    if (admin != null)
        //            //    {
        //            //        if (!string.IsNullOrWhiteSpace(trimmedEmail))
        //            //        {
        //            //            // Check duplicate email across OTHER admins
        //            //            var emailExists = await _context.Admins
        //            //                .AnyAsync(a => a.Email.ToLower() == trimmedEmail && a.Id != admin.Id);

        //            //            if (emailExists)
        //            //            {
        //            //                throw new InvalidOperationException(
        //            //                    $"An admin with email '{adminDto.Email}' already exists.");
        //            //            }

        //            //            admin.Email = adminDto.Email!.Trim();
        //            //        }

        //            //        if (!string.IsNullOrWhiteSpace(adminDto.FullName))
        //            //        {
        //            //            admin.FullName = adminDto.FullName.Trim();
        //            //        }

        //            //        if (adminDto.PhoneNumber != null)
        //            //        {
        //            //            admin.PhoneNumber = adminDto.PhoneNumber.Trim();
        //            //        }

        //            //        admin.IsActive = adminDto.IsActive;

        //            //        // Update password ONLY if a new password is provided
        //            //        if (!string.IsNullOrWhiteSpace(adminDto.Password))
        //            //        {
        //            //            admin.Password = BCrypt.Net.BCrypt.HashPassword(adminDto.Password.Trim());
        //            //        }

        //            //        admin.OrganizationId = org.Id;
        //            //        admin.OrganizationName = org.OrganizationName;
        //            //        admin.Role = "Admin";
        //            //    }
        //            //    // ==========================================
        //            //    // CASE 2: NEW ADMIN -> CREATE
        //            //    // ==========================================
        //            //    else if (!string.IsNullOrWhiteSpace(adminDto.Email))
        //            //    {
        //            //        var emailExists = await _context.Admins
        //            //            .AnyAsync(a => a.Email.ToLower() == trimmedEmail);

        //            //        if (emailExists)
        //            //        {
        //            //            throw new InvalidOperationException(
        //            //                $"An admin with email '{adminDto.Email}' already exists.");
        //            //        }

        //            //        string passwordToUse = !string.IsNullOrWhiteSpace(adminDto.Password)
        //            //            ? adminDto.Password.Trim()
        //            //            : "Admin@123";

        //            //        string fullNameToUse = !string.IsNullOrWhiteSpace(adminDto.FullName)
        //            //            ? adminDto.FullName.Trim()
        //            //            : adminDto.Email!.Split('@')[0];

        //            //        var newAdmin = new Admin
        //            //        {
        //            //            FullName = fullNameToUse,
        //            //            Email = adminDto.Email!.Trim(),
        //            //            Password = BCrypt.Net.BCrypt.HashPassword(passwordToUse),
        //            //            PhoneNumber = adminDto.PhoneNumber?.Trim(),
        //            //            IsActive = adminDto.IsActive,
        //            //            Role = "Admin",
        //            //            OrganizationId = org.Id,
        //            //            OrganizationName = org.OrganizationName,
        //            //            CreatedAt = DateTime.UtcNow
        //            //        };

        //            //        await _context.Admins.AddAsync(newAdmin);
        //            //    }
        //            //}
        //            //    foreach (var adminDto in dto.Admins.Where(a => !a.IsDeleted))
        //            //    {
        //            //        string? trimmedEmail = adminDto.Email?.Trim().ToLower();

        //            //        Admin? admin = null;

        //            //        // EXISTING ADMIN: identify by ID globally
        //            //        if (adminDto.Id.HasValue && adminDto.Id.Value > 0)
        //            //        {
        //            //            admin = await _context.Admins
        //            //                .FirstOrDefaultAsync(a => a.Id == adminDto.Id.Value);
        //            //        }

        //            //        // Optional fallback: identify by email only when no ID exists
        //            //        if (admin == null &&
        //            //            !adminDto.Id.HasValue &&
        //            //            !string.IsNullOrWhiteSpace(trimmedEmail))
        //            //        {
        //            //            admin = await _context.Admins
        //            //                .FirstOrDefaultAsync(a =>
        //            //                    a.Email.ToLower() == trimmedEmail);
        //            //        }

        //            //        // ==========================================
        //            //        // EXISTING ADMIN
        //            //        // ==========================================
        //            //        if (admin != null)
        //            //        {
        //            //            // Only check email if the email is actually being changed
        //            //            if (!string.IsNullOrWhiteSpace(trimmedEmail) &&
        //            //                !string.Equals(
        //            //                    admin.Email?.Trim(),
        //            //                    adminDto.Email?.Trim(),
        //            //                    StringComparison.OrdinalIgnoreCase))
        //            //            {
        //            //                var emailExists = await _context.Admins
        //            //                    .AnyAsync(a =>
        //            //                        a.Email.ToLower() == trimmedEmail &&
        //            //                        a.Id != admin.Id);

        //            //                if (emailExists)
        //            //                {
        //            //                    throw new InvalidOperationException(
        //            //                        $"An admin with email '{adminDto.Email}' already exists.");
        //            //                }

        //            //                admin.Email = adminDto.Email!.Trim();
        //            //            }

        //            //            if (!string.IsNullOrWhiteSpace(adminDto.FullName))
        //            //                admin.FullName = adminDto.FullName.Trim();

        //            //            if (adminDto.PhoneNumber != null)
        //            //                admin.PhoneNumber = adminDto.PhoneNumber.Trim();

        //            //            admin.IsActive = adminDto.IsActive;

        //            //            if (!string.IsNullOrWhiteSpace(adminDto.Password))
        //            //            {
        //            //                admin.Password =
        //            //                    BCrypt.Net.BCrypt.HashPassword(
        //            //                        adminDto.Password.Trim());
        //            //            }

        //            //            // THIS IS THE IMPORTANT PART
        //            //            admin.OrganizationId = org.Id;
        //            //            admin.OrganizationName = org.OrganizationName;
        //            //            admin.Role = "Admin";
        //            //        }

        //            //        // ==========================================
        //            //        // NEW ADMIN
        //            //        // ==========================================
        //            //        else if (!string.IsNullOrWhiteSpace(adminDto.Email))
        //            //        {
        //            //            var emailExists = await _context.Admins
        //            //                .AnyAsync(a =>
        //            //                    a.Email.ToLower() == trimmedEmail);

        //            //            if (emailExists)
        //            //            {
        //            //                throw new InvalidOperationException(
        //            //                    $"An admin with email '{adminDto.Email}' already exists.");
        //            //            }

        //            //            string passwordToUse =
        //            //                !string.IsNullOrWhiteSpace(adminDto.Password)
        //            //                    ? adminDto.Password.Trim()
        //            //                    : "Admin@123";

        //            //            string fullNameToUse =
        //            //                !string.IsNullOrWhiteSpace(adminDto.FullName)
        //            //                    ? adminDto.FullName.Trim()
        //            //                    : adminDto.Email!.Split('@')[0];

        //            //            var newAdmin = new Admin
        //            //            {
        //            //                FullName = fullNameToUse,
        //            //                Email = adminDto.Email!.Trim(),
        //            //                Password = BCrypt.Net.BCrypt.HashPassword(passwordToUse),
        //            //                PhoneNumber = adminDto.PhoneNumber?.Trim(),
        //            //                IsActive = adminDto.IsActive,
        //            //                Role = "Admin",
        //            //                OrganizationId = org.Id,
        //            //                OrganizationName = org.OrganizationName,
        //            //                CreatedAt = DateTime.UtcNow
        //            //            };

        //            //            await _context.Admins.AddAsync(newAdmin);
        //            //        }
        //            //    }
        //            //}
        //            foreach (var adminDto in dto.Admins.Where(a => !a.IsDeleted))
        //            {
        //                string? trimmedEmail = adminDto.Email?.Trim().ToLower();
        //                Admin? admin = null;

        //                // 1. Identify by ID if valid
        //                if (adminDto.Id.HasValue && adminDto.Id.Value > 0)
        //                {
        //                    admin = await _context.Admins
        //                        .FirstOrDefaultAsync(a => a.Id == adminDto.Id.Value);
        //                }

        //                // 2. Fallback: Identify existing admin globally by email
        //                if (admin == null && !string.IsNullOrWhiteSpace(trimmedEmail))
        //                {
        //                    admin = await _context.Admins
        //                        .FirstOrDefaultAsync(a => a.Email.ToLower() == trimmedEmail);
        //                }

        //                // ==========================================
        //                // EXISTING ADMIN -> UPDATE & REASSIGN
        //                // ==========================================
        //                if (admin != null)
        //                {
        //                    // Only check duplicate if email is actively being changed to another email
        //                    if (!string.IsNullOrWhiteSpace(trimmedEmail) &&
        //                        !string.Equals(admin.Email?.Trim(), adminDto.Email?.Trim(), StringComparison.OrdinalIgnoreCase))
        //                    {
        //                        var emailExists = await _context.Admins
        //                            .AnyAsync(a => a.Email.ToLower() == trimmedEmail && a.Id != admin.Id);

        //                        if (emailExists)
        //                        {
        //                            throw new InvalidOperationException($"An admin with email '{adminDto.Email}' already exists.");
        //                        }

        //                        admin.Email = adminDto.Email!.Trim();
        //                    }

        //                    if (!string.IsNullOrWhiteSpace(adminDto.FullName))
        //                        admin.FullName = adminDto.FullName.Trim();

        //                    if (adminDto.PhoneNumber != null)
        //                        admin.PhoneNumber = adminDto.PhoneNumber.Trim();

        //                    admin.IsActive = adminDto.IsActive;

        //                    if (!string.IsNullOrWhiteSpace(adminDto.Password))
        //                    {
        //                        admin.Password = adminDto.Password.Trim();
        //                    }

        //                    // Assign to organization
        //                    admin.OrganizationId = org.Id;
        //                    admin.OrganizationName = org.OrganizationName;
        //                    admin.Role = "Admin";

        //                    // PRESERVE EMPLOYEES: Update all existing employees of this Admin to the new OrganizationId
        //                    var adminEmployees = await _context.Employees
        //                        .Where(e => e.AdminId == admin.Id)
        //                        .ToListAsync();

        //                    foreach (var emp in adminEmployees)
        //                    {
        //                        emp.OrganizationId = org.Id;
        //                    }
        //                }
        //                // ==========================================
        //                // NEW ADMIN -> CREATE
        //                // ==========================================
        //                else if (!string.IsNullOrWhiteSpace(adminDto.Email))
        //                {
        //                    var emailExists = await _context.Admins
        //                        .AnyAsync(a => a.Email.ToLower() == trimmedEmail);

        //                    if (emailExists)
        //                    {
        //                        throw new InvalidOperationException($"An admin with email '{adminDto.Email}' already exists.");
        //                    }

        //                    string passwordToUse = !string.IsNullOrWhiteSpace(adminDto.Password)
        //                        ? adminDto.Password.Trim()
        //                        : "Admin@123";

        //                    string fullNameToUse = !string.IsNullOrWhiteSpace(adminDto.FullName)
        //                        ? adminDto.FullName.Trim()
        //                        : adminDto.Email!.Split('@')[0];

        //                    var newAdmin = new Admin
        //                    {
        //                        FullName = fullNameToUse,
        //                        Email = adminDto.Email!.Trim(),
        //                        Password = passwordToUse,
        //                        PhoneNumber = adminDto.PhoneNumber?.Trim(),
        //                        IsActive = adminDto.IsActive,
        //                        Role = "Admin",
        //                        OrganizationId = org.Id,
        //                        OrganizationName = org.OrganizationName,
        //                        CreatedAt = DateTime.UtcNow
        //                    };

        //                    await _context.Admins.AddAsync(newAdmin);
        //                }
        //            }

        //            // Also process any standalone AdminIds passed in dto
        //            if (dto.AdminIds != null && dto.AdminIds.Any())
        //            {
        //                var explicitAdmins = await _context.Admins
        //                    .Where(a => dto.AdminIds.Contains(a.Id))
        //                    .ToListAsync();

        //                foreach (var extraAdmin in explicitAdmins)
        //                {
        //                    extraAdmin.OrganizationId = org.Id;
        //                    extraAdmin.OrganizationName = org.OrganizationName;

        //                    var extraAdminEmployees = await _context.Employees
        //                        .Where(e => e.AdminId == extraAdmin.Id)
        //                        .ToListAsync();

        //                    foreach (var emp in extraAdminEmployees)
        //                    {
        //                        emp.OrganizationId = org.Id;
        //                    }
        //                }
        //                 }
        //        }
        //    }

        //    // ==========================================
        //    // 3. SYNC ORGANIZATION NAME WITH ALL ADMINS
        //    // ============================================================

        //        if (!string.Equals(oldOrganizationName, org.OrganizationName, StringComparison.Ordinal))
        //    {
        //        var organizationAdmins = await _context.Admins
        //            .Where(a => a.OrganizationId == org.Id)
        //            .ToListAsync();

        //        foreach (var admin in organizationAdmins)
        //        {
        //            admin.OrganizationName = org.OrganizationName;
        //        }
        //    }

        //    // ==========================================
        //    // 4. SAVE CHANGES
        //    // ==========================================

        //    await _context.SaveChangesAsync();

        //    // ==========================================
        //    // 5. AUDIT LOG
        //    // ==========================================

        //    await _auditLogService.LogAsync(
        //        action: "Update",
        //        module: "Organizations",
        //        entityId: org.Id.ToString(),
        //        description: $"Updated organization '{org.OrganizationName}' (ID: {org.Id})",
        //        oldValue: oldValue,
        //        newValue: JsonSerializer.Serialize(new
        //        {
        //            Organization = dto.OrganizationName,
        //            AdminUpdated = hasAdminSync
        //        }),
        //        user: user,
        //        ipAddress: ipAddress);


        //    // ==========================================
        //    // 6. RETURN UPDATED ORGANIZATION
        //    // ==========================================

        //    return await GetOrganizationById(org.Id);
        //}

        public async Task<SuperAdminOrgDto?> UpdateOrganization(
    int id,
    UpdateOrganizationDto dto,
    ClaimsPrincipal? user,
    string? ipAddress)
        {
            // ==========================================
            // 1. FIND ORGANIZATION
            // ==========================================

            var org = await _context.Organizations
                .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

            if (org == null)
                return null;

            // Store old organization values for audit log
            string oldValue = JsonSerializer.Serialize(new
            {
                org.OrganizationName,
                org.OrganizationCode,
                org.ContactPerson,
                org.Email,
                org.PhoneNumber,
                org.Address,
                org.City,
                org.State,
                org.Country,
                org.Status,
                org.DatabaseName,
                org.DbHost,
                org.DbPort,
                org.DbUser
            });

            var oldOrganizationName = org.OrganizationName;

            // ==========================================
            // 2. DETERMINE WHETHER ADMIN SYNC IS REQUIRED
            // ==========================================

            bool hasAdminSync =
                (dto.Admins != null && dto.Admins.Any()) ||
                (dto.AdminIds != null && dto.AdminIds.Any()) ||
                (dto.DeletedAdminIds != null && dto.DeletedAdminIds.Any()) ||
                (dto.RemovedAdminIds != null && dto.RemovedAdminIds.Any());

            // ==========================================
            // 3. VALIDATE ALL ADMIN ASSIGNMENTS FIRST
            // ==========================================
            // IMPORTANT:
            // Do this BEFORE changing the organization or
            // assigning any admins.
            //
            // Rule:
            // - Admin.OrganizationId == null
            //      -> ALLOW
            //
            // - Admin.OrganizationId == current org.Id
            //      -> ALLOW
            //
            // - Admin.OrganizationId != null AND
            //   Admin.OrganizationId != current org.Id
            //      -> BLOCK
            // ==========================================

            if (hasAdminSync)
            {
                // ------------------------------------------
                // Validate admins coming through dto.Admins
                // ------------------------------------------

                if (dto.Admins != null)
                {
                    foreach (var adminDto in dto.Admins.Where(a => !a.IsDeleted))
                    {
                        string? trimmedEmail =
                            adminDto.Email?.Trim().ToLower();

                        Admin? admin = null;

                        // ------------------------------------------
                        // 1. Identify existing admin by ID
                        // ------------------------------------------

                        if (adminDto.Id.HasValue && adminDto.Id.Value > 0)
                        {
                            admin = await _context.Admins
                                .FirstOrDefaultAsync(a =>
                                    a.Id == adminDto.Id.Value);
                        }

                        // ------------------------------------------
                        // 2. If no ID match, identify by email
                        // ------------------------------------------

                        if (admin == null &&
                            !string.IsNullOrWhiteSpace(trimmedEmail))
                        {
                            admin = await _context.Admins
                                .FirstOrDefaultAsync(a =>
                                    a.Email != null &&
                                    a.Email.ToLower() == trimmedEmail);
                        }

                        // ------------------------------------------
                        // EXISTING ADMIN
                        // ------------------------------------------

                        if (admin != null)
                        {
                            // ==========================================
                            // BLOCK ADMIN REASSIGNMENT
                            // ==========================================

                            if (admin.OrganizationId.HasValue &&
                                admin.OrganizationId.Value != org.Id)
                            {
                                throw new InvalidOperationException(
                                    $"Admin '{admin.Email}' is already present in another organization.");
                            }

                            // ==========================================
                            // CHECK DUPLICATE EMAIL
                            // ==========================================

                            if (!string.IsNullOrWhiteSpace(trimmedEmail) &&
                                !string.Equals(
                                    admin.Email?.Trim(),
                                    adminDto.Email?.Trim(),
                                    StringComparison.OrdinalIgnoreCase))
                            {
                                var emailExists = await _context.Admins
                                    .AnyAsync(a =>
                                        a.Email != null &&
                                        a.Email.ToLower() == trimmedEmail &&
                                        a.Id != admin.Id);

                                if (emailExists)
                                {
                                    throw new InvalidOperationException(
                                        $"An admin with email '{adminDto.Email}' already exists.");
                                }
                            }
                        }
                        else
                        {
                            // ==========================================
                            // NEW ADMIN
                            // ==========================================
                            //
                            // If there is no existing admin record,
                            // it is safe to create one.
                            //
                            // However, check email once more globally
                            // to prevent duplicate email records.
                            // ==========================================

                            if (!string.IsNullOrWhiteSpace(trimmedEmail))
                            {
                                var emailExists = await _context.Admins
                                    .AnyAsync(a =>
                                        a.Email != null &&
                                        a.Email.ToLower() == trimmedEmail);

                                if (emailExists)
                                {
                                    throw new InvalidOperationException(
                                        $"An admin with email '{adminDto.Email}' already exists.");
                                }
                            }
                        }
                    }
                }

                // ------------------------------------------
                // Validate admins coming through dto.AdminIds
                // ------------------------------------------

                if (dto.AdminIds != null && dto.AdminIds.Any())
                {
                    var explicitAdmins = await _context.Admins
                        .Where(a => dto.AdminIds.Contains(a.Id))
                        .ToListAsync();

                    foreach (var extraAdmin in explicitAdmins)
                    {
                        // ==========================================
                        // BLOCK ADMIN REASSIGNMENT
                        // ==========================================

                        if (extraAdmin.OrganizationId.HasValue &&
                            extraAdmin.OrganizationId.Value != org.Id)
                        {
                            throw new InvalidOperationException(
                                $"Admin '{extraAdmin.Email}' is already present in another organization.");
                        }
                    }
                }
            }

            // ==========================================
            // 4. UPDATE ORGANIZATION
            // ==========================================

            org.OrganizationName = dto.OrganizationName.Trim();
            org.OrganizationCode = dto.OrganizationCode?.Trim();
            org.ContactPerson = dto.ContactPerson?.Trim();
            org.Email = dto.Email?.Trim();
            org.PhoneNumber = dto.PhoneNumber?.Trim();
            org.Address = dto.Address?.Trim();
            org.City = dto.City?.Trim();
            org.State = dto.State?.Trim();
            org.Country = dto.Country?.Trim();

            if (!string.IsNullOrWhiteSpace(dto.Status))
            {
                org.Status = dto.Status.Trim();
            }

            if (!string.IsNullOrWhiteSpace(dto.DatabaseName))
            {
                org.DatabaseName = dto.DatabaseName.Trim();
            }
            if (!string.IsNullOrWhiteSpace(dto.DbHost))
            {
                org.DbHost = dto.DbHost.Trim();
            }
            if (dto.DbPort.HasValue && dto.DbPort.Value > 0)
            {
                org.DbPort = dto.DbPort.Value;
            }
            if (!string.IsNullOrWhiteSpace(dto.DbUser))
            {
                org.DbUser = dto.DbUser.Trim();
            }
            if (!string.IsNullOrWhiteSpace(dto.DbPassword))
            {
                org.DbPassword = dto.DbPassword.Trim();
            }

            org.UpdatedDate = DateTime.UtcNow;

            // ==========================================
            // 5. SYNC ORGANIZATION ADMINS
            // ==========================================

            if (hasAdminSync)
            {
                // ------------------------------------------
                // Fetch all admins currently linked to
                // this organization
                // ------------------------------------------

                var existingOrgAdmins = await _context.Admins
                    .Where(a => a.OrganizationId == id)
                    .ToListAsync();

                // ------------------------------------------
                // 1. Explicitly requested deletions
                // ------------------------------------------

                var explicitDeleteIds = new HashSet<int>();

                if (dto.DeletedAdminIds != null)
                {
                    foreach (var delId in dto.DeletedAdminIds
                        .Where(x => x > 0))
                    {
                        explicitDeleteIds.Add(delId);
                    }
                }

                if (dto.RemovedAdminIds != null)
                {
                    foreach (var remId in dto.RemovedAdminIds
                        .Where(x => x > 0))
                    {
                        explicitDeleteIds.Add(remId);
                    }
                }

                if (dto.Admins != null)
                {
                    foreach (var delAdmin in dto.Admins
                        .Where(a =>
                            a.IsDeleted &&
                            a.Id.HasValue &&
                            a.Id.Value > 0))
                    {
                        explicitDeleteIds.Add(delAdmin.Id!.Value);
                    }
                }

                // ------------------------------------------
                // 2. Retained admin identifiers
                // ------------------------------------------

                var retainedAdminIds = new HashSet<int>();

                var retainedEmails =
                    new HashSet<string>(
                        StringComparer.OrdinalIgnoreCase);

                if (dto.AdminIds != null)
                {
                    foreach (var adminId in dto.AdminIds
                        .Where(x => x > 0))
                    {
                        if (!explicitDeleteIds.Contains(adminId))
                        {
                            retainedAdminIds.Add(adminId);
                        }
                    }
                }

                if (dto.Admins != null)
                {
                    foreach (var adminDto in dto.Admins
                        .Where(a => !a.IsDeleted))
                    {
                        if (adminDto.Id.HasValue &&
                            adminDto.Id.Value > 0 &&
                            !explicitDeleteIds.Contains(adminDto.Id.Value))
                        {
                            retainedAdminIds.Add(adminDto.Id.Value);
                        }

                        if (!string.IsNullOrWhiteSpace(adminDto.Email))
                        {
                            retainedEmails.Add(
                                adminDto.Email.Trim().ToLower());
                        }
                    }
                }

                // ------------------------------------------
                // 3. Find admins to remove
                // ------------------------------------------

                var removedAdmins = new List<Admin>();

                // A. Explicitly deleted admins
                if (explicitDeleteIds.Any())
                {
                    var matchingExplicit =
                        existingOrgAdmins
                            .Where(a =>
                                explicitDeleteIds.Contains(a.Id))
                            .ToList();

                    removedAdmins.AddRange(matchingExplicit);
                }

                // B. Admins omitted from retained list
                if (retainedAdminIds.Any() ||
                    retainedEmails.Any())
                {
                    var omitted = existingOrgAdmins
                        .Where(a =>
                            !retainedAdminIds.Contains(a.Id) &&
                            !retainedEmails.Contains(
                                a.Email.Trim().ToLower()) &&
                            !removedAdmins.Contains(a))
                        .ToList();

                    removedAdmins.AddRange(omitted);
                }

                var remainingAdmins = existingOrgAdmins
                    .Where(a => !removedAdmins.Contains(a))
                    .ToList();

                var activeIncomingAdmins = dto.Admins?
                    .Where(a => !a.IsDeleted)
                    .ToList() ?? new List<UpdateOrganizationAdminDto>();

                // RULE: Cannot leave organization with 0 admins
                if (!remainingAdmins.Any() && !activeIncomingAdmins.Any() && existingOrgAdmins.Any())
                {
                    throw new InvalidOperationException("Cannot remove the last admin in the organization. Please keep or add at least one admin for the organization.");
                }

                var fallbackAdmin = remainingAdmins.FirstOrDefault();

                // ------------------------------------------
                // 4. Safely unassign removed admins and reassign employees (Option A)
                // ------------------------------------------

                if (removedAdmins.Any())
                {
                    foreach (var removedAdmin in removedAdmins)
                    {
                        removedAdmin.OrganizationId = null;
                        removedAdmin.OrganizationName = null;

                        // Reassign employees to fallback admin (if tenant tables exist)
                        try
                        {
                            var linkedEmployees = await _context.Employees
                                .Where(e => e.AdminId == removedAdmin.Id && e.OrganizationId == org.Id)
                                .ToListAsync();

                            foreach (var emp in linkedEmployees)
                            {
                                if (fallbackAdmin != null)
                                {
                                    emp.AdminId = fallbackAdmin.Id;
                                }
                                // emp.OrganizationId remains org.Id
                            }

                            var linkedBranches = await _context.Branches
                                .Where(b => b.AdminId == removedAdmin.Id && b.OrganizationId == org.Id)
                                .ToListAsync();

                            foreach (var branch in linkedBranches)
                            {
                                if (fallbackAdmin != null)
                                {
                                    branch.AdminId = fallbackAdmin.Id;
                                }
                            }
                        }
                        catch
                        {
                            // In multi-tenancy, employees and branches belong to tenant databases
                        }
                    }
                }

                // ------------------------------------------
                // 5. Process dto.Admins
                // ------------------------------------------

                if (dto.Admins != null)
                {
                    foreach (var adminDto in dto.Admins
                        .Where(a => !a.IsDeleted))
                    {
                        string? trimmedEmail =
                            adminDto.Email?.Trim().ToLower();

                        Admin? admin = null;

                        // ------------------------------------------
                        // Identify by ID
                        // ------------------------------------------

                        if (adminDto.Id.HasValue &&
                            adminDto.Id.Value > 0)
                        {
                            admin = await _context.Admins
                                .FirstOrDefaultAsync(a =>
                                    a.Id == adminDto.Id.Value);
                        }

                        // ------------------------------------------
                        // Fallback: identify by email
                        // ------------------------------------------

                        if (admin == null &&
                            !string.IsNullOrWhiteSpace(trimmedEmail))
                        {
                            admin = await _context.Admins
                                .FirstOrDefaultAsync(a =>
                                    a.Email != null &&
                                    a.Email.ToLower() == trimmedEmail);
                        }

                        // ==========================================
                        // EXISTING ADMIN
                        // ==========================================

                        if (admin != null)
                        {
                            // ==========================================
                            // FINAL SAFETY CHECK
                            // ==========================================
                            //
                            // This prevents an admin from Organization A
                            // being moved to Organization B.
                            // ==========================================

                            if (admin.OrganizationId.HasValue &&
                                admin.OrganizationId.Value != org.Id)
                            {
                                throw new InvalidOperationException(
                                    $"Admin '{admin.Email}' is already present in another organization.");
                            }

                            // ------------------------------------------
                            // Check duplicate email only when changing
                            // the email
                            // ------------------------------------------

                            if (!string.IsNullOrWhiteSpace(trimmedEmail) &&
                                !string.Equals(
                                    admin.Email?.Trim(),
                                    adminDto.Email?.Trim(),
                                    StringComparison.OrdinalIgnoreCase))
                            {
                                var emailExists = await _context.Admins
                                    .AnyAsync(a =>
                                        a.Email != null &&
                                        a.Email.ToLower() == trimmedEmail &&
                                        a.Id != admin.Id);

                                if (emailExists)
                                {
                                    throw new InvalidOperationException(
                                        $"An admin with email '{adminDto.Email}' already exists.");
                                }

                                admin.Email = adminDto.Email!.Trim();
                            }

                            // ------------------------------------------
                            // Update admin details
                            // ------------------------------------------

                            if (!string.IsNullOrWhiteSpace(adminDto.FullName))
                            {
                                admin.FullName =
                                    adminDto.FullName.Trim();
                            }

                            if (adminDto.PhoneNumber != null)
                            {
                                admin.PhoneNumber =
                                    adminDto.PhoneNumber.Trim();
                            }

                            admin.IsActive = adminDto.IsActive;

                            if (!string.IsNullOrWhiteSpace(adminDto.Password))
                            {
                                admin.Password =
                                    adminDto.Password.Trim();
                            }

                            // ------------------------------------------
                            // Assign to current organization
                            // ------------------------------------------
                            //
                            // Safe because the organization conflict
                            // check was already performed.
                            // ------------------------------------------

                            admin.OrganizationId = org.Id;
                            admin.OrganizationName = org.OrganizationName;
                            admin.Role = "Admin";

                            // Preserve employees
                            try
                            {
                                var adminEmployees =
                                    await _context.Employees
                                        .Where(e => e.AdminId == admin.Id)
                                        .ToListAsync();

                                foreach (var emp in adminEmployees)
                                {
                                    emp.OrganizationId = org.Id;
                                }
                            }
                            catch
                            {
                                // In multi-tenancy, employees belong to tenant databases
                            }
                        }

                        // ==========================================
                        // NEW ADMIN
                        // ==========================================

                        else if (!string.IsNullOrWhiteSpace(adminDto.Email))
                        {
                            var emailExists =
                                await _context.Admins
                                    .AnyAsync(a =>
                                        a.Email != null &&
                                        a.Email.ToLower() ==
                                        trimmedEmail);

                            if (emailExists)
                            {
                                throw new InvalidOperationException(
                                    $"An admin with email '{adminDto.Email}' already exists.");
                            }

                            string passwordToUse =
                                !string.IsNullOrWhiteSpace(adminDto.Password)
                                    ? adminDto.Password.Trim()
                                    : "Admin@123";

                            string fullNameToUse =
                                !string.IsNullOrWhiteSpace(adminDto.FullName)
                                    ? adminDto.FullName.Trim()
                                    : adminDto.Email!
                                        .Split('@')[0];

                            var newAdmin = new Admin
                            {
                                FullName = fullNameToUse,
                                Email = adminDto.Email!.Trim(),
                                Password = passwordToUse,
                                PhoneNumber = adminDto.PhoneNumber?.Trim(),
                                IsActive = adminDto.IsActive,
                                Role = "Admin",
                                OrganizationId = org.Id,
                                OrganizationName = org.OrganizationName,
                                CreatedAt = DateTime.UtcNow
                            };

                            await _context.Admins.AddAsync(newAdmin);
                        }
                    }
                }

                // ------------------------------------------
                // 6. Process standalone AdminIds
                // ------------------------------------------

                if (dto.AdminIds != null &&
                    dto.AdminIds.Any())
                {
                    var explicitAdmins =
                        await _context.Admins
                            .Where(a =>
                                dto.AdminIds.Contains(a.Id))
                            .ToListAsync();

                    foreach (var extraAdmin in explicitAdmins)
                    {
                        // ==========================================
                        // FINAL SAFETY CHECK
                        // ==========================================

                        if (extraAdmin.OrganizationId.HasValue &&
                            extraAdmin.OrganizationId.Value != org.Id)
                        {
                            throw new InvalidOperationException(
                                $"Admin '{extraAdmin.Email}' is already present in another organization.");
                        }

                        // Safe assignment
                        extraAdmin.OrganizationId = org.Id;
                        extraAdmin.OrganizationName =
                            org.OrganizationName;

                        // Preserve employees
                        try
                        {
                            var extraAdminEmployees =
                                await _context.Employees
                                    .Where(e =>
                                        e.AdminId == extraAdmin.Id)
                                    .ToListAsync();

                            foreach (var emp in extraAdminEmployees)
                            {
                                emp.OrganizationId = org.Id;
                            }
                        }
                        catch
                        {
                            // In multi-tenancy, employees belong to tenant databases
                        }
                    }
                }
            }

            // ==========================================
            // 7. SYNC ORGANIZATION NAME WITH ALL ADMINS
            // ==========================================

            if (!string.Equals(
                oldOrganizationName,
                org.OrganizationName,
                StringComparison.Ordinal))
            {
                var organizationAdmins =
                    await _context.Admins
                        .Where(a =>
                            a.OrganizationId == org.Id)
                        .ToListAsync();

                foreach (var admin in organizationAdmins)
                {
                    admin.OrganizationName =
                        org.OrganizationName;
                }
            }

            // ==========================================
            // 8. SAVE CHANGES
            // ==========================================

            await _context.SaveChangesAsync();

            // Sync updated organization details to tenant database
            await SyncOrganizationToTenantDatabaseAsync(org);

            // ==========================================
            // 9. AUDIT LOG
            // ==========================================

            await _auditLogService.LogAsync(
                action: "Update",
                module: "Organizations",
                entityId: org.Id.ToString(),
                description:
                    $"Updated organization '{org.OrganizationName}' (ID: {org.Id})",
                oldValue: oldValue,
                newValue: JsonSerializer.Serialize(new
                {
                    Organization = dto.OrganizationName,
                    AdminUpdated = hasAdminSync
                }),
                user: user,
                ipAddress: ipAddress);

            // ==========================================
            // 10. RETURN UPDATED ORGANIZATION
            // ==========================================

            return await GetOrganizationById(org.Id);
        }

        public async Task<bool> UpdateOrganizationStatus(int id, UpdateEntityStatusDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            var org = await _context.Organizations.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (org == null) return false;

            string previousStatus = org.Status;
            string newStatus = !string.IsNullOrWhiteSpace(dto.Status)
                ? dto.Status
                : (dto.IsActive.HasValue && dto.IsActive.Value ? "Active" : "Inactive");

            org.Status = newStatus;
            org.UpdatedDate = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            await _auditLogService.LogStatusChangeAsync(
                entityType: "Organization",
                entityId: org.Id.ToString(),
                previousStatus: previousStatus,
                newStatus: newStatus,
                reason: dto.Reason,
                user: user);

            await _auditLogService.LogAsync(
                action: "StatusChange",
                module: "Organizations",
                entityId: org.Id.ToString(),
                description: $"Changed status of organization '{org.OrganizationName}' from '{previousStatus}' to '{newStatus}'. Reason: {dto.Reason ?? "None"}",
                oldValue: previousStatus,
                newValue: newStatus,
                user: user,
                ipAddress: ipAddress);

            if (newStatus == "Inactive" || newStatus == "Suspended")
            {
                await _auditLogService.CreateSuperAdminNotificationAsync(
                    title: "Organization Deactivated",
                    message: $"Organization '{org.OrganizationName}' has been marked as {newStatus}.",
                    type: "Warning");
            }

            return true;
        }

        public async Task<(bool Success, string Message)> DeleteOrganization(int id, ClaimsPrincipal? user, string? ipAddress)
        {
            var org = await _context.Organizations.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (org == null)
            {
                return (false, "Organization not found.");
            }

            // Check if organization has active admins or employees
            int linkedAdmins = await _context.Admins.CountAsync(a => a.OrganizationId == id);
            int linkedEmployees = await GetTenantEmployeeCountAsync(id);

            if (linkedAdmins > 0 || linkedEmployees > 0)
            {
                // Soft delete according to business rules
                org.IsDeleted = true;
                org.Status = "Inactive";
                org.UpdatedDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();

                await _auditLogService.LogAsync(
                    action: "SoftDelete",
                    module: "Organizations",
                    entityId: org.Id.ToString(),
                    description: $"Soft-deleted organization '{org.OrganizationName}' due to {linkedAdmins} existing admins and {linkedEmployees} employees.",
                    user: user,
                    ipAddress: ipAddress);

                return (true, "Organization soft-deleted successfully (retained for data integrity).");
            }

            // Safe to fully remove
            org.IsDeleted = true;
            org.Status = "Inactive";
            org.UpdatedDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogAsync(
                action: "Delete",
                module: "Organizations",
                entityId: org.Id.ToString(),
                description: $"Deleted organization '{org.OrganizationName}' (ID: {org.Id})",
                user: user,
                ipAddress: ipAddress);

            return (true, "Organization deleted successfully.");
        }

        // =========================================================
        // 3b. ORGANIZATION SUBSCRIPTION MANAGEMENT
        // =========================================================
        public async Task<OrganizationSubscriptionDto> CreateOrganizationSubscription(CreateOrganizationSubscriptionDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            if (dto.MaxUsers <= 0)
                throw new ArgumentException("Maximum users must be greater than zero.");

            if (dto.EndDate <= dto.StartDate)
                throw new ArgumentException("End date must be greater than start date.");

            var org = await _context.Organizations
                .FirstOrDefaultAsync(x => x.Id == dto.OrganizationId && !x.IsDeleted);

            if (org == null)
                throw new KeyNotFoundException($"Organization with ID {dto.OrganizationId} not found.");

            // Calculate existing employees in organization
            int currentUsers = await GetTenantEmployeeCountAsync(org);


            if (dto.MaxUsers < currentUsers)
            {
                throw new InvalidOperationException($"Cannot set plan limit to {dto.MaxUsers}. Organization '{org.OrganizationName}' currently has {currentUsers} employees.");
            }

            // Deactivate any existing active subscriptions for this organization
            var existingSubs = await _context.OrganizationSubscriptions
                .Where(s => s.OrganizationId == dto.OrganizationId && s.IsActive)
                .ToListAsync();

            foreach (var sub in existingSubs)
            {
                sub.IsActive = false;
                sub.UpdatedDate = DateTime.UtcNow;
                sub.UpdatedBy = user?.FindFirst(ClaimTypes.Email)?.Value ?? "SuperAdmin";
            }

            string userEmail = user?.FindFirst(ClaimTypes.Email)?.Value ?? "SuperAdmin";

            var newSub = new OrganizationSubscription
            {
                OrganizationId = dto.OrganizationId,
                MaxUsers = dto.MaxUsers,
                StartDate = dto.StartDate,
                EndDate = dto.EndDate,
                IsActive = dto.IsActive,
                PlanName = dto.PlanName?.Trim() ?? "Standard",
                BillingCycle = dto.BillingCycle?.Trim() ?? "Monthly",
                Price = dto.Price,
                CreatedDate = DateTime.UtcNow,
                CreatedBy = userEmail
            };

            await _context.OrganizationSubscriptions.AddAsync(newSub);
            await _context.SaveChangesAsync();

            await _auditLogService.LogAsync(
                action: "CreateSubscription",
                module: "OrganizationSubscriptions",
                entityId: newSub.Id.ToString(),
                description: $"Created subscription for organization '{org.OrganizationName}' (ID: {org.Id}): {newSub.MaxUsers} members, Plan: {newSub.PlanName}, Expires: {newSub.EndDate:yyyy-MM-dd}",
                newValue: JsonSerializer.Serialize(dto),
                user: user,
                ipAddress: ipAddress);

            int remainingUsers = Math.Max(0, newSub.MaxUsers - currentUsers);
            double usagePct = newSub.MaxUsers > 0 ? Math.Round(((double)currentUsers / newSub.MaxUsers) * 100, 2) : 0;
            bool isExpired = newSub.EndDate < DateTime.UtcNow;

            return new OrganizationSubscriptionDto
            {
                Id = newSub.Id,
                OrganizationId = newSub.OrganizationId,
                OrganizationName = org.OrganizationName,
                OrganizationCode = org.OrganizationCode,
                MaxUsers = newSub.MaxUsers,
                CurrentUsers = currentUsers,
                RemainingUsers = remainingUsers,
                UsagePercentage = usagePct,
                StartDate = newSub.StartDate,
                EndDate = newSub.EndDate,
                IsActive = newSub.IsActive,
                IsExpired = isExpired,
                PlanName = newSub.PlanName,
                BillingCycle = newSub.BillingCycle,
                Price = newSub.Price,
                CreatedDate = newSub.CreatedDate,
                CreatedBy = newSub.CreatedBy
            };
        }

        public async Task<OrganizationSubscriptionDto?> GetOrganizationSubscription(int organizationId)
        {
            var org = await _context.Organizations
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == organizationId && !x.IsDeleted);

            if (org == null) return null;

            var sub = await _context.OrganizationSubscriptions
                .AsNoTracking()
                .Where(s => s.OrganizationId == organizationId)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync();

            var assignedAdminIds = await _context.Admins
                .AsNoTracking()
                .Where(a => a.OrganizationId == organizationId)
                .Select(a => a.Id)
                .ToListAsync();

            var adminSubs = await _context.AdminSubscriptions
                .AsNoTracking()
                .Where(s => assignedAdminIds.Contains(s.AdminId) && s.IsActive)
                .ToListAsync();

            if (sub == null && !adminSubs.Any()) return null;

            int currentUsers = await GetTenantEmployeeCountAsync(org);

            int effectiveMaxUsers = sub?.MaxUsers ?? 0;
            DateTime effectiveStartDate = sub?.StartDate ?? DateTime.MaxValue;
            DateTime effectiveEndDate = sub?.EndDate ?? DateTime.MinValue;

            foreach (var aSub in adminSubs)
            {
                effectiveMaxUsers = Math.Max(effectiveMaxUsers, aSub.MaxUsers);
                if (aSub.StartDate < effectiveStartDate) effectiveStartDate = aSub.StartDate;
                if (aSub.EndDate > effectiveEndDate) effectiveEndDate = aSub.EndDate;
            }

            if (effectiveStartDate == DateTime.MaxValue) effectiveStartDate = sub?.StartDate ?? DateTime.UtcNow;
            if (effectiveEndDate == DateTime.MinValue) effectiveEndDate = sub?.EndDate ?? DateTime.UtcNow;

            int remainingUsers = Math.Max(0, effectiveMaxUsers - currentUsers);
            double usagePct = effectiveMaxUsers > 0 ? Math.Round(((double)currentUsers / effectiveMaxUsers) * 100, 2) : 0;
            bool isExpired = effectiveEndDate < DateTime.UtcNow;
            bool isActive = effectiveEndDate >= DateTime.UtcNow;

            return new OrganizationSubscriptionDto
            {
                Id = sub?.Id ?? adminSubs.FirstOrDefault()?.SubscriptionId ?? 0,
                OrganizationId = organizationId,
                OrganizationName = org.OrganizationName,
                OrganizationCode = org.OrganizationCode,
                MaxUsers = effectiveMaxUsers,
                CurrentUsers = currentUsers,
                RemainingUsers = remainingUsers,
                UsagePercentage = usagePct,
                StartDate = effectiveStartDate,
                EndDate = effectiveEndDate,
                IsActive = isActive,
                IsExpired = isExpired,
                PlanName = sub?.PlanName ?? "Combined Plan",
                BillingCycle = sub?.BillingCycle ?? "Custom",
                Price = sub?.Price ?? 0,
                CreatedDate = sub?.CreatedDate ?? org.CreatedDate,
                UpdatedDate = sub?.UpdatedDate,
                CreatedBy = sub?.CreatedBy,
                UpdatedBy = sub?.UpdatedBy
            };
        }

        public async Task<OrganizationSubscriptionDto> UpdateOrganizationSubscription(int organizationId, UpdateOrganizationSubscriptionDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            if (dto.MaxUsers <= 0)
                throw new ArgumentException("Maximum users must be greater than zero.");

            if (dto.EndDate <= dto.StartDate)
                throw new ArgumentException("End date must be greater than start date.");

            var org = await _context.Organizations
                .FirstOrDefaultAsync(x => x.Id == organizationId && !x.IsDeleted);

            if (org == null)
                throw new KeyNotFoundException($"Organization with ID {organizationId} not found.");

            var sub = await _context.OrganizationSubscriptions
                .Where(s => s.OrganizationId == organizationId)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync();

            int currentUsers = await GetTenantEmployeeCountAsync(org);

            if (dto.MaxUsers < currentUsers)
            {
                throw new InvalidOperationException($"Cannot reduce user limit to {dto.MaxUsers}. Organization '{org.OrganizationName}' currently has {currentUsers} active employees.");
            }

            string userEmail = user?.FindFirst(ClaimTypes.Email)?.Value ?? "SuperAdmin";

            if (sub == null)
            {
                // Create new subscription if none existed
                sub = new OrganizationSubscription
                {
                    OrganizationId = organizationId,
                    MaxUsers = dto.MaxUsers,
                    StartDate = dto.StartDate,
                    EndDate = dto.EndDate,
                    IsActive = dto.IsActive,
                    PlanName = dto.PlanName?.Trim() ?? "Standard",
                    BillingCycle = dto.BillingCycle?.Trim() ?? "Monthly",
                    Price = dto.Price,
                    CreatedDate = DateTime.UtcNow,
                    CreatedBy = userEmail
                };
                await _context.OrganizationSubscriptions.AddAsync(sub);
            }
            else
            {
                sub.MaxUsers = dto.MaxUsers;
                sub.StartDate = dto.StartDate;
                sub.EndDate = dto.EndDate;
                //sub.IsActive = dto.IsActive;
                sub.IsActive = sub.EndDate >= DateTime.UtcNow;
                if (!string.IsNullOrWhiteSpace(dto.PlanName)) sub.PlanName = dto.PlanName.Trim();
                if (!string.IsNullOrWhiteSpace(dto.BillingCycle)) sub.BillingCycle = dto.BillingCycle.Trim();
                if (dto.Price.HasValue) sub.Price = dto.Price.Value;
                sub.UpdatedDate = DateTime.UtcNow;
                sub.UpdatedBy = userEmail;
            }

            // Rewrite all assigned Admins' subscriptions to match the updated Organization subscription
            var orgAdminIds = await _context.Admins
                .Where(a => a.OrganizationId == organizationId)
                .Select(a => a.Id)
                .ToListAsync();

            if (orgAdminIds.Any())
            {
                var assignedAdminSubs = await _context.AdminSubscriptions
                    .Where(s => orgAdminIds.Contains(s.AdminId))
                    .ToListAsync();

                foreach (var aSub in assignedAdminSubs)
                {
                    aSub.MaxUsers = sub.MaxUsers;
                    aSub.StartDate = sub.StartDate;
                    aSub.EndDate = sub.EndDate;
                    aSub.IsActive = sub.IsActive;
                }
            }

            await _context.SaveChangesAsync();

            await _auditLogService.LogAsync(
                action: "UpdateSubscription",
                module: "OrganizationSubscriptions",
                entityId: sub.Id.ToString(),
                description: $"Updated subscription for organization '{org.OrganizationName}' (ID: {org.Id}): {sub.MaxUsers} members, Plan: {sub.PlanName}, Expires: {sub.EndDate:yyyy-MM-dd}",
                newValue: JsonSerializer.Serialize(dto),
                user: user,
                ipAddress: ipAddress);

            int remainingUsers = Math.Max(0, sub.MaxUsers - currentUsers);
            double usagePct = sub.MaxUsers > 0 ? Math.Round(((double)currentUsers / sub.MaxUsers) * 100, 2) : 0;
            //bool isExpired = sub.EndDate < DateTime.UtcNow;
            bool isExpired = sub.EndDate < DateTime.UtcNow;

            bool isActive = sub.EndDate >= DateTime.UtcNow;

            return new OrganizationSubscriptionDto
            {
                Id = sub.Id,
                OrganizationId = sub.OrganizationId,
                OrganizationName = org.OrganizationName,
                OrganizationCode = org.OrganizationCode,
                MaxUsers = sub.MaxUsers,
                CurrentUsers = currentUsers,
                RemainingUsers = remainingUsers,
                UsagePercentage = usagePct,
                StartDate = sub.StartDate,
                EndDate = sub.EndDate,
                //IsActive = sub.IsActive,
                //IsExpired = isExpired,
                IsActive = isActive,
                IsExpired = isExpired,
                PlanName = sub.PlanName,
                BillingCycle = sub.BillingCycle,
                Price = sub.Price,
                CreatedDate = sub.CreatedDate,
                UpdatedDate = sub.UpdatedDate,
                CreatedBy = sub.CreatedBy,
                UpdatedBy = sub.UpdatedBy
            };
        }

        public async Task<OrganizationSubscriptionUsageDto> GetOrganizationSubscriptionUsage(int organizationId)
        {
            var org = await _context.Organizations
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == organizationId && !x.IsDeleted);

            if (org == null)
                throw new KeyNotFoundException($"Organization with ID {organizationId} not found.");

            var sub = await _context.OrganizationSubscriptions
                .AsNoTracking()
                .Where(s => s.OrganizationId == organizationId)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync();

            var assignedAdminIds = await _context.Admins
                .AsNoTracking()
                .Where(a => a.OrganizationId == organizationId)
                .Select(a => a.Id)
                .ToListAsync();

            var adminSubs = await _context.AdminSubscriptions
                .AsNoTracking()
                .Where(s => assignedAdminIds.Contains(s.AdminId) && s.IsActive)
                .ToListAsync();

            int totalAdmins = assignedAdminIds.Count;
            int currentUsers = await GetTenantEmployeeCountAsync(org);

            if (sub == null && !adminSubs.Any())
            {
                return new OrganizationSubscriptionUsageDto
                {
                    OrganizationId = org.Id,
                    OrganizationName = org.OrganizationName,
                    OrganizationCode = org.OrganizationCode,
                    SubscriptionId = 0,
                    MaxUsers = 0,
                    CurrentUsers = currentUsers,
                    RemainingUsers = 0,
                    UsagePercentage = 0,
                    StartDate = DateTime.MinValue,
                    EndDate = DateTime.MinValue,
                    IsActive = false,
                    IsExpired = true,
                    TotalAdmins = totalAdmins,
                    PlanName = "No Plan Assigned",
                    BillingCycle = null
                };
            }

            int effectiveMaxUsers = sub?.MaxUsers ?? 0;
            DateTime effectiveStartDate = sub?.StartDate ?? DateTime.MaxValue;
            DateTime effectiveEndDate = sub?.EndDate ?? DateTime.MinValue;

            foreach (var aSub in adminSubs)
            {
                effectiveMaxUsers = Math.Max(effectiveMaxUsers, aSub.MaxUsers);
                if (aSub.StartDate < effectiveStartDate) effectiveStartDate = aSub.StartDate;
                if (aSub.EndDate > effectiveEndDate) effectiveEndDate = aSub.EndDate;
            }

            if (effectiveStartDate == DateTime.MaxValue) effectiveStartDate = sub?.StartDate ?? DateTime.UtcNow;
            if (effectiveEndDate == DateTime.MinValue) effectiveEndDate = sub?.EndDate ?? DateTime.UtcNow;

            int remainingUsers = Math.Max(0, effectiveMaxUsers - currentUsers);
            double usagePct = effectiveMaxUsers > 0
                ? Math.Round(((double)currentUsers / effectiveMaxUsers) * 100, 2)
                : 0;

            var now = DateTime.UtcNow;
            bool isExpired = effectiveEndDate < now;
            bool isActive = effectiveEndDate >= now;

            return new OrganizationSubscriptionUsageDto
            {
                OrganizationId = org.Id,
                OrganizationName = org.OrganizationName,
                OrganizationCode = org.OrganizationCode,
                SubscriptionId = sub?.Id ?? adminSubs.FirstOrDefault()?.SubscriptionId ?? 0,
                MaxUsers = effectiveMaxUsers,
                CurrentUsers = currentUsers,
                RemainingUsers = remainingUsers,
                UsagePercentage = usagePct,
                StartDate = effectiveStartDate,
                EndDate = effectiveEndDate,
                IsActive = isActive,
                IsExpired = isExpired,
                TotalAdmins = totalAdmins,
                PlanName = sub?.PlanName ?? "Combined Plan",
                BillingCycle = sub?.BillingCycle
            };
        }

        public async Task<PagedResultDto<OrganizationSubscriptionDto>> GetAllOrganizationSubscriptions(OrganizationSubscriptionFilterDto filter)
        {
            int page = Math.Max(1, filter.PageNumber);
            int pageSize = filter.PageSize > 0 ? Math.Min(100, filter.PageSize) : 10;

            var now = DateTime.UtcNow;

            // Get all non-deleted organizations
            var orgQuery = _context.Organizations.AsNoTracking().Where(o => !o.IsDeleted);

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                string s = filter.Search.Trim().ToLower();
                orgQuery = orgQuery.Where(o => o.OrganizationName.ToLower().Contains(s) || (o.OrganizationCode != null && o.OrganizationCode.ToLower().Contains(s)));
            }

            var orgs = await orgQuery.ToListAsync();

            // Fetch latest subscriptions for each organization
            var allSubs = await _context.OrganizationSubscriptions
                .AsNoTracking()
                .OrderByDescending(s => s.Id)
                .ToListAsync();

            var allAdmins = await _context.Admins
                .AsNoTracking()
                .Where(a => a.OrganizationId != null)
                .ToListAsync();

            var allAdminSubs = await _context.AdminSubscriptions
                .AsNoTracking()
                .Where(s => s.IsActive)
                .ToListAsync();

            var list = new List<OrganizationSubscriptionDto>();

            foreach (var org in orgs)
            {
                var sub = allSubs.FirstOrDefault(s => s.OrganizationId == org.Id);
                var orgAdminIds = allAdmins.Where(a => a.OrganizationId == org.Id).Select(a => a.Id).ToList();
                var orgAdminSubs = allAdminSubs.Where(s => orgAdminIds.Contains(s.AdminId)).ToList();

                // ✅ SHOW ORGANIZATIONS THAT HAVE AN ORG SUBSCRIPTION OR ASSIGNED ADMIN SUBSCRIPTION
                if (sub == null && !orgAdminSubs.Any())
                    continue;

                int currentUsers = await GetTenantEmployeeCountAsync(org);

                int effectiveMaxUsers = sub?.MaxUsers ?? 0;
                DateTime effectiveStartDate = sub?.StartDate ?? DateTime.MaxValue;
                DateTime effectiveEndDate = sub?.EndDate ?? DateTime.MinValue;

                foreach (var aSub in orgAdminSubs)
                {
                    effectiveMaxUsers = Math.Max(effectiveMaxUsers, aSub.MaxUsers);
                    if (aSub.StartDate < effectiveStartDate) effectiveStartDate = aSub.StartDate;
                    if (aSub.EndDate > effectiveEndDate) effectiveEndDate = aSub.EndDate;
                }

                if (effectiveStartDate == DateTime.MaxValue) effectiveStartDate = sub?.StartDate ?? DateTime.UtcNow;
                if (effectiveEndDate == DateTime.MinValue) effectiveEndDate = sub?.EndDate ?? DateTime.UtcNow;

                int remainingUsers = Math.Max(0, effectiveMaxUsers - currentUsers);
                double usagePct = effectiveMaxUsers > 0 ? Math.Round(((double)currentUsers / effectiveMaxUsers) * 100, 2) : 0;
                bool isExpired = effectiveEndDate < now;
                bool isActive = effectiveEndDate >= now;

                // Apply filter criteria
                if (filter.IsActive.HasValue && isActive != filter.IsActive.Value)
                    continue;

                if (filter.IsExpired.HasValue && isExpired != filter.IsExpired.Value)
                    continue;

                list.Add(new OrganizationSubscriptionDto
                {
                    Id = sub?.Id ?? orgAdminSubs.FirstOrDefault()?.SubscriptionId ?? 0,
                    OrganizationId = org.Id,
                    OrganizationName = org.OrganizationName,
                    OrganizationCode = org.OrganizationCode,
                    MaxUsers = effectiveMaxUsers,
                    CurrentUsers = currentUsers,
                    RemainingUsers = remainingUsers,
                    UsagePercentage = usagePct,
                    StartDate = effectiveStartDate,
                    EndDate = effectiveEndDate,
                    IsActive = isActive,
                    IsExpired = isExpired,
                    PlanName = sub?.PlanName ?? "Combined Plan",
                    BillingCycle = sub?.BillingCycle,
                    Price = sub?.Price ?? 0,
                    CreatedDate = sub?.CreatedDate ?? org.CreatedDate,
                    UpdatedDate = sub?.UpdatedDate,
                    CreatedBy = sub?.CreatedBy,
                    UpdatedBy = sub?.UpdatedBy
                });
            }

            int totalCount = list.Count;
            var pagedItems = list.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            return new PagedResultDto<OrganizationSubscriptionDto>
            {
                Items = pagedItems,
                TotalCount = totalCount,
                PageNumber = page,
                PageSize = pageSize
            };
        }

        // =========================================================
        // 5. ADMIN MANAGEMENT
        // =========================================================
        public async Task<PagedResultDto<SuperAdminAdminDto>> GetAdmins(string? search, bool? isActive, int? organizationId, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = pageSize > 0 ? Math.Min(100, pageSize) : 10;

            if (string.Equals(search, "string", StringComparison.OrdinalIgnoreCase)) search = null;
            if (organizationId.HasValue && organizationId.Value <= 0) organizationId = null;

            var query = _context.Admins.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim().ToLower();
                query = query.Where(a =>
                    a.Email.ToLower().Contains(search) ||
                    (a.FullName != null && a.FullName.ToLower().Contains(search)) ||
                    (a.OrganizationName != null && a.OrganizationName.ToLower().Contains(search)));
            }

            if (isActive.HasValue)
            {
                query = query.Where(a => a.IsActive == isActive.Value);
            }

            if (organizationId.HasValue)
            {
                query = query.Where(a => a.OrganizationId == organizationId.Value);
            }

            int totalCount = await query.CountAsync();

            var items = await query
                .OrderBy(a => a.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(a => new SuperAdminAdminDto
                {
                    Id = a.Id,
                    Email = a.Email,
                    FullName = a.FullName,
                    PhoneNumber = a.PhoneNumber,
                    Role = a.Role,
                    IsActive = a.IsActive,
                    OrganizationId = a.OrganizationId,
                    OrganizationName = a.OrganizationName,
                    EmployeeCount = 0,
                    CreatedAt = a.CreatedAt,
                    LastLogin = a.LastLogin
                })
                .ToListAsync();

            return new PagedResultDto<SuperAdminAdminDto>
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = page,
                PageSize = pageSize
            };
        }

        public async Task<SuperAdminAdminDto?> GetAdminById(int id)
        {
            var a = await _context.Admins
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (a == null) return null;

            return new SuperAdminAdminDto
            {
                Id = a.Id,
                Email = a.Email,
                FullName = a.FullName,
                PhoneNumber = a.PhoneNumber,
                Role = a.Role,
                IsActive = a.IsActive,
                OrganizationId = a.OrganizationId,
                OrganizationName = a.OrganizationName,
                EmployeeCount = 0,
                CreatedAt = a.CreatedAt,
                LastLogin = a.LastLogin
            };
        }

        //public async Task<SuperAdminAdminDto> CreateAdmin(CreateSuperAdminAdminDto dto, ClaimsPrincipal? user, string? ipAddress)
        //{
        //    bool exists = await _context.Admins.AnyAsync(x => x.Email.ToLower() == dto.Email.Trim().ToLower());
        //    if (exists)
        //    {
        //        throw new InvalidOperationException("An Admin with this email already exists.");
        //    }

        //    string? orgName = null;
        //    if (dto.OrganizationId.HasValue)
        //    {
        //        var org = await _context.Organizations.FirstOrDefaultAsync(o => o.Id == dto.OrganizationId.Value);
        //        orgName = org?.OrganizationName;
        //    }

        //    var admin = new Admin
        //    {
        //        Email = dto.Email.Trim(),
        //        Password = dto.Password, // Preserves compatibility with existing Admin login flow
        //        FullName = dto.FullName?.Trim(),
        //        PhoneNumber = dto.PhoneNumber?.Trim(),
        //        OrganizationId = dto.OrganizationId,
        //        OrganizationName = orgName,
        //        Role = "Admin",
        //        IsActive = dto.IsActive,
        //        CreatedAt = DateTime.UtcNow
        //    };

        //    _context.Admins.Add(admin);
        //    await _context.SaveChangesAsync();

        //    await _auditLogService.LogAsync(
        //        action: "Create",
        //        module: "Admins",
        //        entityId: admin.Id.ToString(),
        //        description: $"Created Admin '{admin.Email}' assigned to Org: {orgName ?? "None"}",
        //        user: user,
        //        ipAddress: ipAddress);

        //    await _auditLogService.CreateSuperAdminNotificationAsync(
        //        title: "New Admin Account Created",
        //        message: $"Admin '{admin.Email}' was created for organization '{orgName ?? "Unassigned"}'.",
        //        type: "Info");

        //    return new SuperAdminAdminDto
        //    {
        //        Id = admin.Id,
        //        Email = admin.Email,
        //        FullName = admin.FullName,
        //        PhoneNumber = admin.PhoneNumber,
        //        Role = admin.Role,
        //        IsActive = admin.IsActive,
        //        OrganizationId = admin.OrganizationId,
        //        OrganizationName = admin.OrganizationName,
        //        EmployeeCount = 0,
        //        CreatedAt = admin.CreatedAt
        //    };
        //}

        public async Task<SuperAdminAdminDto> CreateAdmin(CreateSuperAdminAdminDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            string trimmedEmail = dto.Email.Trim().ToLower();
            var existingAdmin = await _context.Admins
                .FirstOrDefaultAsync(x => x.Email.ToLower() == trimmedEmail);

            string? orgName = null;
            if (dto.OrganizationId.HasValue && dto.OrganizationId.Value > 0)
            {
                var org = await _context.Organizations.FirstOrDefaultAsync(o => o.Id == dto.OrganizationId.Value && !o.IsDeleted);
                orgName = org?.OrganizationName;
            }

            // ========================================================
            // CASE 1: EXISTING ADMIN -> UPDATE & REASSIGN ORGANIZATION
            // ========================================================
            if (existingAdmin != null)
            {
                int? oldOrgId = existingAdmin.OrganizationId;
                existingAdmin.OrganizationId = dto.OrganizationId;
                existingAdmin.OrganizationName = orgName;
                existingAdmin.IsActive = dto.IsActive;

                if (!string.IsNullOrWhiteSpace(dto.FullName))
                    existingAdmin.FullName = dto.FullName.Trim();

                if (dto.PhoneNumber != null)
                    existingAdmin.PhoneNumber = dto.PhoneNumber.Trim();

                // Update all existing employees belonging to this Admin
                int empCount = 0;
                try
                {
                    var adminEmployees = await _context.Employees
                        .Where(e => e.AdminId == existingAdmin.Id)
                        .ToListAsync();

                    foreach (var emp in adminEmployees)
                    {
                        emp.OrganizationId = dto.OrganizationId;
                    }
                    empCount = adminEmployees.Count;
                }
                catch
                {
                    // In multi-tenancy, employees belong to tenant databases
                }

                await _context.SaveChangesAsync();

                // Sync to tenant database
                await SyncAdminToTenantDatabaseAsync(existingAdmin, oldOrgId);

                await _auditLogService.LogAsync(
                    action: "Update",
                    module: "Admins",
                    entityId: existingAdmin.Id.ToString(),
                    description: $"Assigned existing Admin '{existingAdmin.Email}' (ID: {existingAdmin.Id}) to Organization: {orgName ?? "Unassigned"} and updated {empCount} employees.",
                    user: user,
                    ipAddress: ipAddress);

                return await GetAdminById(existingAdmin.Id) ?? new SuperAdminAdminDto
                {
                    Id = existingAdmin.Id,
                    Email = existingAdmin.Email,
                    FullName = existingAdmin.FullName,
                    PhoneNumber = existingAdmin.PhoneNumber,
                    Role = existingAdmin.Role,
                    IsActive = existingAdmin.IsActive,
                    OrganizationId = existingAdmin.OrganizationId,
                    OrganizationName = existingAdmin.OrganizationName,
                    EmployeeCount = empCount,
                    CreatedAt = existingAdmin.CreatedAt
                };
            }

            // ========================================================
            // CASE 2: NEW ADMIN -> CREATE
            // ========================================================
            var newAdmin = new Admin
            {
                Email = dto.Email.Trim(),
                Password = dto.Password,
                FullName = dto.FullName?.Trim(),
                PhoneNumber = dto.PhoneNumber?.Trim(),
                OrganizationId = dto.OrganizationId,
                OrganizationName = orgName,
                Role = "Admin",
                IsActive = dto.IsActive,
                CreatedAt = DateTime.UtcNow
            };

            _context.Admins.Add(newAdmin);
            await _context.SaveChangesAsync();

            // Sync to tenant database
            await SyncAdminToTenantDatabaseAsync(newAdmin);

            await _auditLogService.LogAsync(
                action: "Create",
                module: "Admins",
                entityId: newAdmin.Id.ToString(),
                description: $"Created Admin '{newAdmin.Email}' assigned to Org: {orgName ?? "None"}",
                user: user,
                ipAddress: ipAddress);

            await _auditLogService.CreateSuperAdminNotificationAsync(
                title: "New Admin Account Created",
                message: $"Admin '{newAdmin.Email}' was created for organization '{orgName ?? "Unassigned"}'.",
                type: "Info");

            return new SuperAdminAdminDto
            {
                Id = newAdmin.Id,
                Email = newAdmin.Email,
                FullName = newAdmin.FullName,
                PhoneNumber = newAdmin.PhoneNumber,
                Role = newAdmin.Role,
                IsActive = newAdmin.IsActive,
                OrganizationId = newAdmin.OrganizationId,
                OrganizationName = newAdmin.OrganizationName,
                EmployeeCount = 0,
                CreatedAt = newAdmin.CreatedAt
            };
        }


        //public async Task<SuperAdminAdminDto?> UpdateAdmin(int id, UpdateSuperAdminAdminDto dto, ClaimsPrincipal? user, string? ipAddress)
        //{
        //    var admin = await _context.Admins.FirstOrDefaultAsync(x => x.Id == id);
        //    if (admin == null) return null;

        //    string? orgName = null;
        //    if (dto.OrganizationId.HasValue)
        //    {
        //        var org = await _context.Organizations.FirstOrDefaultAsync(o => o.Id == dto.OrganizationId.Value);
        //        orgName = org?.OrganizationName;
        //    }

        //    string oldValue = JsonSerializer.Serialize(new
        //    {
        //        admin.Email,
        //        admin.FullName,
        //        admin.PhoneNumber,
        //        admin.OrganizationId,
        //        admin.OrganizationName,
        //        admin.IsActive
        //    });

        //    admin.Email = dto.Email.Trim();
        //    admin.FullName = dto.FullName?.Trim();
        //    admin.PhoneNumber = dto.PhoneNumber?.Trim();
        //    admin.OrganizationId = dto.OrganizationId;
        //    admin.OrganizationName = orgName;
        //    admin.IsActive = dto.IsActive;

        //    await _context.SaveChangesAsync();

        //    await _auditLogService.LogAsync(
        //        action: "Update",
        //        module: "Admins",
        //        entityId: admin.Id.ToString(),
        //        description: $"Updated Admin '{admin.Email}' (ID: {admin.Id})",
        //        oldValue: oldValue,
        //        newValue: JsonSerializer.Serialize(dto),
        //        user: user,
        //        ipAddress: ipAddress);

        //    return await GetAdminById(admin.Id);
        //}

        //public async Task<SuperAdminAdminDto?> AssignAdminOrganization(int id, AssignAdminOrganizationDto dto, ClaimsPrincipal? user, string? ipAddress)
        //{
        //    var admin = await _context.Admins.FirstOrDefaultAsync(x => x.Id == id);
        //    if (admin == null) return null;

        //    string? orgName = null;
        //    if (dto.OrganizationId.HasValue && dto.OrganizationId.Value > 0)
        //    {
        //        var org = await _context.Organizations.FirstOrDefaultAsync(o => o.Id == dto.OrganizationId.Value && !o.IsDeleted);
        //        if (org == null)
        //        {
        //            throw new InvalidOperationException($"Organization with ID {dto.OrganizationId.Value} not found.");
        //        }
        //        orgName = org.OrganizationName;
        //    }

        //    string oldValue = JsonSerializer.Serialize(new
        //    {
        //        admin.OrganizationId,
        //        admin.OrganizationName
        //    });

        //    admin.OrganizationId = (dto.OrganizationId.HasValue && dto.OrganizationId.Value > 0) ? dto.OrganizationId : null;
        //    admin.OrganizationName = orgName;

        //    await _context.SaveChangesAsync();

        //    await _auditLogService.LogAsync(
        //        action: "AssignOrganization",
        //        module: "Admins",
        //        entityId: admin.Id.ToString(),
        //        description: orgName != null
        //            ? $"Assigned Admin '{admin.Email}' (ID: {admin.Id}) to Organization '{orgName}' (ID: {admin.OrganizationId})"
        //            : $"Unassigned Admin '{admin.Email}' (ID: {admin.Id}) from Organization",
        //        oldValue: oldValue,
        //        newValue: JsonSerializer.Serialize(new { admin.OrganizationId, admin.OrganizationName }),
        //        user: user,
        //        ipAddress: ipAddress);

        //    await _auditLogService.CreateSuperAdminNotificationAsync(
        //        title: "Admin Organization Assignment Updated",
        //        message: orgName != null
        //            ? $"Admin '{admin.Email}' was assigned to organization '{orgName}'."
        //            : $"Admin '{admin.Email}' was unassigned from organization.",
        //        type: "Info");

        //    return await GetAdminById(admin.Id);
        //}

        public async Task<SuperAdminAdminDto?> UpdateAdmin(int id, UpdateSuperAdminAdminDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            var admin = await _context.Admins.FirstOrDefaultAsync(x => x.Id == id);
            if (admin == null) return null;

            string? orgName = null;
            if (dto.OrganizationId.HasValue && dto.OrganizationId.Value > 0)
            {
                var org = await _context.Organizations.FirstOrDefaultAsync(o => o.Id == dto.OrganizationId.Value && !o.IsDeleted);
                orgName = org?.OrganizationName;
            }

            string oldValue = JsonSerializer.Serialize(new
            {
                admin.Email,
                admin.FullName,
                admin.PhoneNumber,
                admin.OrganizationId,
                admin.OrganizationName,
                admin.IsActive
            });

            // If admin was in an organization and is now being unassigned or moved to another organization
            if (admin.OrganizationId.HasValue && admin.OrganizationId.Value > 0 &&
                (!dto.OrganizationId.HasValue || dto.OrganizationId.Value != admin.OrganizationId.Value))
            {
                var remainingOldOrgAdmins = await _context.Admins
                    .Where(a => a.OrganizationId == admin.OrganizationId.Value && a.Id != admin.Id)
                    .OrderBy(a => a.Id)
                    .ToListAsync();

                if (!remainingOldOrgAdmins.Any())
                {
                    throw new InvalidOperationException(
                        "Cannot remove or unassign the only admin in the organization. Please add or assign another admin before unassigning this admin.");
                }

                var nextAdmin = remainingOldOrgAdmins.First();

                // Reassign employees in old organization to nextAdmin, keeping OrganizationId intact
                try
                {
                    var oldOrgEmployees = await _context.Employees
                        .Where(e => e.AdminId == admin.Id && e.OrganizationId == admin.OrganizationId.Value)
                        .ToListAsync();

                    foreach (var emp in oldOrgEmployees)
                    {
                        emp.AdminId = nextAdmin.Id;
                    }

                    var oldOrgBranches = await _context.Branches
                        .Where(b => b.AdminId == admin.Id && b.OrganizationId == admin.OrganizationId.Value)
                        .ToListAsync();

                    foreach (var branch in oldOrgBranches)
                    {
                        branch.AdminId = nextAdmin.Id;
                    }
                }
                catch
                {
                    // In multi-tenancy, employees and branches belong to tenant databases
                }
            }

            int? previousOrgId = admin.OrganizationId;

            admin.Email = dto.Email.Trim();
            admin.FullName = dto.FullName?.Trim();
            admin.PhoneNumber = dto.PhoneNumber?.Trim();
            admin.OrganizationId = dto.OrganizationId;
            admin.OrganizationName = orgName;
            admin.IsActive = dto.IsActive;

            // If assigning this admin to a new organization, update their standalone employees to that organization
            if (dto.OrganizationId.HasValue && dto.OrganizationId.Value > 0)
            {
                try
                {
                    var standaloneEmployees = await _context.Employees
                        .Where(e => e.AdminId == admin.Id && (e.OrganizationId == null || e.OrganizationId == 0))
                        .ToListAsync();

                    foreach (var employee in standaloneEmployees)
                    {
                        employee.OrganizationId = dto.OrganizationId;
                    }
                }
                catch
                {
                    // In multi-tenancy, employees belong to tenant databases
                }
            }

            await _context.SaveChangesAsync();

            // Sync to tenant database
            await SyncAdminToTenantDatabaseAsync(admin, previousOrgId);

            await _auditLogService.LogAsync(
                action: "Update",
                module: "Admins",
                entityId: admin.Id.ToString(),
                description: $"Updated Admin '{admin.Email}' (ID: {admin.Id}) and synced Organization status.",
                oldValue: oldValue,
                newValue: JsonSerializer.Serialize(dto),
                user: user,
                ipAddress: ipAddress);

            return await GetAdminById(admin.Id);
        }


        //    public async Task<SuperAdminAdminDto?> AssignAdminOrganization(
        //int id,
        //AssignAdminOrganizationDto dto,
        //ClaimsPrincipal? user,
        //string? ipAddress)
        //    {
        //        var admin = await _context.Admins
        //            .FirstOrDefaultAsync(x => x.Id == id);

        //        if (admin == null)
        //            return null;

        //        string? orgName = null;
        //        int? newOrganizationId = null;

        //        if (dto.OrganizationId.HasValue &&
        //            dto.OrganizationId.Value > 0)
        //        {
        //            var org = await _context.Organizations
        //                .FirstOrDefaultAsync(o =>
        //                    o.Id == dto.OrganizationId.Value &&
        //                    !o.IsDeleted);

        //            if (org == null)
        //            {
        //                throw new InvalidOperationException(
        //                    $"Organization with ID {dto.OrganizationId.Value} not found.");
        //            }

        //            newOrganizationId = org.Id;
        //            orgName = org.OrganizationName;
        //        }

        //        string oldValue = JsonSerializer.Serialize(new
        //        {
        //            admin.OrganizationId,
        //            admin.OrganizationName
        //        });

        //        // ============================================================
        //        // UPDATE ADMIN ORGANIZATION
        //        // ============================================================

        //        admin.OrganizationId = newOrganizationId;
        //        admin.OrganizationName = orgName;

        //        // ============================================================
        //        // UPDATE ALL EMPLOYEES BELONGING TO THIS ADMIN
        //        // ============================================================

        //        var adminEmployees = await _context.Employees
        //            .Where(e => e.AdminId == admin.Id)
        //            .ToListAsync();

        //        foreach (var employee in adminEmployees)
        //        {
        //            employee.OrganizationId = newOrganizationId;
        //        }

        //        await _context.SaveChangesAsync();

        //        // ============================================================
        //        // AUDIT LOG
        //        // ============================================================

        //        await _auditLogService.LogAsync(
        //            action: "AssignOrganization",
        //            module: "Admins",
        //            entityId: admin.Id.ToString(),
        //            description: orgName != null
        //                ? $"Assigned Admin '{admin.Email}' (ID: {admin.Id}) to Organization '{orgName}' (ID: {newOrganizationId}) and moved {adminEmployees.Count} employees."
        //                : $"Unassigned Admin '{admin.Email}' (ID: {admin.Id}) from Organization and removed organization assignment from {adminEmployees.Count} employees.",
        //            oldValue: oldValue,
        //            newValue: JsonSerializer.Serialize(new
        //            {
        //                admin.OrganizationId,
        //                admin.OrganizationName,
        //                EmployeeCount = adminEmployees.Count
        //            }),
        //            user: user,
        //            ipAddress: ipAddress);

        //        await _auditLogService.CreateSuperAdminNotificationAsync(
        //            title: "Admin Organization Assignment Updated",
        //            message: orgName != null
        //                ? $"Admin '{admin.Email}' was assigned to organization '{orgName}'. {adminEmployees.Count} employees were moved to the organization."
        //                : $"Admin '{admin.Email}' was unassigned from organization. {adminEmployees.Count} employees were unassigned from the organization.",
        //            type: "Info");

        //        return await GetAdminById(admin.Id);
        //    }
        public async Task<SuperAdminAdminDto?> AssignAdminOrganization(
            int id,
            AssignAdminOrganizationDto dto,
            ClaimsPrincipal? user,
            string? ipAddress)
        {
            // 1. FIND ADMIN
            var admin = await _context.Admins
                .FirstOrDefaultAsync(x => x.Id == id);

            if (admin == null)
                return null;

            int? previousOrgId = admin.OrganizationId;

            string? orgName = null;
            int? newOrganizationId = null;

            // 2. VALIDATE TARGET ORGANIZATION
            if (dto.OrganizationId.HasValue &&
                dto.OrganizationId.Value > 0)
            {
                var org = await _context.Organizations
                    .FirstOrDefaultAsync(o =>
                        o.Id == dto.OrganizationId.Value &&
                        !o.IsDeleted);

                if (org == null)
                {
                    throw new InvalidOperationException(
                        $"Organization with ID {dto.OrganizationId.Value} not found.");
                }

                newOrganizationId = org.Id;
                orgName = org.OrganizationName;

                // 3. PREVENT ADMIN FROM BEING REASSIGNED
                //    TO A DIFFERENT ORGANIZATION
                if (admin.OrganizationId.HasValue &&
                    admin.OrganizationId.Value != newOrganizationId.Value)
                {
                    throw new InvalidOperationException(
                        $"Admin '{admin.Email}' is already present in another organization.");
                }
            }

            // 4. IF UNASSIGNING ADMIN FROM AN ORGANIZATION
            if (!newOrganizationId.HasValue && admin.OrganizationId.HasValue && admin.OrganizationId.Value > 0)
            {
                var remainingAdmins = await _context.Admins
                    .Where(a => a.OrganizationId == admin.OrganizationId.Value && a.Id != admin.Id)
                    .OrderBy(a => a.Id)
                    .ToListAsync();

                if (!remainingAdmins.Any())
                {
                    throw new InvalidOperationException(
                        "Cannot remove or unassign the only admin in the organization. Please add or assign another admin before unassigning this admin.");
                }

                var nextAdmin = remainingAdmins.First();

                // Reassign all employees in this organization to nextAdmin, keeping OrganizationId intact
                try
                {
                    var currentOrgEmployees = await _context.Employees
                        .Where(e => e.AdminId == admin.Id && e.OrganizationId == admin.OrganizationId.Value)
                        .ToListAsync();

                    foreach (var emp in currentOrgEmployees)
                    {
                        emp.AdminId = nextAdmin.Id;
                    }

                    var linkedBranches = await _context.Branches
                        .Where(b => b.AdminId == admin.Id && b.OrganizationId == admin.OrganizationId.Value)
                        .ToListAsync();

                    foreach (var branch in linkedBranches)
                    {
                        branch.AdminId = nextAdmin.Id;
                    }
                }
                catch
                {
                    // In multi-tenancy, employees and branches belong to tenant databases
                }
            }

            // 5. STORE OLD VALUE FOR AUDIT
            string oldValue = JsonSerializer.Serialize(new
            {
                admin.OrganizationId,
                admin.OrganizationName
            });

            // 6. UPDATE ADMIN ORGANIZATION
            admin.OrganizationId = newOrganizationId;
            admin.OrganizationName = orgName;

            // 7. IF ASSIGNING TO AN ORGANIZATION -> Update this admin's standalone employees
            if (newOrganizationId.HasValue && newOrganizationId.Value > 0)
            {
                try
                {
                    var standaloneEmployees = await _context.Employees
                        .Where(e => e.AdminId == admin.Id && (e.OrganizationId == null || e.OrganizationId == 0))
                        .ToListAsync();

                    foreach (var employee in standaloneEmployees)
                    {
                        employee.OrganizationId = newOrganizationId;
                    }
                }
                catch
                {
                    // In multi-tenancy, employees belong to tenant databases
                }
            }

            // 7b. MERGE ADMIN SUBSCRIPTION INTO ORGANIZATION SUBSCRIPTION
            if (newOrganizationId.HasValue && newOrganizationId.Value > 0)
            {
                var adminSub = await _context.AdminSubscriptions
                    .Where(s => s.AdminId == admin.Id && s.IsActive)
                    .OrderByDescending(s => s.SubscriptionId)
                    .FirstOrDefaultAsync();

                if (adminSub != null)
                {
                    var orgSub = await _context.OrganizationSubscriptions
                        .Where(s => s.OrganizationId == newOrganizationId.Value)
                        .OrderByDescending(s => s.Id)
                        .FirstOrDefaultAsync();

                    string userEmail = user?.FindFirst(ClaimTypes.Email)?.Value ?? "SuperAdmin";

                    if (orgSub != null)
                    {
                        orgSub.MaxUsers = Math.Max(orgSub.MaxUsers, adminSub.MaxUsers);
                        orgSub.EndDate = adminSub.EndDate > orgSub.EndDate ? adminSub.EndDate : orgSub.EndDate;
                        orgSub.StartDate = adminSub.StartDate < orgSub.StartDate ? adminSub.StartDate : orgSub.StartDate;
                        orgSub.IsActive = true;
                        orgSub.UpdatedDate = DateTime.UtcNow;
                        orgSub.UpdatedBy = userEmail;

                        // Rewrite admin subscription to match merged organization subscription
                        adminSub.MaxUsers = orgSub.MaxUsers;
                        adminSub.EndDate = orgSub.EndDate;
                        adminSub.StartDate = orgSub.StartDate;
                        adminSub.IsActive = orgSub.IsActive;
                    }
                    else
                    {
                        var newOrgSub = new OrganizationSubscription
                        {
                            OrganizationId = newOrganizationId.Value,
                            MaxUsers = adminSub.MaxUsers,
                            StartDate = adminSub.StartDate,
                            EndDate = adminSub.EndDate,
                            IsActive = adminSub.IsActive,
                            PlanName = "Admin Assigned Plan",
                            BillingCycle = "Custom",
                            Price = 0,
                            CreatedDate = DateTime.UtcNow,
                            CreatedBy = userEmail
                        };
                        await _context.OrganizationSubscriptions.AddAsync(newOrgSub);
                    }
                }
            }

            // 8. SAVE CHANGES
            await _context.SaveChangesAsync();

            // Sync to tenant database
            await SyncAdminToTenantDatabaseAsync(admin, previousOrgId);

            int empCount = 0;
            try
            {
                empCount = await _context.Employees.CountAsync(e => e.AdminId == admin.Id);
            }
            catch
            {
                // In multi-tenancy, employees belong to tenant databases
            }

            // 9. CREATE AUDIT LOG
            await _auditLogService.LogAsync(
                action: "AssignOrganization",
                module: "Admins",
                entityId: admin.Id.ToString(),
                description: orgName != null
                    ? $"Assigned Admin '{admin.Email}' (ID: {admin.Id}) to Organization '{orgName}' (ID: {newOrganizationId}) and moved {empCount} employees."
                    : $"Unassigned Admin '{admin.Email}' (ID: {admin.Id}) from Organization and reassigned employees to next admin.",
                oldValue: oldValue,
                newValue: JsonSerializer.Serialize(new
                {
                    admin.OrganizationId,
                    admin.OrganizationName,
                    EmployeeCount = empCount
                }),
                user: user,
                ipAddress: ipAddress);

            // 10. CREATE SUPER ADMIN NOTIFICATION
            await _auditLogService.CreateSuperAdminNotificationAsync(
                title: "Admin Organization Assignment Updated",
                message: orgName != null
                    ? $"Admin '{admin.Email}' was assigned to organization '{orgName}'. {empCount} employees were moved to the organization."
                    : $"Admin '{admin.Email}' was unassigned from organization. Employees were reassigned to next admin.",
                type: "Info");

            // 11. RETURN UPDATED ADMIN
            return await GetAdminById(admin.Id);
        }

        public async Task<List<SuperAdminAdminDto>> GetAssignableAdmins(int organizationId)
        {
            var organizationExists = await _context.Organizations
                .AnyAsync(o => o.Id == organizationId && !o.IsDeleted);

            if (!organizationExists)
                throw new KeyNotFoundException("Organization not found.");

            var admins = await _context.Admins
                .AsNoTracking()
                .Where(a => a.OrganizationId == null)
                .OrderBy(a => a.FullName)
                .ThenBy(a => a.Email)
                .Select(a => new SuperAdminAdminDto
                {
                    Id = a.Id,
                    Email = a.Email,
                    FullName = a.FullName,
                    PhoneNumber = a.PhoneNumber,
                    Role = a.Role,
                    IsActive = a.IsActive,
                    OrganizationId = a.OrganizationId,
                    OrganizationName = a.OrganizationName,
                    EmployeeCount = 0,
                    CreatedAt = a.CreatedAt,
                    LastLogin = a.LastLogin
                })
                .ToListAsync();

            return admins;
        }

        public async Task<bool> UpdateAdminStatus(int id, UpdateEntityStatusDto dto, ClaimsPrincipal? user, string? ipAddress)

        {
            var admin = await _context.Admins.FirstOrDefaultAsync(x => x.Id == id);
            if (admin == null) return false;

            string previousStatus = admin.IsActive ? "Active" : "Inactive";
            bool newIsActive = dto.IsActive ?? (string.Equals(dto.Status, "Active", StringComparison.OrdinalIgnoreCase));
            string newStatus = newIsActive ? "Active" : "Inactive";

            admin.IsActive = newIsActive;
            await _context.SaveChangesAsync();

            await _auditLogService.LogStatusChangeAsync(
                entityType: "Admin",
                entityId: admin.Id.ToString(),
                previousStatus: previousStatus,
                newStatus: newStatus,
                reason: dto.Reason,
                user: user);

            await _auditLogService.LogAsync(
                action: "StatusChange",
                module: "Admins",
                entityId: admin.Id.ToString(),
                description: $"Admin '{admin.Email}' status updated from {previousStatus} to {newStatus}. Reason: {dto.Reason ?? "None"}",
                oldValue: previousStatus,
                newValue: newStatus,
                user: user,
                ipAddress: ipAddress);

            return true;
        }

        //public async Task<bool> ResetAdminPassword(int id, ResetAdminPasswordDto dto, ClaimsPrincipal? user, string? ipAddress)
        //{
        //    if (dto.NewPassword != dto.ConfirmPassword)
        //    {
        //        throw new ArgumentException("New password and confirm password do not match.");
        //    }

        //    var admin = await _context.Admins.FirstOrDefaultAsync(x => x.Id == id);
        //    if (admin == null) return false;

        //    admin.Password = dto.NewPassword;
        //    await _context.SaveChangesAsync();

        //    await _auditLogService.LogAsync(
        //        action: "ResetPassword",
        //        module: "Admins",
        //        entityId: admin.Id.ToString(),
        //        description: $"Super Admin reset password for Admin '{admin.Email}'.",
        //        user: user,
        //        ipAddress: ipAddress);

        //    return true;
        //}


        public async Task<bool> ResetAdminPassword(
    int id,
    ResetAdminPasswordDto dto,
    ClaimsPrincipal? user,
    string? ipAddress)
        {
            // ==========================================
            // 1. FIND ADMIN
            // ==========================================

            var admin = await _context.Admins
                .FirstOrDefaultAsync(a => a.Id == id);

            if (admin == null)
            {
                throw new KeyNotFoundException("Admin not found.");
            }


            // ==========================================
            // 2. VALIDATE NEW PASSWORD CONFIRMATION
            // ==========================================

            if (dto.NewPassword != dto.ConfirmPassword)
            {
                throw new InvalidOperationException(
                    "New password and confirmation password do not match.");
            }


            // ==========================================
            // 3. VERIFY CURRENT PASSWORD
            // ==========================================

            bool isCurrentPasswordValid =
                BCrypt.Net.BCrypt.Verify(
                    dto.CurrentPassword,
                    admin.Password
                );

            if (!isCurrentPasswordValid)
            {
                throw new InvalidOperationException(
                    "Current password is incorrect. Password was not changed.");
            }


            // ==========================================
            // 4. OPTIONAL: PREVENT SAME PASSWORD
            // ==========================================

            bool isSamePassword =
                BCrypt.Net.BCrypt.Verify(
                    dto.NewPassword,
                    admin.Password
                );

            if (isSamePassword)
            {
                throw new InvalidOperationException(
                    "New password cannot be the same as your current password.");
            }


            // ==========================================
            // 5. HASH NEW PASSWORD
            // ==========================================

            admin.Password = BCrypt.Net.BCrypt.HashPassword(
                dto.NewPassword.Trim()
            );


            // ==========================================
            // 6. SAVE DATABASE
            // ==========================================

            await _context.SaveChangesAsync();

            // Sync updated password to tenant database
            await SyncAdminToTenantDatabaseAsync(admin);


            // ==========================================
            // 7. AUDIT LOG
            // ==========================================

            await _auditLogService.LogAsync(
                action: "Reset Password",
                module: "Admins",
                entityId: admin.Id.ToString(),
                description: $"Password changed for admin '{admin.Email}'",
                oldValue: null,
                newValue: null,
                user: user,
                ipAddress: ipAddress
            );


            return true;
        }

        public async Task<(bool Success, string Message)> DeleteAdmin(int id, ClaimsPrincipal? user, string? ipAddress)
        {
            var admin = await _context.Admins.FirstOrDefaultAsync(a => a.Id == id);
            if (admin == null)
            {
                return (false, "Admin not found.");
            }

            // Find a fallback admin in the same organization to take over employees & branches
            Admin? fallbackAdmin = null;
            if (admin.OrganizationId.HasValue && admin.OrganizationId.Value > 0)
            {
                var remainingAdmins = await _context.Admins
                    .Where(a => a.OrganizationId == admin.OrganizationId.Value && a.Id != admin.Id)
                    .OrderBy(a => a.Id)
                    .ToListAsync();

                if (!remainingAdmins.Any())
                {
                    return (false, "Cannot delete the only admin in the organization. Please add or assign another admin before deleting this admin.");
                }

                fallbackAdmin = remainingAdmins.First();
            }

            // 1. Clean up AdminPermissions
            var adminPerms = await _context.AdminPermissions.Where(p => p.AdminId == admin.Id).ToListAsync();
            if (adminPerms.Any())
            {
                _context.AdminPermissions.RemoveRange(adminPerms);
            }

            // 2. Clean up AdminNotifications
            try
            {
                var adminNotifs = await _context.AdminNotifications.Where(n => n.AdminId == admin.Id).ToListAsync();
                if (adminNotifs.Any())
                {
                    _context.AdminNotifications.RemoveRange(adminNotifs);
                }
            }
            catch { }

            // 3. Clean up AdminSubscriptions
            var adminSubs = await _context.AdminSubscriptions.Where(s => s.AdminId == admin.Id).ToListAsync();
            if (adminSubs.Any())
            {
                _context.AdminSubscriptions.RemoveRange(adminSubs);
            }

            // 4. Reassign employees and branches
            try
            {
                var linkedEmployees = await _context.Employees.Where(e => e.AdminId == admin.Id).ToListAsync();
                foreach (var emp in linkedEmployees)
                {
                    emp.AdminId = fallbackAdmin?.Id;
                }

                var linkedBranches = await _context.Branches.Where(b => b.AdminId == admin.Id).ToListAsync();
                foreach (var branch in linkedBranches)
                {
                    branch.AdminId = fallbackAdmin?.Id;
                }
            }
            catch { }

            // 6. Delete the admin record
            int? deletedOrgId = admin.OrganizationId;
            string deletedEmail = admin.Email;

            _context.Admins.Remove(admin);
            await _context.SaveChangesAsync();

            if (deletedOrgId.HasValue && deletedOrgId.Value > 0)
            {
                await RemoveAdminFromTenantDatabaseAsync(deletedEmail, deletedOrgId.Value);
            }

            // 7. Audit log
            await _auditLogService.LogAsync(
                action: "Delete",
                module: "Admins",
                entityId: admin.Id.ToString(),
                description: $"Deleted Admin '{admin.Email}' (ID: {admin.Id}) from Organization '{admin.OrganizationName ?? "N/A"}'",
                user: user,
                ipAddress: ipAddress);

            return (true, "Admin deleted successfully.");
        }

        // =========================================================
        // 6. EMPLOYEE MONITORING (Organization-Scoped)
        // =========================================================

        public async Task<(bool Success, string Message)> RemoveAdminFromOrganization(
    int organizationId,
    int adminId,
    ClaimsPrincipal? user,
    string? ipAddress)
        {
            // 1. Find the Admin in this organization
            var admin = await _context.Admins
                .FirstOrDefaultAsync(a => a.Id == adminId && a.OrganizationId == organizationId);

            if (admin == null)
            {
                return (false, "Admin not found in this organization.");
            }

            // 2. Find remaining admins in the organization
            var remainingAdmins = await _context.Admins
                .Where(a => a.OrganizationId == organizationId && a.Id != adminId)
                .OrderBy(a => a.Id) // Picks the next available admin
                .ToListAsync();

            // 3. RULE: Prevent removal if this is the ONLY admin left
            if (!remainingAdmins.Any())
            {
                return (false, "Cannot remove the last admin in the organization. Please add or assign another admin before removing this admin.");
            }

            // 4. Select the next successor admin
            var nextAdmin = remainingAdmins.First();

            // 5. Reassign all employees and branches of the removed admin to the next admin
            int reassignedCount = 0;
            try
            {
                var adminEmployees = await _context.Employees
                    .Where(e => e.AdminId == admin.Id && e.OrganizationId == organizationId)
                    .ToListAsync();

                foreach (var emp in adminEmployees)
                {
                    emp.AdminId = nextAdmin.Id; // Reassign to next Admin
                }
                reassignedCount = adminEmployees.Count;

                var linkedBranches = await _context.Branches
                    .Where(b => b.AdminId == admin.Id)
                    .ToListAsync();

                foreach (var branch in linkedBranches)
                {
                    branch.AdminId = nextAdmin.Id;
                }
            }
            catch
            {
                // In multi-tenancy, employees and branches belong to tenant databases
            }

            // 7. Unlink the removed Admin from the organization
            admin.OrganizationId = null;
            admin.OrganizationName = null;

            await _context.SaveChangesAsync();

            // Remove from tenant database
            await RemoveAdminFromTenantDatabaseAsync(admin.Email, organizationId);

            // 8. Log the handover in Audit Trail
            await _auditLogService.LogAsync(
                action: "RemoveAdminFromOrganization",
                module: "Admins",
                entityId: admin.Id.ToString(),
                description: $"Removed Admin '{admin.Email}' (ID: {admin.Id}) from Organization ID {organizationId}. Handed over {reassignedCount} employees to Admin '{nextAdmin.Email}' (ID: {nextAdmin.Id}).",
                user: user,
                ipAddress: ipAddress);

            return (true, $"Admin removed successfully. All {reassignedCount} employees have been reassigned to Admin '{nextAdmin.Email}'.");
        }


        public async Task<PagedResultDto<SuperAdminEmployeeItemDto>> GetEmployeesByOrganization(int organizationId, SuperAdminEmployeeFilterDto filter)
        {
            var org = await _context.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == organizationId && !o.IsDeleted);
            if (org == null)
            {
                return null!;
            }

            int page = Math.Max(1, filter.PageNumber);
            int pageSize = filter.PageSize > 0 ? Math.Min(100, filter.PageSize) : 10;

            if (string.Equals(filter.Search, "string", StringComparison.OrdinalIgnoreCase)) filter.Search = null;
            if (string.Equals(filter.Status, "string", StringComparison.OrdinalIgnoreCase)) filter.Status = null;
            if (string.Equals(filter.Department, "string", StringComparison.OrdinalIgnoreCase)) filter.Department = null;
            if (string.Equals(filter.OnboardingStatus, "string", StringComparison.OrdinalIgnoreCase)) filter.OnboardingStatus = null;
            if (filter.RoleId.HasValue && filter.RoleId.Value <= 0) filter.RoleId = null;

            // var query = _context.Employees
            //     .AsNoTracking()
            //     .Where(e => e.AdminId != null &&
            //         _context.Admins.Any(a => a.Id == e.AdminId && a.OrganizationId == organizationId));
            var query = _context.Employees
                .AsNoTracking()
                .Where(e => e.OrganizationId == organizationId);

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                string s = filter.Search.Trim().ToLower();
                query = query.Where(e =>
                    e.Name.ToLower().Contains(s) ||
                    e.Employee_Id.ToLower().Contains(s) ||
                    (e.Email != null && e.Email.ToLower().Contains(s)) ||
                    e.Department.ToLower().Contains(s));
            }

            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                query = query.Where(e => e.Status.ToLower() == filter.Status.Trim().ToLower());
            }

            if (!string.IsNullOrWhiteSpace(filter.Department))
            {
                query = query.Where(e => e.Department.ToLower() == filter.Department.Trim().ToLower());
            }

            if (filter.RoleId.HasValue)
            {
                query = query.Where(e => e.RoleId == filter.RoleId.Value);
            }

            try
            {
                int totalCount = await query.CountAsync();

                var items = await (
                    from e in query
                    join adm in _context.Admins on e.AdminId equals adm.Id into adminJoin
                    from a in adminJoin.DefaultIfEmpty()
                    orderby e.Id descending
                    select new SuperAdminEmployeeItemDto
                    {
                        Id = e.Id,
                        EmployeeId = e.Employee_Id,
                        Name = e.Name,
                        Email = e.Email,
                        Department = e.Department,
                        RoleName = e.RoleName,
                        RoleId = e.RoleId,
                        Status = e.Status,
                        CTC = e.CTC,
                        JoiningDate = e.JoiningDate,
                        InactiveDate = e.Status != null && e.Status.Trim().ToLower() == "inactive"
                            ? e.InactiveDate
                            : null,
                        AdminId = e.AdminId,
                        AdminEmail = a != null ? a.Email : null,
                        OrganizationName = org.OrganizationName
                    }
                )
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

                return new PagedResultDto<SuperAdminEmployeeItemDto>
                {
                    Items = items,
                    TotalCount = totalCount,
                    PageNumber = page,
                    PageSize = pageSize
                };
            }
            catch
            {
                return new PagedResultDto<SuperAdminEmployeeItemDto>
                {
                    Items = new List<SuperAdminEmployeeItemDto>(),
                    TotalCount = 0,
                    PageNumber = page,
                    PageSize = pageSize
                };
            }
        }

        public async Task<SuperAdminEmployeeDetailDto?> GetEmployeeByOrganizationAndId(int organizationId, string employeeId)
        {
            try
            {
                var e = await _context.Employees.AsNoTracking()
                    .FirstOrDefaultAsync(emp => emp.Employee_Id == employeeId && emp.OrganizationId == organizationId);

                if (e == null) return null;

                Admin? a = null;
                if (e.AdminId.HasValue)
                {
                    a = await _context.Admins.AsNoTracking().FirstOrDefaultAsync(adm => adm.Id == e.AdminId.Value);
                }

                var org = await _context.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == organizationId);
                string? orgName = org?.OrganizationName ?? a?.OrganizationName;

                var personal = await _context.EmployeePersonalInfos
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Employee_Id == employeeId);

                var bank = await _context.EmployeeBankDetails
                    .AsNoTracking()
                    .FirstOrDefaultAsync(b => b.Employee_Id == employeeId);

                return new SuperAdminEmployeeDetailDto
                {
                    Id = e.Id,
                    EmployeeId = e.Employee_Id,
                    Name = e.Name,
                    Email = e.Email,
                    Department = e.Department,
                    DepartmentId = e.Department_Id,
                    BranchId = e.Branch_Id,
                    RoleName = e.RoleName,
                    RoleId = e.RoleId,
                    Status = e.Status,
                    CTC = e.CTC,
                    JoiningDate = e.JoiningDate,
                    InactiveDate = EmployeeStatusHelper.GetEffectiveInactiveDate(e),
                    AdminId = e.AdminId,
                    AdminEmail = a?.Email,
                    OrganizationName = orgName,
                    PersonalInfo = personal != null ? new EmployeePersonalInfoDto
                    {
                        Employee_Id = personal.Employee_Id,
                        FirstName = personal.FirstName,
                        LastName = personal.LastName,
                        MiddleName = personal.MiddleName,
                        PhoneNumber = personal.PhoneNumber,
                        Email = personal.Email,
                        Gender = personal.Gender,
                        DateOfBirth = personal.DateOfBirth,
                        AadhaarNumber = personal.AadhaarNumber,
                        PanNumber = personal.PanNumber,
                        BloodGroup = personal.BloodGroup,
                        Marital_Status = personal.Marital_Status,
                        HouseNo = personal.HouseNo,
                        Street = personal.Street,
                        City = personal.City,
                        District = personal.District,
                        State = personal.State,
                        Country = personal.Country,
                        Pincode = personal.Pincode
                    } : null,
                    BankDetails = bank != null ? new EmployeeBankDetailDto
                    {
                        Account_Number = bank.Account_Number,
                        Bank_Name = bank.Bank_Name,
                        IFSC_Code = bank.IFSC_Code,
                        Branch_Name = bank.Branch_Name
                    } : null
                };
            }
            catch
            {
                return null;
            }
        }

        public async Task<bool> UpdateEmployeeStatusByOrganization(int organizationId, string employeeId, UpdateEntityStatusDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            try
            {
                var emp = await _context.Employees
                    .FirstOrDefaultAsync(e => e.Employee_Id == employeeId && e.OrganizationId == organizationId);

                if (emp == null) return false;

                string previousStatus = emp.Status;
                string newStatus = !string.IsNullOrWhiteSpace(dto.Status)
                    ? dto.Status
                    : (dto.IsActive.HasValue && dto.IsActive.Value ? "Active" : "Inactive");

                EmployeeStatusHelper.ApplyStatus(emp, newStatus);
                await _context.SaveChangesAsync();

                await _auditLogService.LogStatusChangeAsync(
                    entityType: "Employee",
                    entityId: emp.Employee_Id,
                    previousStatus: previousStatus,
                    newStatus: newStatus,
                    reason: dto.Reason,
                    user: user);

                await _auditLogService.LogAsync(
                    action: "StatusChange",
                    module: "Employees",
                    entityId: emp.Employee_Id,
                    description: $"Changed employee '{emp.Name}' ({emp.Employee_Id}) in Organization ID {organizationId} status from {previousStatus} to {newStatus}. Reason: {dto.Reason ?? "None"}",
                    oldValue: previousStatus,
                    newValue: newStatus,
                    user: user,
                    ipAddress: ipAddress);

                return true;
            }
            catch
            {
                return false;
            }
        }

        // =========================================================
        // 7. ROLE MANAGEMENT
        // =========================================================
        public async Task<List<SuperAdminRoleDto>> GetAllRoles()
        {
            try
            {
                var roles = await _context.Roles
                    .AsNoTracking()
                    .OrderBy(r => r.RoleId)
                    .Select(r => new SuperAdminRoleDto
                    {
                        RoleId = r.RoleId,
                        Name = r.Name,
                        IsActive = r.IsActive,
                        UserCount = 0,
                        PermissionCount = 0
                    })
                    .ToListAsync();

                return roles;
            }
            catch
            {
                return new List<SuperAdminRoleDto>();
            }
        }

        public async Task<SuperAdminRoleDto> CreateRole(CreateRoleDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
            {
                throw new ArgumentException("Role name cannot be empty.");
            }

            bool exists = await _context.Roles.AnyAsync(r => r.Name.ToLower() == dto.Name.Trim().ToLower());
            if (exists)
            {
                throw new InvalidOperationException($"Role '{dto.Name}' already exists.");
            }

            var role = new Role
            {
                Name = dto.Name.Trim(),
                IsActive = true
            };

            _context.Roles.Add(role);
            await _context.SaveChangesAsync();

            await _auditLogService.LogAsync(
                action: "Create",
                module: "Roles",
                entityId: role.RoleId.ToString(),
                description: $"Created Role '{role.Name}'",
                user: user,
                ipAddress: ipAddress);

            return new SuperAdminRoleDto
            {
                RoleId = role.RoleId,
                Name = role.Name,
                IsActive = role.IsActive,
                UserCount = 0,
                PermissionCount = 0
            };
        }

        public async Task<SuperAdminRoleDto?> UpdateRole(int roleId, CreateRoleDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            var role = await _context.Roles.FirstOrDefaultAsync(r => r.RoleId == roleId);
            if (role == null) return null;

            string oldName = role.Name;
            role.Name = dto.Name.Trim();
            await _context.SaveChangesAsync();

            await _auditLogService.LogAsync(
                action: "Update",
                module: "Roles",
                entityId: role.RoleId.ToString(),
                description: $"Renamed Role from '{oldName}' to '{role.Name}'",
                oldValue: oldName,
                newValue: role.Name,
                user: user,
                ipAddress: ipAddress);

            return new SuperAdminRoleDto
            {
                RoleId = role.RoleId,
                Name = role.Name,
                IsActive = role.IsActive,
                UserCount = 0,
                PermissionCount = 0
            };
        }

        public async Task<bool> ToggleRoleStatus(int roleId, bool isActive, ClaimsPrincipal? user, string? ipAddress)
        {
            var role = await _context.Roles.FirstOrDefaultAsync(r => r.RoleId == roleId);
            if (role == null) return false;

            string oldStatus = role.IsActive ? "Active" : "Inactive";
            role.IsActive = isActive;
            string newStatus = isActive ? "Active" : "Inactive";

            await _context.SaveChangesAsync();

            await _auditLogService.LogStatusChangeAsync(
                entityType: "Role",
                entityId: role.RoleId.ToString(),
                previousStatus: oldStatus,
                newStatus: newStatus,
                user: user);

            await _auditLogService.LogAsync(
                action: "StatusChange",
                module: "Roles",
                entityId: role.RoleId.ToString(),
                description: $"Toggled Role '{role.Name}' status to {newStatus}",
                oldValue: oldStatus,
                newValue: newStatus,
                user: user,
                ipAddress: ipAddress);

            return true;
        }

        public async Task<List<RoleUserDto>> GetUsersByRole(int roleId)
        {
            try
            {
                var employees = await (
                    from e in _context.Employees.AsNoTracking().Where(x => x.RoleId == roleId)
                    join a in _context.Admins on e.AdminId equals a.Id into adminJoin
                    from a in adminJoin.DefaultIfEmpty()
                    select new RoleUserDto
                    {
                        UserId = e.Id,
                        EmployeeId = e.Employee_Id,
                        Name = e.Name,
                        Email = e.Email ?? string.Empty,
                        Status = e.Status,
                        OrganizationName = a != null ? a.OrganizationName : null
                    }
                ).ToListAsync();

                return employees;
            }
            catch
            {
                return new List<RoleUserDto>();
            }
        }

        // =========================================================
        // 8. AUDIT LOGS
        // =========================================================
        public async Task<PagedResultDto<AuditLogItemDto>> GetAuditLogs(AuditLogFilterDto filter)
        {
            try
            {
                int page = Math.Max(1, filter.PageNumber);
                int pageSize = filter.PageSize > 0 ? Math.Min(200, filter.PageSize) : 20;

                if (string.Equals(filter.Search, "string", StringComparison.OrdinalIgnoreCase)) filter.Search = null;
                if (string.Equals(filter.Module, "string", StringComparison.OrdinalIgnoreCase)) filter.Module = null;
                if (string.Equals(filter.Action, "string", StringComparison.OrdinalIgnoreCase)) filter.Action = null;
                if (string.Equals(filter.UserId, "string", StringComparison.OrdinalIgnoreCase)) filter.UserId = null;
                if (string.Equals(filter.UserRole, "string", StringComparison.OrdinalIgnoreCase)) filter.UserRole = null;

                var query = _context.AuditLogs.AsNoTracking();

                if (!string.IsNullOrWhiteSpace(filter.Search))
                {
                    string s = filter.Search.Trim().ToLower();
                    query = query.Where(a =>
                        a.Action.ToLower().Contains(s) ||
                        a.Module.ToLower().Contains(s) ||
                        (a.Description != null && a.Description.ToLower().Contains(s)) ||
                        (a.UserName != null && a.UserName.ToLower().Contains(s)));
                }

                if (!string.IsNullOrWhiteSpace(filter.Module))
                {
                    query = query.Where(a => a.Module.ToLower() == filter.Module.Trim().ToLower());
                }

                if (!string.IsNullOrWhiteSpace(filter.Action))
                {
                    query = query.Where(a => a.Action.ToLower() == filter.Action.Trim().ToLower());
                }

                if (!string.IsNullOrWhiteSpace(filter.UserId))
                {
                    query = query.Where(a => a.UserId == filter.UserId.Trim());
                }

                if (!string.IsNullOrWhiteSpace(filter.UserRole))
                {
                    query = query.Where(a => a.UserRole != null && a.UserRole.ToLower() == filter.UserRole.Trim().ToLower());
                }

                if (filter.FromDate.HasValue)
                {
                    query = query.Where(a => a.CreatedAt >= filter.FromDate.Value);
                }

                if (filter.ToDate.HasValue)
                {
                    query = query.Where(a => a.CreatedAt <= filter.ToDate.Value);
                }

                if (filter.OrganizationId.HasValue && filter.OrganizationId.Value > 0)
                {
                    query = query.Where(a => a.OrganizationId == filter.OrganizationId.Value);
                }

                int totalCount = await query.CountAsync();

                var items = await query
                    .OrderByDescending(a => a.CreatedAt)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(a => new AuditLogItemDto
                    {
                        Id = a.Id,
                        OrganizationId = a.OrganizationId,
                        UserId = a.UserId,
                        UserName = a.UserName,
                        UserRole = a.UserRole,
                        Action = a.Action,
                        Module = a.Module,
                        EntityId = a.EntityId,
                        Description = a.Description,
                        OldValue = a.OldValue,
                        NewValue = a.NewValue,
                        IpAddress = a.IpAddress,
                        CreatedAt = a.CreatedAt
                    })
                    .ToListAsync();

                return new PagedResultDto<AuditLogItemDto>
                {
                    Items = items,
                    TotalCount = totalCount,
                    PageNumber = page,
                    PageSize = pageSize
                };
            }
            catch
            {
                return new PagedResultDto<AuditLogItemDto>
                {
                    Items = new List<AuditLogItemDto>(),
                    TotalCount = 0,
                    PageNumber = Math.Max(1, filter.PageNumber),
                    PageSize = filter.PageSize > 0 ? Math.Min(200, filter.PageSize) : 20
                };
            }
        }

        public async Task<List<string>> GetAuditModules()
        {
            try
            {
                return await _context.AuditLogs
                    .AsNoTracking()
                    .Select(a => a.Module)
                    .Distinct()
                    .OrderBy(m => m)
                    .ToListAsync();
            }
            catch
            {
                return new List<string>();
            }
        }

        public async Task<List<string>> GetAuditActions()
        {
            try
            {
                return await _context.AuditLogs
                    .AsNoTracking()
                    .Select(a => a.Action)
                    .Distinct()
                    .OrderBy(a => a)
                    .ToListAsync();
            }
            catch
            {
                return new List<string>();
            }
        }

        // =========================================================
        // 9. SYSTEM SETTINGS
        // =========================================================
        public async Task<SystemSettingsDto> GetSystemSettings()
        {
            var settingsList = await _context.SystemSettings.AsNoTracking().ToListAsync();

            EmailSettings? emailSetting = null;
            try
            {
                emailSetting = await _context.EmailSettings.AsNoTracking().FirstOrDefaultAsync();
            }
            catch
            {
                // In multi-tenancy, email settings can be in tenant DB or systemsettings
            }

            var dto = new SystemSettingsDto
            {
                AppName = settingsList.FirstOrDefault(s => s.SettingKey == "AppName")?.SettingValue ?? "Employee Management System",
                CompanyLogoUrl = settingsList.FirstOrDefault(s => s.SettingKey == "CompanyLogoUrl")?.SettingValue,
                DefaultTimeZone = settingsList.FirstOrDefault(s => s.SettingKey == "DefaultTimeZone")?.SettingValue ?? "UTC",
                DefaultLanguage = settingsList.FirstOrDefault(s => s.SettingKey == "DefaultLanguage")?.SettingValue ?? "en",
                SessionTimeoutMinutes = int.TryParse(settingsList.FirstOrDefault(s => s.SettingKey == "SessionTimeoutMinutes")?.SettingValue, out int timeout) ? timeout : 120,
                MaxFileUploadSizeMB = int.TryParse(settingsList.FirstOrDefault(s => s.SettingKey == "MaxFileUploadSizeMB")?.SettingValue, out int maxMb) ? maxMb : 10,
                AllowedDocumentTypes = settingsList.FirstOrDefault(s => s.SettingKey == "AllowedDocumentTypes")?.SettingValue ?? ".pdf,.docx,.xlsx,.png,.jpg,.jpeg",
                MaintenanceMode = bool.TryParse(settingsList.FirstOrDefault(s => s.SettingKey == "MaintenanceMode")?.SettingValue, out bool maint) && maint,
                GeneralNotes = settingsList.FirstOrDefault(s => s.SettingKey == "GeneralNotes")?.SettingValue,
                EmailConfigured = emailSetting != null && !string.IsNullOrWhiteSpace(emailSetting.SmtpHost),
                SmtpHost = emailSetting?.SmtpHost,
                SenderEmail = emailSetting?.SenderEmail
            };

            return dto;
        }

        public async Task<SystemSettingsDto> UpdateSystemSettings(UpdateSystemSettingsDto dto, ClaimsPrincipal? user, string? ipAddress)
        {
            var map = new Dictionary<string, string?>
            {
                ["AppName"] = dto.AppName,
                ["CompanyLogoUrl"] = dto.CompanyLogoUrl,
                ["DefaultTimeZone"] = dto.DefaultTimeZone,
                ["DefaultLanguage"] = dto.DefaultLanguage,
                ["SessionTimeoutMinutes"] = dto.SessionTimeoutMinutes.ToString(),
                ["MaxFileUploadSizeMB"] = dto.MaxFileUploadSizeMB.ToString(),
                ["AllowedDocumentTypes"] = dto.AllowedDocumentTypes,
                ["MaintenanceMode"] = dto.MaintenanceMode.ToString(),
                ["GeneralNotes"] = dto.GeneralNotes
            };

            foreach (var kvp in map)
            {
                var existing = await _context.SystemSettings.FirstOrDefaultAsync(s => s.SettingKey == kvp.Key);
                if (existing == null)
                {
                    _context.SystemSettings.Add(new SystemSetting
                    {
                        SettingKey = kvp.Key,
                        SettingValue = kvp.Value,
                        GroupName = "General",
                        UpdatedAt = DateTime.UtcNow,
                        UpdatedBy = user?.FindFirst(ClaimTypes.Email)?.Value ?? "SuperAdmin"
                    });
                }
                else
                {
                    existing.SettingValue = kvp.Value;
                    existing.UpdatedAt = DateTime.UtcNow;
                    existing.UpdatedBy = user?.FindFirst(ClaimTypes.Email)?.Value ?? "SuperAdmin";
                }
            }

            await _context.SaveChangesAsync();

            await _auditLogService.LogAsync(
                action: "UpdateSettings",
                module: "SystemSettings",
                description: "Super Admin updated system configuration parameters.",
                newValue: JsonSerializer.Serialize(dto),
                user: user,
                ipAddress: ipAddress);

            return await GetSystemSettings();
        }

        // =========================================================
        // 10. GLOBAL SEARCH
        // =========================================================
        public async Task<GlobalSearchResponseDto> GlobalSearch(string keyword)
        {
            var response = new GlobalSearchResponseDto
            {
                Keyword = keyword ?? string.Empty
            };

            if (string.IsNullOrWhiteSpace(keyword) || keyword.Trim().Length < 2)
            {
                return response;
            }

            keyword = keyword.Trim().ToLower();

            // 1. Organizations
            var orgs = await _context.Organizations
                .AsNoTracking()
                .Where(o => !o.IsDeleted && (o.OrganizationName.ToLower().Contains(keyword) || (o.OrganizationCode != null && o.OrganizationCode.ToLower().Contains(keyword))))
                .Take(5)
                .Select(o => new GlobalSearchResultItemDto
                {
                    Id = o.Id.ToString(),
                    Title = o.OrganizationName,
                    Subtitle = $"Code: {o.OrganizationCode ?? "N/A"} | Contact: {o.ContactPerson ?? "N/A"}",
                    EntityType = "Organization",
                    Status = o.Status,
                    NavigationRoute = $"/superadmin/organizations/{o.Id}"
                })
                .ToListAsync();

            // 2. Admins
            var admins = await _context.Admins
                .AsNoTracking()
                .Where(a => a.Email.ToLower().Contains(keyword) || (a.FullName != null && a.FullName.ToLower().Contains(keyword)))
                .Take(5)
                .Select(a => new GlobalSearchResultItemDto
                {
                    Id = a.Id.ToString(),
                    Title = a.FullName ?? a.Email,
                    Subtitle = $"Email: {a.Email} | Org: {a.OrganizationName ?? "Unassigned"}",
                    EntityType = "Admin",
                    Status = a.IsActive ? "Active" : "Inactive",
                    NavigationRoute = $"/superadmin/admins/{a.Id}"
                })
                .ToListAsync();

            // 3. Employees
            var employees = new List<GlobalSearchResultItemDto>();
            try
            {
                employees = await _context.Employees
                    .AsNoTracking()
                    .Where(e => e.Name.ToLower().Contains(keyword) || e.Employee_Id.ToLower().Contains(keyword) || (e.Email != null && e.Email.ToLower().Contains(keyword)))
                    .Take(5)
                    .Select(e => new GlobalSearchResultItemDto
                    {
                        Id = e.Employee_Id,
                        Title = e.Name,
                        Subtitle = $"ID: {e.Employee_Id} | Dept: {e.Department} | Role: {e.RoleName}",
                        EntityType = "Employee",
                        Status = e.Status,
                        NavigationRoute = $"/superadmin/employees/{e.Employee_Id}"
                    })
                    .ToListAsync();
            }
            catch
            {
                // In multi-tenancy, employees belong to tenant databases
            }

            response.Organizations = orgs;
            response.Admins = admins;
            response.Employees = employees;
            response.TotalMatches = orgs.Count + admins.Count + employees.Count;

            return response;
        }

        // =========================================================
        // 11. NOTIFICATIONS & ALERTS
        // =========================================================
        public async Task<List<SuperAdminNotificationDto>> GetNotifications(bool unreadOnly)
        {
            var query = _context.SuperAdminNotifications.AsNoTracking();

            if (unreadOnly)
            {
                query = query.Where(n => !n.IsRead);
            }

            return await query
                .OrderByDescending(n => n.CreatedAt)
                .Take(50)
                .Select(n => new SuperAdminNotificationDto
                {
                    Id = n.Id,
                    Title = n.Title,
                    Message = n.Message,
                    Type = n.Type,
                    IsRead = n.IsRead,
                    CreatedAt = n.CreatedAt
                })
                .ToListAsync();
        }

        public async Task<int> GetUnreadNotificationCount()
        {
            return await _context.SuperAdminNotifications.CountAsync(n => !n.IsRead);
        }

        public async Task<bool> MarkNotificationAsRead(int id)
        {
            var n = await _context.SuperAdminNotifications.FirstOrDefaultAsync(x => x.Id == id);
            if (n == null) return false;

            n.IsRead = true;
            await _context.SaveChangesAsync();
            return true;
        }

        // =========================================================
        // LANDING PAGE LOGO
        // =========================================================
        public async Task<object> UploadLandingLogo(IFormFile file)
        {
            if (file == null || file.Length == 0)
            {
                return new { Success = false, Message = "No file selected." };
            }

            var allowedExtensions = new[] { ".png", ".jpg", ".jpeg", ".webp", ".svg" };
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            if (!allowedExtensions.Contains(extension))
            {
                return new { Success = false, Message = "Only PNG, JPG, JPEG, WEBP and SVG files are allowed." };
            }

            var uploadsFolder = Path.Combine(_environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"), "uploads", "branding");
            if (!Directory.Exists(uploadsFolder))
            {
                Directory.CreateDirectory(uploadsFolder);
            }

            var fileName = $"landing_logo_{DateTime.UtcNow.Ticks}{extension}";
            var filePath = Path.Combine(uploadsFolder, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            var logoUrl = "/uploads/branding/" + fileName;

            var settings = await _context.LandingSettings.FirstOrDefaultAsync();
            if (settings == null)
            {
                settings = new LandingSettings
                {
                    LogoUrl = logoUrl,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.LandingSettings.Add(settings);
            }
            else
            {
                settings.LogoUrl = logoUrl;
                settings.UpdatedAt = DateTime.UtcNow;
            }
            await _context.SaveChangesAsync();

            return new
            {
                Success = true,
                Message = "Landing page logo uploaded successfully.",
                LogoUrl = logoUrl
            };
        }

        public async Task<object> GetLandingLogo()
        {
            var settings = await _context.LandingSettings.FirstOrDefaultAsync();
            return new
            {
                Success = true,
                LogoUrl = settings?.LogoUrl ?? "",
                CompanyLogo = settings?.LogoUrl ?? ""
            };
        }

        // =========================================================
        // LANDING PAGE PRICING
        // =========================================================
        public async Task<List<LandingPricingPlanDto>> GetLandingPricingPlans()
        {
            List<LandingPricingPlan> plans = new();

            try
            {
                var planSet = _masterDb != null ? _masterDb.LandingPricingPlans : _context.LandingPricingPlans;
                var db = _masterDb != null ? (DbContext)_masterDb : (DbContext)_context;

                plans = await planSet
                    .OrderBy(p => p.DisplayOrder)
                    .ToListAsync();

                // Deduplicate in case multiple rows exist with the same PlanKey
                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var distinctPlans = new List<LandingPricingPlan>();
                var duplicatesToDelete = new List<LandingPricingPlan>();

                foreach (var p in plans)
                {
                    var key = (p.PlanKey ?? string.Empty).Trim().ToLowerInvariant();
                    if (seenKeys.Add(key))
                    {
                        distinctPlans.Add(p);
                    }
                    else
                    {
                        duplicatesToDelete.Add(p);
                    }
                }

                if (duplicatesToDelete.Count > 0)
                {
                    planSet.RemoveRange(duplicatesToDelete);
                    await db.SaveChangesAsync();
                    plans = distinctPlans;
                }

                if (plans.Count == 0)
                {
                    var defaultPlans = GetDefaultPricingPlans();
                    planSet.AddRange(defaultPlans);
                    await db.SaveChangesAsync();
                    plans = defaultPlans;
                }
            }
            catch
            {
                if (plans.Count == 0)
                {
                    plans = GetDefaultPricingPlans();
                }
            }

            return plans.Select(p =>
            {
                List<string> featuresList;
                try
                {
                    featuresList = JsonSerializer.Deserialize<List<string>>(p.FeaturesJson) ?? new List<string>();
                }
                catch
                {
                    featuresList = new List<string>();
                }

                return new LandingPricingPlanDto
                {
                    Id = p.Id,
                    PlanKey = p.PlanKey,
                    Name = p.Name,
                    MonthlyPrice = p.MonthlyPrice,
                    AnnualPrice = p.AnnualPrice,
                    Note = p.Note,
                    Description = p.Description,
                    Features = featuresList,
                    CtaLabel = p.CtaLabel,
                    CtaLink = p.CtaLink,
                    IsFeatured = p.IsFeatured,
                    DisplayOrder = p.DisplayOrder
                };
            }).ToList();
        }

        public async Task<object> UpdateLandingPricingPlans(List<UpdateLandingPricingPlanDto> inputPlans)
        {
            var planSet = _masterDb != null ? _masterDb.LandingPricingPlans : _context.LandingPricingPlans;
            var db = _masterDb != null ? (DbContext)_masterDb : (DbContext)_context;

            var existingPlans = await planSet.ToListAsync();

            if (inputPlans == null)
            {
                inputPlans = new List<UpdateLandingPricingPlanDto>();
            }

            var inputKeys = inputPlans
                .Where(i => !string.IsNullOrWhiteSpace(i.PlanKey))
                .Select(i => i.PlanKey.Trim().ToLowerInvariant())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            // 1. Remove plans omitted from inputPlans (actual deletion when user deletes a plan)
            var toDelete = existingPlans
                .Where(p => !inputKeys.Contains((p.PlanKey ?? string.Empty).Trim().ToLowerInvariant()))
                .ToList();

            if (toDelete.Count > 0)
            {
                planSet.RemoveRange(toDelete);
                foreach (var del in toDelete)
                {
                    existingPlans.Remove(del);
                }
            }

            // 2. Remove duplicate rows for the same PlanKey
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var duplicatesToDelete = new List<LandingPricingPlan>();
            foreach (var p in existingPlans.ToList())
            {
                var key = (p.PlanKey ?? string.Empty).Trim().ToLowerInvariant();
                if (!seen.Add(key))
                {
                    duplicatesToDelete.Add(p);
                    existingPlans.Remove(p);
                }
            }
            if (duplicatesToDelete.Count > 0)
            {
                planSet.RemoveRange(duplicatesToDelete);
            }

            // 3. Add or update incoming plans
            foreach (var input in inputPlans)
            {
                if (string.IsNullOrWhiteSpace(input.PlanKey))
                    continue;

                var key = input.PlanKey.Trim().ToLowerInvariant();
                var plan = existingPlans.FirstOrDefault(p =>
                    string.Equals((p.PlanKey ?? string.Empty).Trim(), key, StringComparison.OrdinalIgnoreCase));

                if (plan == null)
                {
                    plan = new LandingPricingPlan
                    {
                        PlanKey = key,
                        Name = input.Name ?? input.PlanKey
                    };
                    planSet.Add(plan);
                    existingPlans.Add(plan);
                }

                if (input.Name != null) plan.Name = input.Name;
                if (input.MonthlyPrice.HasValue) plan.MonthlyPrice = input.MonthlyPrice;
                if (input.AnnualPrice.HasValue)
                {
                    plan.AnnualPrice = input.AnnualPrice;
                }
                else if (input.MonthlyPrice.HasValue && plan.MonthlyPrice.HasValue)
                {
                    plan.AnnualPrice = (int)Math.Round(plan.MonthlyPrice.Value * 12 * 0.8);
                }

                if (input.Note != null) plan.Note = input.Note;
                if (input.Description != null) plan.Description = input.Description;
                if (input.Features != null) plan.FeaturesJson = JsonSerializer.Serialize(input.Features);
                if (input.CtaLabel != null) plan.CtaLabel = input.CtaLabel;
                if (input.CtaLink != null) plan.CtaLink = input.CtaLink;
                if (input.IsFeatured.HasValue) plan.IsFeatured = input.IsFeatured.Value;
                if (input.DisplayOrder.HasValue) plan.DisplayOrder = input.DisplayOrder.Value;
            }

            await db.SaveChangesAsync();

            return new
            {
                Success = true,
                Message = "Landing pricing plans updated successfully.",
                Plans = await GetLandingPricingPlans()
            };
        }

        public async Task<object> DeleteLandingPricingPlan(string planKey)
        {
            if (string.IsNullOrWhiteSpace(planKey))
            {
                return new { Success = false, Message = "Plan key is required." };
            }

            var planSet = _masterDb != null ? _masterDb.LandingPricingPlans : _context.LandingPricingPlans;
            var db = _masterDb != null ? (DbContext)_masterDb : (DbContext)_context;

            var key = planKey.Trim().ToLowerInvariant();
            var plansToDelete = await planSet
                .Where(p => (p.PlanKey != null && p.PlanKey.ToLower() == key))
                .ToListAsync();

            if (plansToDelete.Count == 0 && int.TryParse(planKey, out int planId))
            {
                plansToDelete = await planSet.Where(p => p.Id == planId).ToListAsync();
            }

            if (plansToDelete.Count > 0)
            {
                planSet.RemoveRange(plansToDelete);
                await db.SaveChangesAsync();
                return new
                {
                    Success = true,
                    Message = "Landing pricing plan deleted successfully.",
                    Plans = await GetLandingPricingPlans()
                };
            }

            return new { Success = false, Message = "Pricing plan not found." };
        }

        private static List<LandingPricingPlan> GetDefaultPricingPlans()
        {
            return new List<LandingPricingPlan>
            {
                new()
                {
                    PlanKey = "starter",
                    Name = "Starter",
                    MonthlyPrice = 2499,
                    AnnualPrice = 23990,
                    Note = "Upto 20 members",
                    Description = "A focused package for small teams that need core HR essentials and quick setup.",
                    FeaturesJson = JsonSerializer.Serialize(new List<string>
                    {
                        "Employee records",
                        "Attendance tracking",
                        "Leave requests",
                        "Email support"
                    }),
                    CtaLabel = "Start Free Trial",
                    CtaLink = "/register",
                    IsFeatured = false,
                    DisplayOrder = 1
                },
                new()
                {
                    PlanKey = "growth",
                    Name = "Growth",
                    MonthlyPrice = 4999,
                    AnnualPrice = 47990,
                    Note = "Upto 40 members",
                    Description = "The best fit for scaling teams that want workflow automation and richer analytics.",
                    FeaturesJson = JsonSerializer.Serialize(new List<string>
                    {
                        "Everything in Starter",
                        "Payroll automation",
                        "Performance reviews",
                        "Priority support"
                    }),
                    CtaLabel = "Choose Growth",
                    CtaLink = "/register",
                    IsFeatured = true,
                    DisplayOrder = 2
                },
                new()
                {
                    PlanKey = "enterprise",
                    Name = "Enterprise",
                    MonthlyPrice = null,
                    AnnualPrice = null,
                    Note = "Tailored pricing",
                    Description = "Built for larger organizations that need advanced controls, integrations, and onboarding.",
                    FeaturesJson = JsonSerializer.Serialize(new List<string>
                    {
                        "Custom workflows",
                        "SSO and permissions",
                        "Dedicated onboarding",
                        "API integrations"
                    }),
                    CtaLabel = "Contact Peoplehrsync",
                    CtaLink = "#request-demo",
                    IsFeatured = false,
                    DisplayOrder = 3
                }
            };
        }

        public async Task<bool> MarkAllNotificationsAsRead()
        {
            var unread = await _context.SuperAdminNotifications.Where(n => !n.IsRead).ToListAsync();
            foreach (var n in unread)
            {
                n.IsRead = true;
            }
            await _context.SaveChangesAsync();
            return true;
        }

        // =========================================================
        // TENANT ORGANIZATION & BASELINE SYNCHRONIZATION HELPERS
        // =========================================================
        private async Task SyncOrganizationToTenantDatabaseAsync(Organization org)
        {
            if (org == null || string.IsNullOrWhiteSpace(org.DatabaseName))
                return;

            try
            {
                var template = _configuration.GetConnectionString("TenantConnectionTemplate")
                    ?? "Server={Host};Port={Port};Database={Database};User={User};Password={Password};SslMode=None;AllowPublicKeyRetrieval=True;Allow User Variables=True;";

                var connStr = template
                    .Replace("{Host}", string.IsNullOrWhiteSpace(org.DbHost) ? "localhost" : org.DbHost)
                    .Replace("{Port}", (org.DbPort > 0 ? org.DbPort : 3306).ToString())
                    .Replace("{Database}", org.DatabaseName)
                    .Replace("{User}", string.IsNullOrWhiteSpace(org.DbUser) ? "root" : org.DbUser)
                    .Replace("{Password}", org.DbPassword ?? "");

                using var conn = new MySqlConnection(connStr);
                await conn.OpenAsync();

                // 1. Sync Organization row
                using (var checkCmd = new MySqlCommand("SHOW TABLES LIKE 'organizations';", conn))
                {
                    var exists = await checkCmd.ExecuteScalarAsync();
                    if (exists != null)
                    {
                        using var upsertCmd = new MySqlCommand(@"
                            INSERT INTO organizations (
                                Id, OrganizationName, OrganizationCode, ContactPerson, Email, PhoneNumber,
                                Address, City, State, Country, Status, IsDeleted, CreatedDate, UpdatedDate
                            )
                            VALUES (
                                @Id, @OrganizationName, @OrganizationCode, @ContactPerson, @Email, @PhoneNumber,
                                @Address, @City, @State, @Country, @Status, @IsDeleted, @CreatedDate, @UpdatedDate
                            )
                            ON DUPLICATE KEY UPDATE
                                OrganizationName = VALUES(OrganizationName),
                                OrganizationCode = VALUES(OrganizationCode),
                                ContactPerson = VALUES(ContactPerson),
                                Email = VALUES(Email),
                                PhoneNumber = VALUES(PhoneNumber),
                                Address = VALUES(Address),
                                City = VALUES(City),
                                State = VALUES(State),
                                Country = VALUES(Country),
                                Status = VALUES(Status),
                                IsDeleted = VALUES(IsDeleted),
                                UpdatedDate = VALUES(UpdatedDate);", conn);

                        upsertCmd.Parameters.AddWithValue("@Id", org.Id);
                        upsertCmd.Parameters.AddWithValue("@OrganizationName", org.OrganizationName ?? "");
                        upsertCmd.Parameters.AddWithValue("@OrganizationCode", org.OrganizationCode ?? "");
                        upsertCmd.Parameters.AddWithValue("@ContactPerson", org.ContactPerson ?? "");
                        upsertCmd.Parameters.AddWithValue("@Email", org.Email ?? "");
                        upsertCmd.Parameters.AddWithValue("@PhoneNumber", org.PhoneNumber ?? "");
                        upsertCmd.Parameters.AddWithValue("@Address", org.Address ?? "");
                        upsertCmd.Parameters.AddWithValue("@City", org.City ?? "");
                        upsertCmd.Parameters.AddWithValue("@State", org.State ?? "");
                        upsertCmd.Parameters.AddWithValue("@Country", string.IsNullOrWhiteSpace(org.Country) ? "India" : org.Country);
                        upsertCmd.Parameters.AddWithValue("@Status", string.IsNullOrWhiteSpace(org.Status) ? "Active" : org.Status);
                        upsertCmd.Parameters.AddWithValue("@IsDeleted", org.IsDeleted ? 1 : 0);
                        upsertCmd.Parameters.AddWithValue("@CreatedDate", org.CreatedDate != default ? org.CreatedDate : DateTime.UtcNow);
                        upsertCmd.Parameters.AddWithValue("@UpdatedDate", org.UpdatedDate ?? DateTime.UtcNow);

                        await upsertCmd.ExecuteNonQueryAsync();
                    }
                }

                // 2. Ensure TemplateModuleMaster is seeded if table exists and empty
                using (var checkTmplCmd = new MySqlCommand("SHOW TABLES LIKE 'templatemodulemaster';", conn))
                {
                    var tmplExists = await checkTmplCmd.ExecuteScalarAsync();
                    if (tmplExists != null)
                    {
                        using var countCmd = new MySqlCommand("SELECT COUNT(*) FROM templatemodulemaster;", conn);
                        var count = Convert.ToInt32(await countCmd.ExecuteScalarAsync());
                        if (count == 0)
                        {
                            using var seedCmd = new MySqlCommand(@"
                                INSERT IGNORE INTO templatemodulemaster (ModuleId, ModuleCode, ModuleName, Description, IsMergeTemplate, IsActive, DisplayOrder, CreatedDate)
                                VALUES 
                                (1, 'OFFER', 'Offer Letter', 'Offer Letter Templates', 0, 1, 0, NOW()),
                                (2, 'PAYSLIP', 'Payslip', 'Payslip Templates', 0, 1, 0, NOW()),
                                (3, 'RELIEVING', 'Relieving Letter', 'Relieving Letter Template', 0, 1, 0, NOW()),
                                (4, 'APPRAISAL', 'Appraisal Letter', 'Appraisal Letter Template', 0, 1, 0, NOW());", conn);
                            await seedCmd.ExecuteNonQueryAsync();
                        }
                    }
                }

                // 3. Ensure core default roles exist if table exists and empty
                using (var checkRolesCmd = new MySqlCommand("SHOW TABLES LIKE 'roles';", conn))
                {
                    var rolesExist = await checkRolesCmd.ExecuteScalarAsync();
                    if (rolesExist != null)
                    {
                        using var countCmd = new MySqlCommand("SELECT COUNT(*) FROM roles WHERE OrganizationId = @OrgId OR OrganizationId IS NULL;", conn);
                        countCmd.Parameters.AddWithValue("@OrgId", org.Id);
                        var count = Convert.ToInt32(await countCmd.ExecuteScalarAsync());
                        if (count == 0)
                        {
                            using var seedRolesCmd = new MySqlCommand(@"
                                INSERT INTO roles (Name, IsActive, OrganizationId)
                                VALUES 
                                ('Employee', 1, @OrgId),
                                ('HR', 1, @OrgId),
                                ('Manager', 1, @OrgId),
                                ('Operational Manager', 1, @OrgId);", conn);
                            seedRolesCmd.Parameters.AddWithValue("@OrgId", org.Id);
                            await seedRolesCmd.ExecuteNonQueryAsync();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SyncOrganizationToTenantDatabaseAsync Error] Failed syncing org {org.OrganizationName} to {org.DatabaseName}: {ex.Message}");
            }
        }

        // =========================================================
        // TENANT ADMIN SYNCHRONIZATION HELPERS
        // =========================================================
        private async Task SyncAdminToTenantDatabaseAsync(Admin admin, int? previousOrgId = null)
        {
            if (admin == null || string.IsNullOrWhiteSpace(admin.Email))
                return;

            try
            {
                // 1. If admin moved from another organization, clean up old tenant DB
                if (previousOrgId.HasValue && previousOrgId.Value > 0 && previousOrgId.Value != admin.OrganizationId)
                {
                    await RemoveAdminFromTenantDatabaseAsync(admin.Email, previousOrgId.Value);
                }

                // 2. If admin has an assigned organization, sync to the target tenant DB
                if (!admin.OrganizationId.HasValue || admin.OrganizationId.Value <= 0)
                    return;

                var org = await _context.Organizations
                    .AsNoTracking()
                    .FirstOrDefaultAsync(o => o.Id == admin.OrganizationId.Value && !o.IsDeleted);

                if (org == null || string.IsNullOrWhiteSpace(org.DatabaseName))
                    return;

                // Ensure tenant database has the organization and baseline lookups
                await SyncOrganizationToTenantDatabaseAsync(org);

                var connStr = BuildTenantConnectionString(org);

                using var conn = new MySqlConnection(connStr);
                await conn.OpenAsync();

                // Check if admins table exists in tenant DB
                using (var checkCmd = new MySqlCommand("SHOW TABLES LIKE 'admins';", conn))
                {
                    var exists = await checkCmd.ExecuteScalarAsync();
                    if (exists == null) return;
                }

                // Check if admin already exists by email
                int existingId = 0;
                using (var selectCmd = new MySqlCommand("SELECT id FROM admins WHERE LOWER(Email) = LOWER(@Email) LIMIT 1;", conn))
                {
                    selectCmd.Parameters.AddWithValue("@Email", admin.Email.Trim());
                    var scalar = await selectCmd.ExecuteScalarAsync();
                    if (scalar != null && scalar != DBNull.Value)
                    {
                        existingId = Convert.ToInt32(scalar);
                    }
                }

                if (existingId > 0)
                {
                    using var updateCmd = new MySqlCommand(@"
                        UPDATE admins 
                        SET Password = @Password, 
                            Role = @Role, 
                            IsActive = @IsActive, 
                            OrganizationId = @OrganizationId, 
                            OrganizationName = @OrganizationName, 
                            FullName = @FullName, 
                            PhoneNumber = @PhoneNumber
                        WHERE id = @Id;", conn);

                    updateCmd.Parameters.AddWithValue("@Password", admin.Password ?? "");
                    updateCmd.Parameters.AddWithValue("@Role", string.IsNullOrWhiteSpace(admin.Role) ? "Admin" : admin.Role);
                    updateCmd.Parameters.AddWithValue("@IsActive", admin.IsActive ? 1 : 0);
                    updateCmd.Parameters.AddWithValue("@OrganizationId", admin.OrganizationId ?? (object)DBNull.Value);
                    updateCmd.Parameters.AddWithValue("@OrganizationName", admin.OrganizationName ?? (object)DBNull.Value);
                    updateCmd.Parameters.AddWithValue("@FullName", admin.FullName ?? (object)DBNull.Value);
                    updateCmd.Parameters.AddWithValue("@PhoneNumber", admin.PhoneNumber ?? (object)DBNull.Value);
                    updateCmd.Parameters.AddWithValue("@Id", existingId);

                    await updateCmd.ExecuteNonQueryAsync();
                }
                else
                {
                    using var insertCmd = new MySqlCommand(@"
                        INSERT INTO admins (Email, Password, Role, IsActive, OrganizationId, OrganizationName, FullName, PhoneNumber, CreatedAt)
                        VALUES (@Email, @Password, @Role, @IsActive, @OrganizationId, @OrganizationName, @FullName, @PhoneNumber, @CreatedAt);", conn);

                    insertCmd.Parameters.AddWithValue("@Email", admin.Email.Trim());
                    insertCmd.Parameters.AddWithValue("@Password", admin.Password ?? "");
                    insertCmd.Parameters.AddWithValue("@Role", string.IsNullOrWhiteSpace(admin.Role) ? "Admin" : admin.Role);
                    insertCmd.Parameters.AddWithValue("@IsActive", admin.IsActive ? 1 : 0);
                    insertCmd.Parameters.AddWithValue("@OrganizationId", admin.OrganizationId ?? (object)DBNull.Value);
                    insertCmd.Parameters.AddWithValue("@OrganizationName", admin.OrganizationName ?? (object)DBNull.Value);
                    insertCmd.Parameters.AddWithValue("@FullName", admin.FullName ?? (object)DBNull.Value);
                    insertCmd.Parameters.AddWithValue("@PhoneNumber", admin.PhoneNumber ?? (object)DBNull.Value);
                    insertCmd.Parameters.AddWithValue("@CreatedAt", admin.CreatedAt ?? DateTime.UtcNow);

                    await insertCmd.ExecuteNonQueryAsync();
                }
            }
            catch (Exception ex)
            {
                // Non-blocking: log so master DB operation succeeds even if tenant DB is still initializing
                Console.WriteLine($"[SyncAdminToTenantDatabaseAsync Error] Failed syncing admin {admin.Email}: {ex.Message}");
            }
        }

        private async Task RemoveAdminFromTenantDatabaseAsync(string email, int organizationId)
        {
            if (string.IsNullOrWhiteSpace(email) || organizationId <= 0)
                return;

            try
            {
                var org = await _context.Organizations
                    .AsNoTracking()
                    .FirstOrDefaultAsync(o => o.Id == organizationId && !o.IsDeleted);

                if (org == null || string.IsNullOrWhiteSpace(org.DatabaseName))
                    return;

                var connStr = BuildTenantConnectionString(org);

                using var conn = new MySqlConnection(connStr);
                await conn.OpenAsync();

                using var cmd = new MySqlCommand("DELETE FROM admins WHERE LOWER(Email) = LOWER(@Email);", conn);
                cmd.Parameters.AddWithValue("@Email", email.Trim());
                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[RemoveAdminFromTenantDatabaseAsync Error] Failed removing admin {email} from org {organizationId}: {ex.Message}");
            }
        }

        private string BuildTenantConnectionString(Organization org)
        {
            var masterConnStr = _configuration.GetConnectionString("MasterConnection") ?? "";
            var masterBuilder = new MySqlConnectionStringBuilder(masterConnStr);

            var template = _configuration.GetConnectionString("TenantConnectionTemplate")
                ?? "Server={Host};Port={Port};Database={Database};User={User};Password={Password};SslMode=None;AllowPublicKeyRetrieval=True;Allow User Variables=True;";

            var host = !string.IsNullOrWhiteSpace(org.DbHost) ? org.DbHost : masterBuilder.Server;
            var port = org.DbPort > 0 ? org.DbPort : (masterBuilder.Port > 0 ? (int)masterBuilder.Port : 3306);
            var user = !string.IsNullOrWhiteSpace(org.DbUser) ? org.DbUser : masterBuilder.UserID;
            var pass = !string.IsNullOrWhiteSpace(org.DbPassword) ? org.DbPassword : masterBuilder.Password;

            return template
                .Replace("{Host}", host)
                .Replace("{Port}", port.ToString())
                .Replace("{Database}", org.DatabaseName)
                .Replace("{User}", user)
                .Replace("{Password}", pass);
        }

        private async Task<int> GetTenantEmployeeCountAsync(Organization? org)
        {
            if (org == null || string.IsNullOrWhiteSpace(org.DatabaseName))
                return 0;

            try
            {
                var connStr = BuildTenantConnectionString(org);

                using var conn = new MySqlConnection(connStr);
                await conn.OpenAsync();

                using var cmd = new MySqlCommand("SELECT COUNT(*) FROM employees;", conn);
                var res = await cmd.ExecuteScalarAsync();
                if (res != null && res != DBNull.Value)
                {
                    return Convert.ToInt32(res);
                }
            }
            catch
            {
                // Fallback to 0 if tenant DB or employees table cannot be reached
            }

            return 0;
        }

        private async Task<int> GetTenantEmployeeCountAsync(int organizationId)
        {
            var org = await _context.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == organizationId && !o.IsDeleted);
            if (org == null) return 0;
            return await GetTenantEmployeeCountAsync(org);
        }
    }
}
