using DocumentFormat.OpenXml.Spreadsheet;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Master;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class UserController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext _masterDb;
        private readonly IEmailService _emailService;
        private readonly JwtHelper _jwtHelper;
        private readonly IAdminNotificationService _notificationService;
        private readonly IAuditLogService _auditLogService;
        private readonly ITenantProvider _tenantProvider;

        public UserController(
            AppDbContext context,
            MasterDbContext masterDb,
            IEmailService emailService,
            JwtHelper jwtHelper,
            IAdminNotificationService notificationService,
            IAuditLogService auditLogService,
            ITenantProvider tenantProvider)
        {
            _context = context;
            _masterDb = masterDb;
            _emailService = emailService;
            _jwtHelper = jwtHelper;
            _notificationService = notificationService;
            _auditLogService = auditLogService;
            _tenantProvider = tenantProvider;
        }

        private async Task EnsureTenantContextByEmailAsync(string email, int? organizationId = null) // varsha - Optional organizationId and org scan fallback for tenant resolution
        {
            if (string.IsNullOrWhiteSpace(email))
                return;

            string normalizedEmail = email.Trim().ToLowerInvariant(); // varsha

            try
            {
                var masterUser = await _masterDb.MasterUsers
                    .FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);

                if (masterUser != null && !string.IsNullOrWhiteSpace(masterUser.OrganizationCode))
                {
                    _tenantProvider.SetCurrentTenant(masterUser.OrganizationCode);
                    var tenantConnStr = _tenantProvider.GetTenantConnectionString();
                    _context.Database.SetConnectionString(tenantConnStr);
                    return; // varsha - Tenant resolved from MasterUsers
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UserController] MasterUsers lookup skipped: {ex.Message}"); // varsha
            }

            try // varsha - Fallback to OrganizationId or scanning active organizations when MasterUsers is unavailable
            { // varsha
                if (organizationId.HasValue && organizationId.Value > 0) // varsha
                { // varsha
                    var org = await _masterDb.Organizations // varsha
                        .AsNoTracking() // varsha
                        .FirstOrDefaultAsync(o => o.Id == organizationId.Value && !o.IsDeleted); // varsha

                    if (org != null && !string.IsNullOrWhiteSpace(org.OrganizationCode)) // varsha
                    { // varsha
                        _tenantProvider.SetCurrentTenant(org.OrganizationCode); // varsha
                        var tenantConnStr = _tenantProvider.GetTenantConnectionString(); // varsha
                        _context.Database.SetConnectionString(tenantConnStr); // varsha
                        return; // varsha
                    } // varsha
                } // varsha

                var currentOrgCode = _tenantProvider.GetCurrentOrganizationCode(); // varsha
                if (!string.IsNullOrWhiteSpace(currentOrgCode) && !string.Equals(currentOrgCode, "master", StringComparison.OrdinalIgnoreCase)) // varsha
                { // varsha
                    return; // varsha
                } // varsha

                var originalConnStr = _context.Database.GetConnectionString(); // varsha
                var activeOrgs = await _masterDb.Organizations // varsha
                    .AsNoTracking() // varsha
                    .Where(o => !o.IsDeleted && !string.IsNullOrWhiteSpace(o.OrganizationCode) && !string.IsNullOrWhiteSpace(o.DatabaseName)) // varsha
                    .ToListAsync(); // varsha

                foreach (var org in activeOrgs) // varsha
                { // varsha
                    try // varsha
                    { // varsha
                        _tenantProvider.SetCurrentTenant(org.OrganizationCode!); // varsha
                        var tenantConnStr = _tenantProvider.GetTenantConnectionString(); // varsha
                        if (string.IsNullOrWhiteSpace(tenantConnStr)) continue; // varsha

                        _context.Database.SetConnectionString(tenantConnStr); // varsha
                        bool matched = await _context.OnboardingCandidates.AsNoTracking().AnyAsync(x => x.Email.ToLower() == normalizedEmail) // varsha
                                    || await _context.Users.AsNoTracking().AnyAsync(x => x.Email.ToLower() == normalizedEmail) // varsha
                                    || await _context.Employees.AsNoTracking().AnyAsync(x => x.Email != null && x.Email.ToLower() == normalizedEmail); // varsha

                        if (matched) // varsha
                        { // varsha
                            return; // varsha
                        } // varsha
                    } // varsha
                    catch // varsha
                    { // varsha
                        // Skip unreachable tenant database // varsha
                    } // varsha
                } // varsha

                _tenantProvider.SetCurrentTenant(string.Empty); // varsha
                if (!string.IsNullOrWhiteSpace(originalConnStr)) // varsha
                { // varsha
                    _context.Database.SetConnectionString(originalConnStr); // varsha
                } // varsha
            } // varsha
            catch (Exception ex) // varsha
            { // varsha
                Console.WriteLine($"[UserController] Auto-detect tenant fallback failed: {ex.Message}"); // varsha
            } // varsha
        }

        // varsha - Server-side validation of onboarding existence, completion, email match, and duplicate registration
        private async Task<(bool IsEligible, string Code, string Message, OnboardingCandidate? Candidate, Employee? Employee)> // varsha
            ValidateOnboardingEligibilityForRegistrationAsync(string email, int? organizationId = null, string? expectedOnboardingId = null) // varsha
        { // varsha
            string trimmedEmail = email.Trim(); // varsha
            string normalizedEmail = trimmedEmail.ToLowerInvariant(); // varsha

            await EnsureTenantContextByEmailAsync(trimmedEmail, organizationId); // varsha

            var existingUser = await _context.Users // varsha
                .FirstOrDefaultAsync(x => x.Email.ToLower() == normalizedEmail); // varsha

            var candidate = await _context.OnboardingCandidates // varsha
                .FirstOrDefaultAsync(x => x.Email.ToLower() == normalizedEmail); // varsha

            if (candidate == null) // varsha
            { // varsha
                if (existingUser != null) // varsha
                { // varsha
                    return (false, "ALREADY_REGISTERED", "An account with this email is already registered. Please log in.", null, null); // varsha
                } // varsha

                return (false, "ONBOARDING_NOT_FOUND", "This email was not created through the company onboarding process. Please contact HR/Admin to initiate your onboarding first.", null, null); // varsha
            } // varsha

            if (existingUser != null) // varsha
            { // varsha
                return (false, "ALREADY_REGISTERED", "An account with this onboarding email is already registered. Please log in.", candidate, null); // varsha
            } // varsha

            if (!string.IsNullOrWhiteSpace(expectedOnboardingId) && // varsha
                !string.Equals(candidate.OnboardingId.Trim(), expectedOnboardingId.Trim(), StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return (false, "EMAIL_MISMATCH", "Registration email must match the email used during onboarding.", candidate, null); // varsha
            } // varsha

            var personalInfo = await _context.OnboardingPersonalInfos // varsha
                .AsNoTracking() // varsha
                .FirstOrDefaultAsync(p => p.OnboardingId == candidate.OnboardingId); // varsha

            if (personalInfo != null && // varsha
                !string.IsNullOrWhiteSpace(personalInfo.Email) && // varsha
                !string.Equals(personalInfo.Email.Trim(), candidate.Email.Trim(), StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return (false, "EMAIL_MISMATCH", "Registration email does not match the email recorded during onboarding.", candidate, null); // varsha
            } // varsha

            var employee = await _context.Employees // varsha - Allow registration once HR/Admin created the onboarding record; details are completed post-login
                .FirstOrDefaultAsync(e => e.Email != null && e.Email.ToLower() == normalizedEmail); // varsha

            return (true, "ELIGIBLE", "Onboarding email verified. You may proceed with registration.", candidate, employee); // varsha
        } // varsha

        // ============================================================
        // VERIFY REGISTRATION EMAIL (ONBOARDING-BASED FLOW)
        // ============================================================

        [HttpPost("verify-registration-email")] // varsha - Step 3: Verify company onboarding email and completion status before allowing registration
        public async Task<IActionResult> VerifyRegistrationEmail([FromBody] VerifyRegistrationEmailDto dto) // varsha
        { // varsha
            if (!ModelState.IsValid || dto == null || string.IsNullOrWhiteSpace(dto.Email)) // varsha
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Eligible = false, // varsha
                    Code = "INVALID_EMAIL", // varsha
                    Message = "Please enter a valid company-created email address." // varsha
                }); // varsha
            } // varsha

            var eligibility = await ValidateOnboardingEligibilityForRegistrationAsync(dto.Email, dto.OrganizationId); // varsha

            if (!eligibility.IsEligible) // varsha
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Eligible = false, // varsha
                    Code = eligibility.Code, // varsha
                    Message = eligibility.Message // varsha
                }); // varsha
            } // varsha

            return Ok(new // varsha
            { // varsha
                Status = true, // varsha
                Eligible = true, // varsha
                Code = eligibility.Code, // varsha
                Message = eligibility.Message, // varsha
                Email = eligibility.Candidate!.Email, // varsha
                OnboardingId = eligibility.Candidate.OnboardingId, // varsha
                FullName = eligibility.Candidate.FullName, // varsha
                OnboardingStatus = eligibility.Candidate.Status // varsha
            }); // varsha
        } // varsha

        // ============================================================
        // GENERATE ONBOARDING ID
        // ============================================================

        private async Task<string> GenerateOnboardingId()
        {
            var lastCandidate = await _context.OnboardingCandidates
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync();

            if (lastCandidate == null)
                return "OB001";

            int number = int.Parse(
                lastCandidate.OnboardingId.Replace("OB", "")
            );

            return $"OB{(number + 1):D3}";
        }

        // ============================================================
        // REGISTER
        // ============================================================

        [HttpPost("register")]
        public async Task<IActionResult> Register(RegisterDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "Invalid registration data.",
                    Errors = ModelState
                });
            }

            if (string.IsNullOrWhiteSpace(dto.Email))
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "Email is required."
                });
            }

            if (string.IsNullOrWhiteSpace(dto.Password))
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "Password is required."
                });
            }

            if (dto.Password != dto.ConfirmPassword)
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "Passwords do not match."
                });
            }

            string email = dto.Email.Trim();

            // ========================================================
            // VERIFY ONBOARDING EXISTENCE, COMPLETION, AND UNIQUENESS
            // ========================================================

            var eligibility = await ValidateOnboardingEligibilityForRegistrationAsync( // varsha - Server-side onboarding verification prevents direct API bypass
                dto.Email, // varsha
                dto.OrganizationId, // varsha
                dto.OnboardingId); // varsha

            if (!eligibility.IsEligible) // varsha
            { // varsha
                await _auditLogService.LogActionAsync( // varsha
                    action: "BlockedRegistration", // varsha
                    module: "UserManagement", // varsha
                    entityName: "User", // varsha
                    entityId: dto.Email.Trim(), // varsha
                    description: $"Blocked registration for {dto.Email.Trim()}: {eligibility.Message}", // varsha
                    statusCode: 400); // varsha

                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Code = eligibility.Code, // varsha
                    Message = eligibility.Message // varsha
                }); // varsha
            } // varsha

            email = eligibility.Candidate!.Email.Trim(); // varsha - Use exact canonical email from onboarding record
            var employee = eligibility.Employee; // varsha

            // ========================================================
            // FIND ASSIGNED OR DEFAULT EMPLOYEE ROLE
            // ========================================================

            Role? defaultRole = null; // varsha - Prefer employee's assigned role when Employee record already exists
            if (employee?.RoleId.HasValue == true) // varsha
            { // varsha
                defaultRole = await _context.Roles // varsha
                    .FirstOrDefaultAsync(r => r.RoleId == employee.RoleId.Value); // varsha
            } // varsha

            defaultRole ??= await _context.Roles // varsha
                .FirstOrDefaultAsync(r =>
                    r.Name.ToLower() == "employee");

            if (defaultRole == null)
            {
                return StatusCode(500, new
                {
                    Status = false,
                    Message =
                        "Default role 'Employee' not found. Please seed the Roles table."
                });
            }

            // ========================================================
            // CREATE USER
            // ========================================================

            var user = new Register
            {
                FirstName = dto.FirstName.Trim(), // varsha
                LastName = dto.LastName.Trim(), // varsha
                Email = email,

                // Store BCrypt password
                Password =
                    BCrypt.Net.BCrypt.HashPassword(dto.Password),

                RoleId = defaultRole.RoleId
            };

            _context.Users.Add(user);

            await _context.SaveChangesAsync();

            // Sync to MasterUsers if organization is known
            int? resolvedOrgId = employee?.OrganizationId ?? eligibility.Candidate.OrganizationId; // varsha - Fallback to onboarding candidate OrganizationId
            if (resolvedOrgId.HasValue) // varsha
            {
                try // varsha - MasterUsers sync is best-effort when master_users table is unavailable
                { // varsha
                    var org = await _masterDb.Organizations.FirstOrDefaultAsync(o => o.Id == resolvedOrgId.Value); // varsha
                    if (org != null && !string.IsNullOrWhiteSpace(org.OrganizationCode))
                    {
                        var existingMu = await _masterDb.MasterUsers.FirstOrDefaultAsync(m => m.Email.ToLower() == email.ToLower());
                        if (existingMu == null)
                        {
                            _masterDb.MasterUsers.Add(new MasterUser
                            {
                                Email = email.ToLower(),
                                OrganizationCode = org.OrganizationCode,
                                Role = defaultRole.Name ?? "Employee",
                                IsActive = true
                            });
                            await _masterDb.SaveChangesAsync();
                        }
                        else if (string.Equals(existingMu.Role, "Onboarding", StringComparison.OrdinalIgnoreCase)) // varsha - Promote MasterUser role after registration
                        { // varsha
                            existingMu.Role = defaultRole.Name ?? "Employee"; // varsha
                            existingMu.IsActive = true; // varsha
                            await _masterDb.SaveChangesAsync(); // varsha
                        } // varsha
                    }
                } // varsha
                catch (Exception ex) // varsha
                { // varsha
                    Console.WriteLine($"[UserController] MasterUsers sync skipped: {ex.Message}"); // varsha
                } // varsha
            }

            // ========================================================
            // ADMIN NOTIFICATION
            // ========================================================

            await _notificationService.CreateNotification(
      "New User Registered",
      $"{dto.FirstName} {dto.LastName} has registered successfully.");

        //   Audit new user registration
        await _auditLogService.LogCreateAsync(
        module: "UserManagement",
        entityName: "User",
        entityId: user.Id.ToString(),
        description: $"User {user.Email} registered successfully with role {defaultRole.Name}.",
        newValues: new { user.Id, user.FirstName, user.LastName, user.Email, user.RoleId });

            return Ok(new
            {
                Status = true,
                Message = "Registered successfully",
                RoleAssigned = defaultRole.Name,
                Email = user.Email, // varsha
                OnboardingId = eligibility.Candidate.OnboardingId // varsha
            });
        }


        // ============================================================
        // LOGIN
        // ============================================================

        [HttpPost("login")]
        public async Task<IActionResult> Login(LoginDto dto)
        {
            try
            {
                // ====================================================
                // VALIDATION
                // ====================================================

                if (!ModelState.IsValid)
                {
                    return BadRequest(new
                    {
                        Status = false,
                        Message = "Invalid login data.",
                        Errors = ModelState
                    });
                }

                if (string.IsNullOrWhiteSpace(dto.Email))
                {
                    return Unauthorized(new
                    {
                        Status = false,
                        Message = "Email is required."
                    });
                }

                if (string.IsNullOrWhiteSpace(dto.Password))
                {
                    return Unauthorized(new
                    {
                        Status = false,
                        Message = "Password is required."
                    });
                }

                string email = dto.Email.Trim();

                // ====================================================
                // AUTO-DETECT TENANT FROM MASTER DATABASE
                // ====================================================

                await EnsureTenantContextByEmailAsync(email);

                // ====================================================
                // FIND NORMAL USER
                // ====================================================

                var user = await _context.Users
                    .FirstOrDefaultAsync(x =>
                        x.Email.ToLower() == email.ToLower());

                // ====================================================
                // USER NOT FOUND
                // CHECK INITIAL EMPLOYEE OR ONBOARDING CANDIDATE
                // ====================================================

                if (user == null)
                {
                    // 1. Check if an active employee account was created by Admin with initial password
                    var initialEmp = await _context.Employees
                        .FirstOrDefaultAsync(e => e.Email.ToLower() == email.ToLower());

                    if (initialEmp != null && !string.IsNullOrWhiteSpace(initialEmp.Password) && initialEmp.Password == dto.Password)
                    {
                        var defaultRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleId == initialEmp.RoleId)
                                          ?? await _context.Roles.FirstOrDefaultAsync(r => r.Name.ToLower() == "employee");

                        user = new Register
                        {
                            FirstName = initialEmp.Name ?? "",
                            LastName = "",
                            Email = email,
                            Password = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                            RoleId = initialEmp.RoleId ?? defaultRole?.RoleId
                        };
                        _context.Users.Add(user);
                        await _context.SaveChangesAsync();
                    }
                }

                if (user == null)
                {
                    var candidate =
                        await _context.OnboardingCandidates
                            .FirstOrDefaultAsync(x =>
                                x.Email.ToLower() ==
                                email.ToLower());

                    // ------------------------------------------------
                    // NO USER + NO CANDIDATE
                    // ------------------------------------------------

                    if (candidate == null)
                    {
                    //  - Audit failed login: user not found
                    await _auditLogService.LogActionAsync(
                    action: "FailedLogin",
        module: "Authentication",
        entityName: "User",
        entityId: email,
        description: $"Failed login attempt for non-existent user: {email}",
        statusCode: 401);

                        return Unauthorized(new
                        {
                            Status = false,
                            Message = "Invalid credentials."
                        });
                    }


                    // ------------------------------------------------
                    // ONBOARDING PASSWORD
                    // ------------------------------------------------

                    if (string.IsNullOrWhiteSpace(candidate.Password))
                    {
                        return Unauthorized(new
                        {
                            Status = false,
                            Message = "Invalid credentials."
                        });
                    }

                    bool candidatePasswordValid = false;

                    try
                    {
                        candidatePasswordValid =
                            BCrypt.Net.BCrypt.Verify(
                                dto.Password,
                                candidate.Password
                            );
                    }
                    catch
                    {
                        candidatePasswordValid = false;
                    }

                    if (!candidatePasswordValid)
                    {
                        return Unauthorized(new
                        {
                            Status = false,
                            Message = "Invalid credentials."
                        });
                    }

                    // ------------------------------------------------
                    // APPROVED CANDIDATE
                    // ------------------------------------------------

                    if (string.Equals(
                        candidate.Status,
                        "Approved",
                        StringComparison.OrdinalIgnoreCase) ||
                        string.Equals( // varsha - Block onboarding portal login once onboarding is completed
                        candidate.Status, // varsha
                        "Completed", // varsha
                        StringComparison.OrdinalIgnoreCase)) // varsha
                    {
                        return Unauthorized(new
                        {
                            Status = false,
                            Message =
                                "Your onboarding has been completed. Please complete employee registration or login using your employee account." // varsha
                        });
                    }

                    // ------------------------------------------------
                    // ONBOARDING TOKEN
                    // ------------------------------------------------

                    var onboardingToken =
                        _jwtHelper.GenerateOnboardingToken(candidate);

                    return Ok(new
                    {
                        Status = true,
                        Message = "Login successful.",
                        UserType = "Onboarding",
                        token = onboardingToken,
                        onboardingId = candidate.OnboardingId,
                        email = candidate.Email
                    });
                }

                // ====================================================
                // NORMAL USER PASSWORD VALIDATION
                // ====================================================

                if (string.IsNullOrWhiteSpace(user.Password))
                {
                    return Unauthorized(new
                    {
                        Status = false,
                        Message =
                            "Password is not configured for this account."
                    });
                }

                bool passwordValid = false;

                // ----------------------------------------------------
                // CHECK BCrypt PASSWORD
                // ----------------------------------------------------

                try
                {
                    passwordValid =
                        BCrypt.Net.BCrypt.Verify(
                            dto.Password,
                            user.Password
                        );
                }
                catch
                {
                    passwordValid = false;
                }

                // ----------------------------------------------------
                // OPTIONAL LEGACY PASSWORD SUPPORT
                // ----------------------------------------------------
                //
                // If your old database contains plain-text passwords,
                // this allows the existing user to login once.
                //
                // After successful login, the password is immediately
                // converted to BCrypt.
                //
                // New users will always use BCrypt.
                // ----------------------------------------------------

                if (!passwordValid)
                {
                    if (user.Password == dto.Password)
                    {
                        passwordValid = true;

                        user.Password =
                            BCrypt.Net.BCrypt.HashPassword(
                                dto.Password
                            );

                        await _context.SaveChangesAsync();
                    }
                }

                // ====================================================
                // WRONG PASSWORD
                // ====================================================

                if (!passwordValid)
                {
                //  - Audit failed login: invalid password
                await _auditLogService.LogActionAsync(
                action: "FailedLogin",
        module: "Authentication",
        entityName: "User",
        entityId: email,
        description: $"Failed login attempt with incorrect password for: {email}",
        statusCode: 401);

                    return Unauthorized(new
                    {
                        Status = false,
                        Message = "Invalid credentials."
                    });
                }


                // ====================================================
                // ROLE CHECK
                // ====================================================

                if (user.RoleId == null)
                {
                    var empRecord = await _context.Employees
                        .FirstOrDefaultAsync(e => e.Email.ToLower() == email.ToLower());

                    if (empRecord?.RoleId != null)
                    {
                        user.RoleId = empRecord.RoleId;
                        await _context.SaveChangesAsync();
                    }
                    else
                    {
                        return Unauthorized(new
                        {
                            Status = false,
                            Message = "Role not assigned."
                        });
                    }
                }

                // ====================================================
                // FIND ROLE
                // ====================================================

                var role = await _context.Roles
                    .FirstOrDefaultAsync(r =>
                        r.RoleId == user.RoleId);

                if (role == null)
                {
                    return Unauthorized(new
                    {
                        Status = false,
                        Message = "Role not found."
                    });
                }

                // ====================================================
                // ROLE ACTIVE CHECK
                // ====================================================

                if (!role.IsActive)
                {
                    return Unauthorized(new
                    {
                        Status = false,
                        Message =
                            "Your role is inactive. Please contact the administrator."
                    });
                }

                // ====================================================
                // FIND EMPLOYEE
                // ====================================================

                var employee = await _context.Employees
                    .FirstOrDefaultAsync(e =>
                        e.Email.ToLower() ==
                        email.ToLower());

                if (employee == null)
                {
                    var pendingCandidate = await _context.OnboardingCandidates // varsha - Allow registered onboarding users to log in and open Add Details before Employee creation
                        .FirstOrDefaultAsync(x => x.Email.ToLower() == email.ToLower()); // varsha

                    if (pendingCandidate != null && // varsha
                        !string.Equals(pendingCandidate.Status?.Trim(), "Approved", StringComparison.OrdinalIgnoreCase)) // varsha
                    { // varsha
                        var onboardingToken = _jwtHelper.GenerateOnboardingToken(pendingCandidate); // varsha

                        await _auditLogService.LogActionAsync( // varsha
                            action: "Login", // varsha
                            module: "Authentication", // varsha
                            entityName: "OnboardingCandidate", // varsha
                            entityId: pendingCandidate.OnboardingId, // varsha
                            description: $"Registered user {pendingCandidate.Email} logged in for onboarding details.", // varsha
                            statusCode: 200); // varsha

                        return Ok(new // varsha
                        { // varsha
                            Status = true, // varsha
                            Message = "Login successful.", // varsha
                            UserType = "Onboarding", // varsha
                            token = onboardingToken, // varsha
                            onboardingId = pendingCandidate.OnboardingId, // varsha
                            email = pendingCandidate.Email // varsha
                        }); // varsha
                    } // varsha

                    return Unauthorized(new
                    {
                        Status = false,
                        Message = "Employee not found."
                    });
                }

                // ====================================================
                // AUTO-SYNC ROLE (EMPLOYEE MASTER -> USER TABLE)
                // ====================================================
                if (employee.RoleId.HasValue && employee.RoleId.Value > 0 && user.RoleId != employee.RoleId.Value)
                {
                    var matchedRole = await _context.Roles
                        .FirstOrDefaultAsync(r => r.RoleId == employee.RoleId.Value);

                    if (matchedRole != null && matchedRole.IsActive)
                    {
                        user.RoleId = employee.RoleId.Value;
                        role = matchedRole;
                        await _context.SaveChangesAsync();
                    }
                }

                // ====================================================
                // EMPLOYEE STATUS CHECK
                // ====================================================

                if (!string.Equals(
     employee.Status?.Trim(),
     "Active",
     StringComparison.OrdinalIgnoreCase))
                {
                    return Unauthorized(new
                    {
                        Status = false,
                        Message =
                            "Your employee account is inactive. Please contact the HR administrator to activate your account."
                    });
                }

                var effectiveSub = await SubscriptionHelper.GetEffectiveSubscriptionAsync(
                    _context,
                    employee.AdminId,
                    employee.OrganizationId,
                    _masterDb);

                if (!effectiveSub.IsActive)
                {
                    return Unauthorized(new
                    {
                        Status = false,
                        Message = "Subscription expired or inactive."
                    });
                }


                // ====================================================
                // EMPLOYEE ID
                // ====================================================

                string employeeId =
                    employee.Employee_Id ?? string.Empty;

                int? adminId =
                    employee.AdminId;

                string employeeName =
                    string.IsNullOrWhiteSpace(employee.Name)
                        ? employee.Email
                        : employee.Name;

                // ====================================================
                // ACTIVITY LOG
                // ====================================================

                _context.ActivityLogs.Add(
                    new ActivityLog
                    {
                        OrganizationId = employee.OrganizationId,
                        Activity =
                            $"{employeeName} logged in",

                        CreatedAt =
                            DateTime.UtcNow
                    });

                await _context.SaveChangesAsync();

                // ====================================================
                // RESOLVE TENANT ORGANIZATION CODE
                // ====================================================

                string orgCode = _tenantProvider.GetCurrentOrganizationCode() ?? string.Empty;
                if (employee.OrganizationId.HasValue && employee.OrganizationId.Value > 0)
                {
                    var org = await _masterDb.Organizations.FirstOrDefaultAsync(o => o.Id == employee.OrganizationId.Value);
                    if (org != null && !string.IsNullOrWhiteSpace(org.OrganizationCode))
                    {
                        orgCode = org.OrganizationCode;
                    }
                }
                else
                {
                    var mu = await _masterDb.MasterUsers.FirstOrDefaultAsync(u => u.Email == user.Email);
                    if (mu != null && !string.IsNullOrWhiteSpace(mu.OrganizationCode))
                    {
                        orgCode = mu.OrganizationCode;
                    }
                }

                // ====================================================
                // GENERATE JWT
                // ====================================================

                var token =
                    _jwtHelper.GenerateToken(
                        user,
                        role.Name,
                        employeeId,
                        adminId,
                        employee.OrganizationId,
                        orgCode
                    );

            //  - Audit successful user login
            await _auditLogService.LogActionAsync(
            action: "Login",
    module: "Authentication",
    entityName: "Employee",
    entityId: employee.Employee_Id,
    description: $"Employee {employee.Email} logged in successfully.",
    statusCode: 200);


                // ====================================================
                // LOGIN SUCCESS
                // ====================================================

                return Ok(new
                {
                    Status = true,
                    Message = "Login successful.",
                    token = token,
                    email = user.Email,
                    userId = user.Id,
                    employeeId = employee.Employee_Id,
                    roleId = user.RoleId,
                    adminId = employee.AdminId,
                    roleName = role.Name,
                    organizationCode = orgCode,
                    tenantId = orgCode,
                    redirectUrl = $"/{orgCode}/dashboard"
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    Status = false,
                    Message = "An error occurred during login.",
                    Error = ex.Message
                });
            }
        }

        // ============================================================
        // FORGOT PASSWORD
        // ============================================================

        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword(
            [FromBody] ForgotPasswordDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (string.IsNullOrWhiteSpace(dto.Email))
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "Email is required."
                });
            }

            string email = dto.Email.Trim();

            await EnsureTenantContextByEmailAsync(email);

            var employee = await _context.Employees
                .FirstOrDefaultAsync(x =>
                    x.Email.ToLower() ==
                    email.ToLower());

            if (employee == null)
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "Employee not found."
                });
            }

            var user = await _context.Users
                .FirstOrDefaultAsync(x =>
                    x.Email.ToLower() ==
                    email.ToLower());

            if (user == null)
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "User account not found."
                });
            }

            var otp =
                Random.Shared.Next(100000, 999999)
                    .ToString();

            user.OtpCode = otp;

            user.OtpExpiry =
                DateTime.UtcNow.AddMinutes(10);

            user.IsOtpVerified = false;

            await _context.SaveChangesAsync();

            await _emailService.SendOtpAsync(
                user.Email,
                otp
            );

            return Ok(new
            {
                Status = true,
                Message = "OTP sent successfully."
            });
        }

        // ============================================================
        // VERIFY OTP
        // ============================================================

        [HttpPost("verify-otp")]
        public async Task<IActionResult> VerifyOtp(
            [FromBody] VerifyOtpDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (string.IsNullOrWhiteSpace(dto.Email) ||
                string.IsNullOrWhiteSpace(dto.Otp))
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "Email and OTP are required."
                });
            }

            string email = dto.Email.Trim();

            await EnsureTenantContextByEmailAsync(email);

            var user = await _context.Users
                .FirstOrDefaultAsync(x =>
                    x.Email.ToLower() ==
                    email.ToLower());

            if (user == null)
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "User not found."
                });
            }

            if (string.IsNullOrWhiteSpace(user.OtpCode))
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "OTP not found."
                });
            }

            if (!user.OtpExpiry.HasValue)
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "OTP expired."
                });
            }

            if (user.OtpExpiry.Value < DateTime.UtcNow)
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "OTP expired."
                });
            }

            if (user.OtpCode.Trim() != dto.Otp.Trim())
            {
                return BadRequest(new
                {
                    Status = false,
                    Message = "Invalid OTP."
                });
            }

            user.IsOtpVerified = true;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                Status = true,
                Message = "OTP verified successfully."
            });
        }

        // ============================================================
        // RESET PASSWORD
        // ============================================================
        // ================= RESET PASSWORD =================

        [HttpPost("reset-password")]

        public async Task<IActionResult> ResetPassword(ResetPasswordDto dto)

        {

            if (!ModelState.IsValid)

                return BadRequest(ModelState);

            // Find user who has verified OTP
            var user = await _context.Users

                .FirstOrDefaultAsync(x => x.IsOtpVerified == true);

            if (user == null)

                return BadRequest("OTP not verified or session expired");

            // Update password
            user.Password = BCrypt.Net.BCrypt.HashPassword(dto.Password);

            // Clear OTP fieldsuser.OtpCode = null;

            user.OtpExpiry = null;

            user.IsOtpVerified = false;

            await _context.SaveChangesAsync();

        //  - Audit successful password reset
        await _auditLogService.LogActionAsync(
        action: "PasswordReset",
                module: "Authentication",
                entityName: "User",
                entityId: user.Id.ToString(),
                description: $"Password reset completed successfully for user {user.Email}.",
                statusCode: 200);

            return Ok("Password reset successful");

        }

        // ============================================================
        // ============================================================
        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
        //  - Audit user logout
        await _auditLogService.LogActionAsync(
        action: "Logout",
                module: "Authentication",
                description: "User logged out successfully.",
                statusCode: 200);

            return Ok(new
            {
                Status = true,
                Message = "Logged out successfully."
            });
        }
    }
}
