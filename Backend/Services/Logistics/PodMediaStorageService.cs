using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class PodMediaStorageService : IPodMediaStorage
    {
        public const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB

        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

        private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "image/jpeg", "image/png", "image/webp"
        };

        private readonly string _rootDir;

        public PodMediaStorageService(IWebHostEnvironment environment)
        {
            _rootDir = Path.Combine(environment.ContentRootPath, "App_Data", "logistics-pod");
        }

        public async Task<(string StorageKey, string Sha256Hash, long FileSizeBytes, string ContentType)> SaveMediaAsync(
            int organizationId,
            int podId,
            IFormFile file,
            CancellationToken cancellationToken = default)
        {
            if (file == null || file.Length <= 0)
                throw new ArgumentException("Media file is empty.");

            if (file.Length > MaxFileSizeBytes)
                throw new ArgumentException($"Media file exceeds maximum allowed size of {MaxFileSizeBytes / (1024 * 1024)} MB.");

            var ext = Path.GetExtension(file.FileName);
            if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
                throw new ArgumentException("Unsupported media file extension. Allowed: .jpg, .jpeg, .png, .webp.");

            var contentType = (file.ContentType ?? string.Empty).Trim();
            if (!AllowedContentTypes.Contains(contentType))
                throw new ArgumentException("Unsupported media content type. Allowed: image/jpeg, image/png, image/webp.");

            var relKey = Path.Combine(organizationId.ToString(), podId.ToString(), $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}");
            var fullPath = Path.GetFullPath(Path.Combine(_rootDir, relKey));
            if (!fullPath.StartsWith(Path.GetFullPath(_rootDir), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Invalid storage path.");

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

            string sha256Hex;
            await using (var target = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await using (var source = file.OpenReadStream())
            using (var sha = SHA256.Create())
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    sha.TransformBlock(buffer, 0, read, null, 0);
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                sha256Hex = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
            }

            return (relKey.Replace('\\', '/'), sha256Hex, file.Length, contentType);
        }

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(storageKey))
                return Task.FromResult<Stream?>(null);

            var normalized = storageKey.Replace('/', Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(_rootDir, normalized));
            if (!fullPath.StartsWith(Path.GetFullPath(_rootDir), StringComparison.OrdinalIgnoreCase))
                return Task.FromResult<Stream?>(null);

            if (!File.Exists(fullPath))
                return Task.FromResult<Stream?>(null);

            Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Task.FromResult<Stream?>(stream);
        }

        public Task DeleteIfExistsAsync(string storageKey, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(storageKey))
                return Task.CompletedTask;

            var normalized = storageKey.Replace('/', Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(_rootDir, normalized));
            if (fullPath.StartsWith(Path.GetFullPath(_rootDir), StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
            return Task.CompletedTask;
        }
    }
}
