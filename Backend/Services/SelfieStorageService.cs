
using Amazon.S3;
using Amazon.S3.Model;
using EmployeeManagementSystem.Interfaces;
using Microsoft.AspNetCore.Http;
using SkiaSharp;

namespace EmployeeManagementSystem.Services
{
    public class SelfieStorageService : ISelfieStorageService
    {
        private readonly IAmazonS3 _s3Client;
        private readonly IConfiguration _configuration;

        public SelfieStorageService(
            IAmazonS3 s3Client,
            IConfiguration configuration)
        {
            _s3Client = s3Client;
            _configuration = configuration;
        }


        public async Task<string> UploadAsync(
            IFormFile file,
            int? organizationId,
            string employeeId,
            string imageType)
        {
            if (file == null || file.Length == 0)
                throw new ArgumentException("Selfie file is required.");

            const long maxFileSize = 5 * 1024 * 1024;

            if (file.Length > maxFileSize)
                throw new ArgumentException("Selfie size cannot exceed 5 MB.");

            var bucketName = _configuration["AWS:S3:BucketName"];

            if (string.IsNullOrWhiteSpace(bucketName))
                throw new InvalidOperationException(
                    "AWS S3 bucket name is not configured.");

            string safeEmployeeId = string.Concat(
                employeeId.Where(char.IsLetterOrDigit));

            string safeImageType = imageType?.ToLowerInvariant() switch
            {
                "checkinimage" => "checkinimage",
                "checkoutimage" => "checkoutimage",
                _ => throw new ArgumentException("Invalid selfie image type.")
            };

            // Decode and validate the actual image.
            using var inputStream = file.OpenReadStream();
            using var originalBitmap = SKBitmap.Decode(inputStream);

            if (originalBitmap == null)
                throw new ArgumentException("Invalid selfie image.");

            // Reject unreasonable image dimensions.
            if (originalBitmap.Width <= 0 ||
                originalBitmap.Height <= 0 ||
                (long)originalBitmap.Width * originalBitmap.Height > 40000000)
            {
                throw new ArgumentException("Invalid selfie image dimensions.");
            }

            // Keep the aspect ratio and limit the longest side to 1280 pixels.
            const int maxDimension = 1280;

            double scale = Math.Min(
                1.0,
                (double)maxDimension /
                Math.Max(originalBitmap.Width, originalBitmap.Height));

            int targetWidth = Math.Max(
                1, (int)Math.Round(originalBitmap.Width * scale));

            int targetHeight = Math.Max(
                1, (int)Math.Round(originalBitmap.Height * scale));

            using var resizedBitmap = originalBitmap.Resize(
                new SKImageInfo(targetWidth, targetHeight),
                SKFilterQuality.Low);

            if (resizedBitmap == null)
                throw new InvalidOperationException("Selfie resizing failed.");

            // Convert to JPEG with a white background.
            using var finalBitmap = new SKBitmap(
                new SKImageInfo(
                    targetWidth,
                    targetHeight,
                    SKColorType.Rgba8888,
                    SKAlphaType.Premul));

            using (var canvas = new SKCanvas(finalBitmap))
            {
                canvas.Clear(SKColors.White);
                canvas.DrawBitmap(resizedBitmap, 0, 0);
                canvas.Flush();
            }

            // Compress the selfie.
            using var image = SKImage.FromBitmap(finalBitmap);
            using var compressedData = image.Encode(
                SKEncodedImageFormat.Jpeg,
                75);

            if (compressedData == null)
                throw new InvalidOperationException("Selfie compression failed.");

            using var compressedStream = new MemoryStream();

            compressedData.SaveTo(compressedStream);
            compressedStream.Position = 0;

            string storageKey =
                $"{DateTime.UtcNow:yyyy-MM-dd}/" +
                $"{safeEmployeeId}/" +
                $"{safeImageType}-{Guid.NewGuid():N}.jpg";

            var request = new PutObjectRequest
            {
                BucketName = bucketName,
                Key = storageKey,
                InputStream = compressedStream,
                ContentType = "image/jpeg",
                ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256,
                AutoCloseStream = false
            };

            await _s3Client.PutObjectAsync(request);

            return storageKey;
        }

        public async Task<string> CopyVerifiedSelfieAsync(
            string sourceStorageKey,
            int? organizationId,
            string employeeId,
            string imageType,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sourceStorageKey))
                throw new ArgumentException("Source storage key is required.", nameof(sourceStorageKey));

            var bucketName = _configuration["AWS:S3:BucketName"];
            if (string.IsNullOrWhiteSpace(bucketName))
                throw new InvalidOperationException("AWS S3 bucket name is not configured.");

            string safeEmployeeId = string.Concat(
                employeeId.Where(char.IsLetterOrDigit));

            string safeImageType = imageType?.ToLowerInvariant() switch
            {
                "checkinimage" => "checkinimage",
                "checkoutimage" => "checkoutimage",
                _ => throw new ArgumentException("Invalid selfie image type.", nameof(imageType))
            };

            string destinationKey =
                $"{DateTime.UtcNow:yyyy-MM-dd}/" +
                $"{safeEmployeeId}/" +
                $"{safeImageType}-{Guid.NewGuid():N}.jpg";

            var copyRequest = new CopyObjectRequest
            {
                SourceBucket = bucketName,
                SourceKey = sourceStorageKey,
                DestinationBucket = bucketName,
                DestinationKey = destinationKey,
                ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256
            };

            await _s3Client.CopyObjectAsync(copyRequest, cancellationToken);
            return destinationKey;
        }
        public string? GetPresignedUrl(string? storageKey)
        {
            if (string.IsNullOrWhiteSpace(storageKey))
                return null;

            var bucketName = _configuration["AWS:S3:BucketName"];

            if (string.IsNullOrWhiteSpace(bucketName))
                throw new InvalidOperationException(
                    "AWS S3 bucket name is not configured.");

            var request = new GetPreSignedUrlRequest
            {
                BucketName = bucketName,
                Key = storageKey,
                Verb = HttpVerb.GET,
                Expires = DateTime.UtcNow.AddMinutes(10)
            };

            return _s3Client.GetPreSignedURL(request);
        }

        public async Task DeleteAsync(string storageKey)
        {
            if (string.IsNullOrWhiteSpace(storageKey))
                return;

            var bucketName = _configuration["AWS:S3:BucketName"];

            if (string.IsNullOrWhiteSpace(bucketName))
                throw new InvalidOperationException(
                    "AWS S3 bucket name is not configured.");

            await _s3Client.DeleteObjectAsync(new DeleteObjectRequest
            {
                BucketName = bucketName,
                Key = storageKey
            });
        }
    }
}
