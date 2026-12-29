using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Amazon.Rekognition;
using Amazon.Rekognition.Model;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.Runtime;
using EmployeeManagementSystem.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EmployeeManagementSystem.Services
{
    public class FaceMatchingService : IFaceMatchingService
    {
        private readonly IAmazonRekognition _rekognitionClient;
        private readonly IAmazonS3 _s3Client;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _memoryCache;
        private readonly ILogger<FaceMatchingService> _logger;

        public FaceMatchingService(
            IAmazonRekognition rekognitionClient,
            IAmazonS3 s3Client,
            IConfiguration configuration,
            IMemoryCache memoryCache,
            ILogger<FaceMatchingService> logger)
        {
            _rekognitionClient = rekognitionClient;
            _s3Client = s3Client;
            _configuration = configuration;
            _memoryCache = memoryCache;
            _logger = logger;
        }

        private decimal GetConfiguredThreshold()
        {
            var raw = _configuration["FaceVerification:MatchThreshold"];
            if (decimal.TryParse(raw, out var configured) && configured is >= 50m and <= 99.9m)
            {
                return configured;
            }

            return 90m;
        }

        private float GetFloatConfig(string key, float defaultValue, float minValue, float maxValue)
        {
            var raw = _configuration[key];
            if (float.TryParse(raw, out var configured) && configured >= minValue && configured <= maxValue)
            {
                return configured;
            }

            return defaultValue;
        }

        private static float GetBoundingBoxArea(BoundingBox? box)
        {
            if (box == null)
            {
                return 0f;
            }

            var width = Math.Max(0f, box.Width ?? 0f);
            var height = Math.Max(0f, box.Height ?? 0f);
            return width * height;
        }

        private string GetBucketName()
        {
            var bucket = _configuration["AWS:S3:BucketName"];
            if (string.IsNullOrWhiteSpace(bucket))
            {
                throw new InvalidOperationException("AWS S3 bucket name is not configured.");
            }
            return bucket;
        }

        public async Task<FaceQualityValidationResult> ValidateSingleFaceImageAsync(
            byte[] imageBytes,
            CancellationToken cancellationToken = default)
        {
            if (imageBytes == null || imageBytes.Length == 0)
            {
                return new FaceQualityValidationResult
                {
                    IsValid = false,
                    FaceCount = 0,
                    FailureReason = "EMPTY_IMAGE",
                    UserMessage = "No face image was captured. Please try again."
                };
            }

            try
            {
                using var stream = new MemoryStream(imageBytes);
                var detectResponse = await _rekognitionClient.DetectFacesAsync(
                    new DetectFacesRequest
                    {
                        Image = new Image { Bytes = stream },
                        Attributes = new System.Collections.Generic.List<string> { "DEFAULT" }
                    },
                    cancellationToken);

                var rawFaces = detectResponse.FaceDetails ?? new System.Collections.Generic.List<FaceDetail>();
                if (rawFaces.Count == 0)
                {
                    return new FaceQualityValidationResult
                    {
                        IsValid = false,
                        FaceCount = 0,
                        FailureReason = "NO_FACE_DETECTED",
                        UserMessage = "No face was detected in the captured image. Ensure good lighting and look directly at the camera."
                    };
                }

                var primaryMinConfidence = GetFloatConfig("FaceVerification:PrimaryFaceMinConfidence", 75f, 50f, 99.9f);
                var secondaryMinConfidence = GetFloatConfig("FaceVerification:SecondaryFaceMinConfidence", 90f, 50f, 99.9f);
                var secondaryMinAreaRatio = GetFloatConfig("FaceVerification:SecondaryFaceMinAreaRatio", 0.40f, 0.10f, 0.95f);
                var secondaryMinFrameArea = GetFloatConfig("FaceVerification:SecondaryFaceMinFrameArea", 0.03f, 0.005f, 0.50f);

                var confidentFaces = rawFaces
                    .Where(f => (f.Confidence ?? 0f) >= primaryMinConfidence)
                    .OrderByDescending(f => GetBoundingBoxArea(f.BoundingBox))
                    .ThenByDescending(f => f.Confidence ?? 0f)
                    .ToList();

                if (confidentFaces.Count == 0)
                {
                    return new FaceQualityValidationResult
                    {
                        IsValid = false,
                        FaceCount = 0,
                        FailureReason = "NO_FACE_DETECTED",
                        UserMessage = "No clear face was detected in the captured image. Ensure good lighting and look directly at the camera."
                    };
                }

                var primaryFace = confidentFaces[0];
                var primaryArea = GetBoundingBoxArea(primaryFace.BoundingBox);

                var competingFaces = confidentFaces
                    .Skip(1)
                    .Where(f =>
                    {
                        var area = GetBoundingBoxArea(f.BoundingBox);
                        var confidence = f.Confidence ?? 0f;
                        return confidence >= secondaryMinConfidence &&
                               area >= secondaryMinFrameArea &&
                               primaryArea > 0f &&
                               area >= primaryArea * secondaryMinAreaRatio;
                    })
                    .ToList();

                if (competingFaces.Count > 0)
                {
                    _logger.LogWarning(
                        "Multiple foreground faces detected by Rekognition. PrimaryArea={PrimaryArea:F4}, CompetingCount={CompetingCount}, RawCount={RawCount}",
                        primaryArea,
                        competingFaces.Count,
                        rawFaces.Count);

                    return new FaceQualityValidationResult
                    {
                        IsValid = false,
                        FaceCount = 1 + competingFaces.Count,
                        FailureReason = "MULTIPLE_FACES_DETECTED",
                        UserMessage = "Multiple faces were detected. Only one person should be visible in the camera."
                    };
                }

                if (rawFaces.Count > 1)
                {
                    _logger.LogInformation(
                        "Ignored {IgnoredCount} minor/background face detection(s) in Rekognition DetectFaces (PrimaryArea={PrimaryArea:F4}, PrimaryConfidence={PrimaryConfidence:F2}).",
                        rawFaces.Count - 1,
                        primaryArea,
                        primaryFace.Confidence ?? 0f);
                }

                var brightness = primaryFace.Quality?.Brightness ?? 50f;
                var sharpness = primaryFace.Quality?.Sharpness ?? 50f;

                if (brightness < 15f)
                {
                    return new FaceQualityValidationResult
                    {
                        IsValid = false,
                        FaceCount = 1,
                        FailureReason = "POOR_LIGHTING",
                        UserMessage = "Image lighting is too low for face registration. Move to a brighter area and retry."
                    };
                }

                if (sharpness < 15f)
                {
                    return new FaceQualityValidationResult
                    {
                        IsValid = false,
                        FaceCount = 1,
                        FailureReason = "LOW_IMAGE_QUALITY",
                        UserMessage = "Captured face image is too blurry. Hold the camera steady and retry."
                    };
                }

                return new FaceQualityValidationResult
                {
                    IsValid = true,
                    FaceCount = 1,
                    UserMessage = "Face quality validated."
                };
            }
            catch (InvalidParameterException ex)
            {
                _logger.LogWarning(ex, "Rekognition DetectFaces invalid parameter.");
                return new FaceQualityValidationResult
                {
                    IsValid = false,
                    FaceCount = 0,
                    FailureReason = "INVALID_IMAGE_FOR_DETECTION",
                    UserMessage = "Unable to detect a clear face in the image. Please retry."
                };
            }
            catch (AmazonRekognitionException ex)
            {
                _logger.LogError(ex, "Rekognition DetectFaces failed with AWS error.");
                throw;
            }
            catch (AmazonClientException ex)
            {
                _logger.LogError(ex, "Rekognition DetectFaces failed due to AWS client/credential error.");
                throw;
            }
        }

        public void EvictRegisteredProfileCache(string? registeredFaceKey)
        {
            if (!string.IsNullOrWhiteSpace(registeredFaceKey))
            {
                _memoryCache.Remove(GetProfileCacheKey(registeredFaceKey));
            }
        }

        private static string GetProfileCacheKey(string registeredFaceKey) =>
            $"face_profile_bytes:{registeredFaceKey}";

        private async Task<byte[]> GetOrDownloadRegisteredFaceBytesAsync(
            string bucketName,
            string registeredFaceKey,
            CancellationToken cancellationToken)
        {
            var cacheKey = GetProfileCacheKey(registeredFaceKey);
            if (_memoryCache.TryGetValue(cacheKey, out byte[]? cached) && cached != null && cached.Length > 0)
            {
                return cached;
            }

            var downloaded = await DownloadS3BytesAsync(bucketName, registeredFaceKey, cancellationToken);
            if (downloaded.Length > 0)
            {
                _memoryCache.Set(
                    cacheKey,
                    downloaded,
                    new MemoryCacheEntryOptions
                    {
                        SlidingExpiration = TimeSpan.FromMinutes(10),
                        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30)
                    });
            }

            return downloaded;
        }

        public async Task<FaceMatchResult> CompareS3FacesAsync(
            string registeredFaceKey,
            string livenessReferenceKey,
            CancellationToken cancellationToken = default)
        {
            var threshold = GetConfiguredThreshold();

            if (string.IsNullOrWhiteSpace(registeredFaceKey) || string.IsNullOrWhiteSpace(livenessReferenceKey))
            {
                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "MISSING_BIOMETRIC_REFERENCE",
                    UserMessage = "Face reference images are unavailable for verification."
                };
            }

            try
            {
                var swDownload = Stopwatch.StartNew();
                var bucketName = GetBucketName();
                var sourceTask = GetOrDownloadRegisteredFaceBytesAsync(bucketName, registeredFaceKey, cancellationToken);
                var targetTask = DownloadS3BytesAsync(bucketName, livenessReferenceKey, cancellationToken);
                await Task.WhenAll(sourceTask, targetTask);
                swDownload.Stop();

                var sourceBytes = sourceTask.Result;
                var targetBytes = targetTask.Result;

                if (sourceBytes.Length == 0 || targetBytes.Length == 0)
                {
                    return new FaceMatchResult
                    {
                        IsMatch = false,
                        MatchStatus = "Error",
                        Threshold = threshold,
                        FailureReason = "EMPTY_S3_IMAGE",
                        UserMessage = "Unable to load face reference data. Please retry."
                    };
                }

                return await CompareImageBytesCoreAsync(
                    sourceBytes,
                    targetBytes,
                    threshold,
                    validateTargetSingleFace: true,
                    s3DownloadMs: swDownload.ElapsedMilliseconds,
                    cancellationToken);
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "Face matching timed out.");
                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "NETWORK_TIMEOUT",
                    UserMessage = "Face verification timed out. Please check your connection and try again."
                };
            }
            catch (AmazonServiceException ex)
            {
                _logger.LogError(
                    ex,
                    "AWS FACE MATCHING FAILURE. ErrorCode={ErrorCode}, StatusCode={StatusCode}, RequestId={RequestId}, Message={Message}",
                    ex.ErrorCode,
                    ex.StatusCode,
                    ex.RequestId,
                    ex.Message);

                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "AWS_SERVICE_UNAVAILABLE",
                    UserMessage = "Face verification service is temporarily unavailable. Please try again shortly."
                };
            }
            catch (AmazonClientException ex)
            {
                _logger.LogError(ex, "AWS FACE MATCHING CLIENT/CREDENTIAL FAILURE.");

                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "AWS_SERVICE_UNAVAILABLE",
                    UserMessage = "Face verification service is temporarily unavailable. Please try again shortly."
                };
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP/network failure during face matching.");

                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "NETWORK_ERROR",
                    UserMessage = "Face verification service is temporarily unavailable. Please try again shortly."
                };
            }
        }

        public async Task<FaceMatchResult> CompareImageToS3ProfileAsync(
            string registeredFaceKey,
            byte[] capturedImageBytes,
            bool targetAlreadyValidated = true,
            CancellationToken cancellationToken = default)
        {
            var threshold = GetConfiguredThreshold();

            if (string.IsNullOrWhiteSpace(registeredFaceKey) || capturedImageBytes == null || capturedImageBytes.Length == 0)
            {
                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "MISSING_BIOMETRIC_REFERENCE",
                    UserMessage = "Face reference images are unavailable for verification."
                };
            }

            try
            {
                var swDownload = Stopwatch.StartNew();
                var bucketName = GetBucketName();
                var sourceBytes = await GetOrDownloadRegisteredFaceBytesAsync(bucketName, registeredFaceKey, cancellationToken);
                swDownload.Stop();

                if (sourceBytes.Length == 0)
                {
                    return new FaceMatchResult
                    {
                        IsMatch = false,
                        MatchStatus = "Error",
                        Threshold = threshold,
                        FailureReason = "EMPTY_S3_IMAGE",
                        UserMessage = "Unable to load face reference data. Please retry."
                    };
                }

                return await CompareImageBytesCoreAsync(
                    sourceBytes,
                    capturedImageBytes,
                    threshold,
                    validateTargetSingleFace: !targetAlreadyValidated,
                    s3DownloadMs: swDownload.ElapsedMilliseconds,
                    cancellationToken);
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "Face matching timed out.");
                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "NETWORK_TIMEOUT",
                    UserMessage = "Face verification timed out. Please check your connection and try again."
                };
            }
            catch (AmazonServiceException ex)
            {
                _logger.LogError(
                    ex,
                    "AWS FACE MATCHING FAILURE. ErrorCode={ErrorCode}, StatusCode={StatusCode}, RequestId={RequestId}, Message={Message}",
                    ex.ErrorCode,
                    ex.StatusCode,
                    ex.RequestId,
                    ex.Message);

                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "AWS_SERVICE_UNAVAILABLE",
                    UserMessage = "Face verification service is temporarily unavailable. Please try again shortly."
                };
            }
            catch (AmazonClientException ex)
            {
                _logger.LogError(ex, "AWS FACE MATCHING CLIENT/CREDENTIAL FAILURE.");

                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "AWS_SERVICE_UNAVAILABLE",
                    UserMessage = "Face verification service is temporarily unavailable. Please try again shortly."
                };
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP/network failure during face matching.");

                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "Error",
                    Threshold = threshold,
                    FailureReason = "NETWORK_ERROR",
                    UserMessage = "Face verification service is temporarily unavailable. Please try again shortly."
                };
            }
        }

        private async Task<FaceMatchResult> CompareImageBytesCoreAsync(
            byte[] sourceBytes,
            byte[] targetBytes,
            decimal threshold,
            bool validateTargetSingleFace,
            long s3DownloadMs,
            CancellationToken cancellationToken)
        {
            try
            {
                if (validateTargetSingleFace)
                {
                    var targetQuality = await ValidateSingleFaceImageAsync(targetBytes, cancellationToken);
                    if (!targetQuality.IsValid)
                    {
                        return new FaceMatchResult
                        {
                            IsMatch = false,
                            MatchStatus = targetQuality.FaceCount > 1 ? "MultipleFaces" : (targetQuality.FaceCount == 0 ? "NoFace" : "LowQuality"),
                            Threshold = threshold,
                            FailureReason = targetQuality.FailureReason,
                            UserMessage = targetQuality.UserMessage
                        };
                    }
                }

                var swCompare = Stopwatch.StartNew();

                using var sourceStream = new MemoryStream(sourceBytes);
                using var targetStream = new MemoryStream(targetBytes);

                CompareFacesResponse compareResponse;

                try
                {
                    compareResponse = await _rekognitionClient.CompareFacesAsync(
                        new CompareFacesRequest
                        {
                            SourceImage = new Image { Bytes = sourceStream },
                            TargetImage = new Image { Bytes = targetStream },
                            SimilarityThreshold = 0f,
                            QualityFilter = QualityFilter.AUTO
                        },
                        cancellationToken);
                }
                catch (AmazonServiceException ex)
                {
                    _logger.LogError(
                        ex,
                        "REKOGNITION COMPARE FACES FAILED. ErrorCode={ErrorCode}, StatusCode={StatusCode}, RequestId={RequestId}, Message={Message}",
                        ex.ErrorCode,
                        ex.StatusCode,
                        ex.RequestId,
                        ex.Message);

                    throw;
                }

                swCompare.Stop();

                _logger.LogInformation(
                    "FaceMatching timings: S3DownloadMs={S3DownloadMs}, RekognitionCompareMs={RekognitionCompareMs}, ValidateTarget={ValidateTarget}",
                    s3DownloadMs,
                    swCompare.ElapsedMilliseconds,
                    validateTargetSingleFace);

                var faceMatches = compareResponse.FaceMatches ?? new System.Collections.Generic.List<CompareFacesMatch>();
                var secondaryMinAreaRatio = GetFloatConfig("FaceVerification:SecondaryFaceMinAreaRatio", 0.40f, 0.10f, 0.95f);
                var largestMatchedArea = faceMatches.Count > 0
                    ? faceMatches.Max(m => GetBoundingBoxArea(m.Face?.BoundingBox))
                    : 0f;

                var bestMatch = faceMatches
                    .Where(m =>
                    {
                        if (largestMatchedArea <= 0f)
                        {
                            return true;
                        }

                        var area = GetBoundingBoxArea(m.Face?.BoundingBox);
                        return area <= 0f || area >= largestMatchedArea * secondaryMinAreaRatio;
                    })
                    .OrderByDescending(m => m.Similarity)
                    .FirstOrDefault()
                    ?? faceMatches.OrderByDescending(m => m.Similarity).FirstOrDefault();

                var similarity = bestMatch != null
                    ? Math.Round((decimal)(bestMatch.Similarity ?? 0f), 2)
                    : 0m;

                if (bestMatch == null)
                {
                    var hasUnmatched = (compareResponse.UnmatchedFaces?.Count ?? 0) > 0;
                    return new FaceMatchResult
                    {
                        IsMatch = false,
                        MatchStatus = hasUnmatched ? "Mismatch" : "NoFace",
                        SimilarityScore = 0m,
                        Threshold = threshold,
                        FailureReason = hasUnmatched ? "FACE_MISMATCH" : "NO_COMPARABLE_FACE",
                        UserMessage = hasUnmatched
                            ? "Face verification failed because the captured face did not match your registered profile."
                            : "No comparable face was detected during verification. Please retry in good lighting."
                    };
                }

                if (similarity < threshold)
                {
                    return new FaceMatchResult
                    {
                        IsMatch = false,
                        MatchStatus = "Mismatch",
                        SimilarityScore = similarity,
                        Threshold = threshold,
                        FailureReason = "BELOW_MATCH_THRESHOLD",
                        UserMessage = "Face verification failed because the captured face did not meet the required identity match threshold."
                    };
                }

                return new FaceMatchResult
                {
                    IsMatch = true,
                    MatchStatus = "Matched",
                    SimilarityScore = similarity,
                    Threshold = threshold,
                    UserMessage = "Face identity verified successfully."
                };
            }
            catch (InvalidParameterException ex)
            {
                _logger.LogWarning(ex, "Rekognition CompareFaces rejected image quality or face count.");
                return new FaceMatchResult
                {
                    IsMatch = false,
                    MatchStatus = "LowQuality",
                    Threshold = threshold,
                    FailureReason = "REKOGNITION_INVALID_PARAMETER",
                    UserMessage = "Unable to detect a clear face for matching. Please ensure good lighting and look straight at the camera."
                };
            }
        }

        private async Task<byte[]> DownloadS3BytesAsync(string bucketName, string key, CancellationToken cancellationToken)
        {
            using var response = await _s3Client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = bucketName,
                Key = key
            }, cancellationToken);

            using var memory = new MemoryStream();
            await response.ResponseStream.CopyToAsync(memory, cancellationToken);
            return memory.ToArray();
        }
    }
}
