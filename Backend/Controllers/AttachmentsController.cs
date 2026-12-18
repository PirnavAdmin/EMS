using EmployeeManagementSystem.Authorization;

using EmployeeManagementSystem.Data;

using EmployeeManagementSystem.Services;

using Microsoft.AspNetCore.Authorization;

using Microsoft.AspNetCore.Mvc;

using Microsoft.AspNetCore.StaticFiles;

using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers

{

    // Private attachments (leave/WFH and ticket attachments). Their storage folders are not served

    // as static files; this endpoint delivers a file only to:

    //   * an employee the record belongs to (leave/WFH applicant; ticket assignee, assigner,

    //     additional assignee or the uploader of that attachment), or

    //   * a user holding the module permission (Leave Management / All Tickets) for an employee

    //     of their own company. Anything else, or an unknown path, is 404.

    [ApiController]

    [Route("api/[controller]")]

    [Authorize]

    public class AttachmentsController : ControllerBase

    {

        private static readonly string[] AllowedFolders = { "/uploads/leave-attachments/", "/uploads/tickets/" };

        private readonly AppDbContext _context;

        private readonly IEmployeeAccessService _access;

        private readonly IWebHostEnvironment _env;

        public AttachmentsController(AppDbContext context, IEmployeeAccessService access, IWebHostEnvironment env)

        {

            _context = context;

            _access = access;

            _env = env;

        }

        private static string Normalize(string? path)

        {

            var p = (path ?? string.Empty).Trim().Replace('\\', '/');

            if (!p.StartsWith('/')) p = "/" + p;

            return p;

        }

        private IActionResult NotFoundResult() => NotFound(new { success = false, message = "Attachment not found." });

        [HttpGet]

        public async Task<IActionResult> Get([FromQuery] string path)

        {

            var normalized = Normalize(path);

            if (string.IsNullOrWhiteSpace(path) || normalized.Contains("..") ||

                !AllowedFolders.Any(f => normalized.StartsWith(f, StringComparison.OrdinalIgnoreCase)))

            {

                return NotFoundResult();

            }

            var bare = normalized.TrimStart('/');

            string module;

            List<string> owners;

            if (normalized.StartsWith("/uploads/leave-attachments/", StringComparison.OrdinalIgnoreCase))

            {

                module = AccessGuard.Leave;

                owners = await _context.EmployeeLeaves.AsNoTracking()

                    .Where(l => l.AttachmentPath == normalized || l.AttachmentPath == bare)

                    .Select(l => l.EmployeeId!).ToListAsync();

                owners.AddRange(await _context.WorkFromHomeRequests.AsNoTracking()

                    .Where(w => w.AttachmentPath == normalized || w.AttachmentPath == bare)

                    .Select(w => w.EmployeeId).ToListAsync());

            }

            else

            {

                module = "All Tickets";

                var attachment = await _context.TicketAttachments.AsNoTracking()

                    .Where(a => a.FilePath == normalized || a.FilePath == bare)

                    .Select(a => new { a.TicketId, a.EmployeeId })

                    .FirstOrDefaultAsync();

                if (attachment == null) return NotFoundResult();

                owners = new List<string> { attachment.EmployeeId };

                var ticket = await RecordOwnership.ResolveAsync(_context, "ticket", attachment.TicketId.ToString());

                if (ticket != null) owners.AddRange(ticket.EmployeeIds);

            }

            owners = owners.Where(o => !string.IsNullOrWhiteSpace(o)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            if (owners.Count == 0) return NotFoundResult();

            var self = AuthClaims.SelfId(User);

            if (self == null || !owners.Contains(self, StringComparer.OrdinalIgnoreCase))

            {

                var denied = await _access.CheckAsync(User, owners[0], module, PermissionAction.View, allowSelf: false);

                if (denied != null) return denied;

            }

            var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");

            var root = Path.GetFullPath(Path.Combine(webRoot, "uploads")).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            var full = Path.GetFullPath(Path.Combine(webRoot, bare.Replace('/', Path.DirectorySeparatorChar)));

            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full))

            {

                return NotFoundResult();

            }

            if (!new FileExtensionContentTypeProvider().TryGetContentType(full, out var contentType))

            {

                contentType = "application/octet-stream";

            }

            return PhysicalFile(full, contentType, Path.GetFileName(full));

        }

    }

}

