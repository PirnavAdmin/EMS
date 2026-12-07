using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers; // varsha - Tenant and onboarding access helpers
using EmployeeManagementSystem.Interfaces; // varsha - Email, audit, and tenant services
using EmployeeManagementSystem.Models; // varsha - OnboardingCandidate entity
using EmployeeManagementSystem.Models.Master; // varsha - MasterUser tenant mapping
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Net; // varsha - HTML encoding for email template values
using System.Security.Claims; // varsha - Claims lookup

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class OnboardingController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext _masterDb; // varsha - Master DB context for tenant email mapping
        private readonly ITenantProvider _tenantProvider; // varsha - Current tenant resolver
        private readonly IEmailService _emailService; // varsha - Optional onboarding email notification
        private readonly IAuditLogService _auditLogService; // varsha - Audit logging for onboarding lifecycle
        private readonly IConfiguration? _configuration; // varsha - Optional configuration for environment registration URL

        public OnboardingController(
            AppDbContext context,
            MasterDbContext masterDb, // varsha
            ITenantProvider tenantProvider, // varsha
            IEmailService emailService, // varsha
            IAuditLogService auditLogService, // varsha
            IConfiguration? configuration = null) // varsha
        {
            _context = context;
            _masterDb = masterDb; // varsha
            _tenantProvider = tenantProvider; // varsha
            _emailService = emailService; // varsha
            _auditLogService = auditLogService; // varsha
            _configuration = configuration; // varsha
        }

        private string? GetOnboardingId()
        {
            return User.FindFirst("OnboardingId")?.Value;
        }

        private async Task<string> GenerateOnboardingIdAsync() // varsha - Generate sequential OBxxx identifier safely
        { // varsha
            var existingIds = await _context.OnboardingCandidates // varsha
                .AsNoTracking() // varsha
                .Select(x => x.OnboardingId) // varsha
                .ToListAsync(); // varsha

            int maxNumber = 0; // varsha
            foreach (var id in existingIds) // varsha
            { // varsha
                if (!string.IsNullOrWhiteSpace(id) && // varsha
                    id.StartsWith("OB", StringComparison.OrdinalIgnoreCase) && // varsha
                    int.TryParse(id.Substring(2), out int parsed) && // varsha
                    parsed > maxNumber) // varsha
                { // varsha
                    maxNumber = parsed; // varsha
                } // varsha
            } // varsha

            return $"OB{(maxNumber + 1):D3}"; // varsha
        } // varsha

        // varsha - Step 1: Company Admin/HR creates employee email through onboarding before employee registers
        [HttpPost("create-candidate")] // varsha
        public async Task<IActionResult> CreateCandidate([FromBody] CreateOnboardingCandidateDto dto) // varsha
        { // varsha
            if (string.Equals(User.FindFirst("UserType")?.Value, "Onboarding", StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return Forbid(); // varsha
            } // varsha

            if (dto == null || string.IsNullOrWhiteSpace(dto.Email)) // varsha
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = "A valid company-created email address is required." // varsha
                }); // varsha
            } // varsha

            if (!ModelState.IsValid) // varsha - Surface exact validation error when ModelState fails
            { // varsha
                var firstError = ModelState.Values // varsha
                    .SelectMany(v => v.Errors) // varsha
                    .Select(e => e.ErrorMessage) // varsha
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) // varsha
                    ?? "A valid company-created email address is required."; // varsha

                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = firstError // varsha
                }); // varsha
            } // varsha

            if (!string.IsNullOrWhiteSpace(dto.Password) && dto.Password.Trim().Length < 6) // varsha - Allow empty password (auto-generated), validate >= 6 when supplied
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = "Temporary password must be at least 6 characters, or leave it empty to auto-generate." // varsha
                }); // varsha
            } // varsha

            string email = dto.Email.Trim(); // varsha
            string normalizedEmail = email.ToLowerInvariant(); // varsha

            var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, User); // varsha
            bool isAdminOrSuperAdmin = await CurrentUserHelper.IsAdminUserAsync(_context, User) || User.IsInRole("SuperAdmin"); // varsha
            if (!isAdminOrSuperAdmin && !orgId.HasValue && (adminIds == null || !adminIds.Any())) // varsha
            { // varsha
                return Forbid(); // varsha
            } // varsha

            if (await _context.OnboardingCandidates.AnyAsync(x => x.Email.ToLower() == normalizedEmail)) // varsha
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = "An onboarding record already exists for this email address." // varsha
                }); // varsha
            } // varsha

            if (await _context.Users.AnyAsync(x => x.Email.ToLower() == normalizedEmail)) // varsha
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = "This email address is already registered." // varsha
                }); // varsha
            } // varsha

            if (await _context.Employees.AnyAsync(x => x.Email != null && x.Email.ToLower() == normalizedEmail)) // varsha
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = "An employee record already exists for this email address." // varsha
                }); // varsha
            } // varsha

            string? generatedTempPassword = null; // varsha
            string rawPassword; // varsha
            if (string.IsNullOrWhiteSpace(dto.Password)) // varsha
            { // varsha
                generatedTempPassword = $"Onb@{Guid.NewGuid():N}".Substring(0, 12); // varsha
                rawPassword = generatedTempPassword; // varsha
            } // varsha
            else // varsha
            { // varsha
                rawPassword = dto.Password.Trim(); // varsha
            } // varsha

            var candidate = new OnboardingCandidate // varsha
            { // varsha
                OnboardingId = await GenerateOnboardingIdAsync(), // varsha
                OrganizationId = orgId, // varsha
                FullName = dto.FullName?.Trim() ?? string.Empty, // varsha
                Email = email, // varsha
                Password = BCrypt.Net.BCrypt.HashPassword(rawPassword), // varsha
                Status = "Pending", // varsha
                CreatedOn = DateTime.UtcNow // varsha
            }; // varsha

            _context.OnboardingCandidates.Add(candidate); // varsha
            await _context.SaveChangesAsync(); // varsha

            string? orgCode = User.FindFirst("OrganizationCode")?.Value ?? _tenantProvider.GetCurrentOrganizationCode(); // varsha
            if (string.IsNullOrWhiteSpace(orgCode) && orgId.HasValue && orgId.Value > 0) // varsha
            { // varsha
                var org = await _masterDb.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orgId.Value && !o.IsDeleted); // varsha
                orgCode = org?.OrganizationCode; // varsha
            } // varsha

            if (!string.IsNullOrWhiteSpace(orgCode) && !string.Equals(orgCode, "master", StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                try // varsha - MasterUsers sync is best-effort when master_users table is unavailable
                { // varsha
                    var existingMasterUser = await _masterDb.MasterUsers.FirstOrDefaultAsync(m => m.Email.ToLower() == normalizedEmail); // varsha
                    if (existingMasterUser == null) // varsha
                    { // varsha
                        _masterDb.MasterUsers.Add(new MasterUser // varsha
                        { // varsha
                            Email = normalizedEmail, // varsha
                            OrganizationCode = orgCode.Trim(), // varsha
                            Role = "Onboarding", // varsha
                            IsActive = true // varsha
                        }); // varsha
                        await _masterDb.SaveChangesAsync(); // varsha
                    } // varsha
                } // varsha
                catch (Exception ex) // varsha
                { // varsha
                    Console.WriteLine($"[OnboardingController] MasterUsers sync skipped: {ex.Message}"); // varsha
                } // varsha
            } // varsha

            if (dto.SendEmail) // varsha
            { // varsha
                try // varsha
                { // varsha
                    string configuredBaseUrl = _configuration?["AppSettings:FrontendUrl"] // varsha - Resolve environment frontend URL with production fallback
                        ?? _configuration?["FrontendUrl"] // varsha
                        ?? _configuration?["AppUrl"] // varsha
                        ?? _configuration?["ClientUrl"] // varsha
                        ?? "https://peoplehrsync.com"; // varsha
                    string registrationUrl = $"{configuredBaseUrl.Trim().TrimEnd('/')}/register"; // varsha
                    string employeeName = string.IsNullOrWhiteSpace(candidate.FullName) ? "Employee" : candidate.FullName; // varsha
                    string safeName = WebUtility.HtmlEncode(employeeName); // varsha
                    string safeEmail = WebUtility.HtmlEncode(candidate.Email); // varsha
                    string safeOnboardingId = WebUtility.HtmlEncode(candidate.OnboardingId); // varsha
                    string safeRegistrationUrl = WebUtility.HtmlEncode(registrationUrl); // varsha

                    string emailBody = $@"
<div style='font-family: Segoe UI, Arial, sans-serif; color: #1f2937; line-height: 1.6; max-width: 600px;'>
    <p>Hello {safeName},</p>
    <p>Your company email <strong>{safeEmail}</strong> has been created successfully (Onboarding ID: <strong>{safeOnboardingId}</strong>).</p>
    <p>Please use this email address to complete your employee account registration.</p>
    <p>Click the link below to access the Employee Registration page:</p>
    <p style='margin: 20px 0;'>
        <a href='{safeRegistrationUrl}' style='display: inline-block; padding: 12px 24px; background-color: #1f2937; color: #ffffff; text-decoration: none; border-radius: 5px; font-weight: 600;'>Register Your Account</a>
    </p>
    <p>Or copy and open this link: <a href='{safeRegistrationUrl}'>{safeRegistrationUrl}</a></p>
    <p>After successfully completing your registration, log in using your registered email address and password. Once logged in, complete your remaining personal and professional details on the Add Details page.</p>
    <p>Thank you.</p>
</div>"; // varsha

                    await _emailService.SendEmailAsync( // varsha
                        candidate.Email, // varsha
                        "Complete Your Employee Registration", // varsha
                        emailBody); // varsha
                } // varsha
                catch (Exception ex) // varsha
                { // varsha
                    Console.WriteLine($"[OnboardingController] Onboarding notification email failed: {ex.Message}"); // varsha
                } // varsha
            } // varsha

            await _auditLogService.LogCreateAsync( // varsha
                module: "Onboarding", // varsha
                entityName: "OnboardingCandidate", // varsha
                entityId: candidate.OnboardingId, // varsha
                description: $"Created onboarding candidate {candidate.OnboardingId} for {candidate.Email}.", // varsha
                newValues: new { candidate.OnboardingId, candidate.Email, candidate.FullName, candidate.Status, candidate.OrganizationId }, // varsha
                user: User); // varsha

            return Ok(new // varsha
            { // varsha
                Status = true, // varsha
                Message = "Onboarding record created successfully with company email.", // varsha
                OnboardingId = candidate.OnboardingId, // varsha
                Email = candidate.Email, // varsha
                FullName = candidate.FullName, // varsha
                OnboardingStatus = candidate.Status, // varsha
                TemporaryPassword = generatedTempPassword // varsha
            }); // varsha
        } // varsha

        // varsha - Step 2: Mark onboarding as completed after required onboarding information is submitted
        [HttpPost("complete")] // varsha
        public async Task<IActionResult> CompleteOnboarding([FromBody] CompleteOnboardingDto? dto = null) // varsha
        { // varsha
            var tokenOnboardingId = GetOnboardingId(); // varsha
            var targetOnboardingId = !string.IsNullOrWhiteSpace(tokenOnboardingId) // varsha
                ? tokenOnboardingId.Trim() // varsha
                : dto?.OnboardingId?.Trim(); // varsha

            if (string.IsNullOrWhiteSpace(targetOnboardingId)) // varsha
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = "Onboarding Id is required." // varsha
                }); // varsha
            } // varsha

            var canAccess = await CurrentUserHelper.CanAccessOnboardingCandidateAsync(_context, User, targetOnboardingId); // varsha
            if (!canAccess) // varsha
            { // varsha
                return Forbid(); // varsha
            } // varsha

            var candidate = await _context.OnboardingCandidates // varsha
                .FirstOrDefaultAsync(x => x.OnboardingId == targetOnboardingId); // varsha

            if (candidate == null) // varsha
            { // varsha
                return NotFound(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = "Onboarding candidate not found." // varsha
                }); // varsha
            } // varsha

            if (string.Equals(candidate.Status, "Approved", StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return Ok(new // varsha
                { // varsha
                    Status = true, // varsha
                    Message = "Onboarding is already approved and completed.", // varsha
                    OnboardingId = candidate.OnboardingId, // varsha
                    Email = candidate.Email, // varsha
                    OnboardingStatus = candidate.Status // varsha
                }); // varsha
            } // varsha

            var personalInfo = await _context.OnboardingPersonalInfos // varsha
                .AsNoTracking() // varsha
                .FirstOrDefaultAsync(x => x.OnboardingId == candidate.OnboardingId); // varsha

            if (personalInfo == null) // varsha
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = "Please submit your Personal Information before completing onboarding." // varsha
                }); // varsha
            } // varsha

            if (!string.IsNullOrWhiteSpace(personalInfo.Email) && // varsha
                !string.Equals(personalInfo.Email.Trim(), candidate.Email.Trim(), StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return BadRequest(new // varsha
                { // varsha
                    Status = false, // varsha
                    Message = "Personal Information email must match your company-created onboarding email." // varsha
                }); // varsha
            } // varsha

            var oldStatus = candidate.Status; // varsha
            candidate.Status = "Completed"; // varsha
            await _context.SaveChangesAsync(); // varsha

            await _auditLogService.LogUpdateAsync( // varsha
                module: "Onboarding", // varsha
                entityName: "OnboardingCandidate", // varsha
                entityId: candidate.OnboardingId, // varsha
                description: $"Onboarding completed for {candidate.Email}.", // varsha
                oldValues: new { Status = oldStatus }, // varsha
                newValues: new { Status = candidate.Status }, // varsha
                user: User); // varsha

            return Ok(new // varsha
            { // varsha
                Status = true, // varsha
                Message = "Onboarding completed successfully. You may now proceed with employee registration.", // varsha
                OnboardingId = candidate.OnboardingId, // varsha
                Email = candidate.Email, // varsha
                OnboardingStatus = candidate.Status // varsha
            }); // varsha
        } // varsha

        // varsha - Admin/HR endpoint to approve/complete an onboarding record directly
        [HttpPost("approve/{onboardingId}")] // varsha
        public async Task<IActionResult> ApproveOnboarding(string onboardingId) // varsha
        { // varsha
            if (string.Equals(User.FindFirst("UserType")?.Value, "Onboarding", StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return Forbid(); // varsha
            } // varsha

            if (string.IsNullOrWhiteSpace(onboardingId)) // varsha
            { // varsha
                return BadRequest(new { Status = false, Message = "Onboarding Id is required." }); // varsha
            } // varsha

            var canAccess = await CurrentUserHelper.CanAccessOnboardingCandidateAsync(_context, User, onboardingId.Trim()); // varsha
            if (!canAccess) // varsha
            { // varsha
                return Forbid(); // varsha
            } // varsha

            var candidate = await _context.OnboardingCandidates // varsha
                .FirstOrDefaultAsync(x => x.OnboardingId == onboardingId.Trim()); // varsha

            if (candidate == null) // varsha
            { // varsha
                return NotFound(new { Status = false, Message = "Onboarding candidate not found." }); // varsha
            } // varsha

            var oldStatus = candidate.Status; // varsha
            candidate.Status = "Approved"; // varsha
            await _context.SaveChangesAsync(); // varsha

            await _auditLogService.LogUpdateAsync( // varsha
                module: "Onboarding", // varsha
                entityName: "OnboardingCandidate", // varsha
                entityId: candidate.OnboardingId, // varsha
                description: $"Onboarding approved for {candidate.Email}.", // varsha
                oldValues: new { Status = oldStatus }, // varsha
                newValues: new { Status = candidate.Status }, // varsha
                user: User); // varsha

            return Ok(new // varsha
            { // varsha
                Status = true, // varsha
                Message = "Onboarding approved successfully.", // varsha
                OnboardingId = candidate.OnboardingId, // varsha
                Email = candidate.Email, // varsha
                OnboardingStatus = candidate.Status // varsha
            }); // varsha
        } // varsha

        // varsha - Admin/HR list of company onboarding candidates and registration status
        [HttpGet("candidates")] // varsha
        public async Task<IActionResult> GetCandidates() // varsha
        { // varsha
            if (string.Equals(User.FindFirst("UserType")?.Value, "Onboarding", StringComparison.OrdinalIgnoreCase)) // varsha
            { // varsha
                return Forbid(); // varsha
            } // varsha

            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, User); // varsha
            var query = _context.OnboardingCandidates.AsNoTracking(); // varsha
            if (orgId.HasValue && orgId.Value > 0 && !User.IsInRole("SuperAdmin")) // varsha
            { // varsha
                query = query.Where(x => x.OrganizationId == orgId.Value); // varsha
            } // varsha

            var candidates = await query // varsha
                .OrderByDescending(x => x.Id) // varsha
                .ToListAsync(); // varsha

            var registeredEmails = (await _context.Users // varsha
                .AsNoTracking() // varsha
                .Select(u => u.Email.ToLower()) // varsha
                .ToListAsync()) // varsha
                .ToHashSet(); // varsha

            var personalInfoIds = (await _context.OnboardingPersonalInfos // varsha
                .AsNoTracking() // varsha
                .Select(p => p.OnboardingId) // varsha
                .ToListAsync()) // varsha
                .ToHashSet(); // varsha

            var result = candidates.Select(c => new // varsha
            { // varsha
                c.OnboardingId, // varsha
                c.FullName, // varsha
                c.Email, // varsha
                c.Status, // varsha
                c.OrganizationId, // varsha
                c.CreatedOn, // varsha
                HasPersonalInfo = personalInfoIds.Contains(c.OnboardingId), // varsha
                IsRegistered = !string.IsNullOrWhiteSpace(c.Email) && registeredEmails.Contains(c.Email.Trim().ToLower()) // varsha
            }); // varsha

            return Ok(result); // varsha
        } // varsha

        //[HttpPost("add-details")]
        [HttpPost("add-details")]
        public async Task<IActionResult> AddDetails([FromBody] EmployeeFullDetailDTO dto)
        {
            var onboardingId = User.FindFirst("OnboardingId")?.Value;

            if (string.IsNullOrEmpty(onboardingId))
            {
                return Unauthorized("Only onboarding candidates can access this API.");
            }

            var candidate = await _context.OnboardingCandidates
                .FirstOrDefaultAsync(x => x.OnboardingId == onboardingId);

            if (candidate == null)
                return NotFound("Candidate not found.");

            // Save details here

            return Ok("Details saved successfully.");
        }
    }
}

