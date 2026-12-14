using System.Threading;
using System.Threading.Tasks;

namespace EmployeeManagementSystem.Interfaces
{
    public class FaceMatchResult
    {
        public bool IsMatch { get; set; }
        public string MatchStatus { get; set; } = "Mismatch"; // Matched, Mismatch, NoFace, MultipleFaces, LowQuality, Error
        public decimal? SimilarityScore { get; set; }
        public decimal Threshold { get; set; }
        public string? FailureReason { get; set; }
        public string UserMessage { get; set; } = string.Empty;
    }

    public class FaceQualityValidationResult
    {
        public bool IsValid { get; set; }
        public int FaceCount { get; set; }
        public string? FailureReason { get; set; }
        public string UserMessage { get; set; } = string.Empty;
    }

    public interface IFaceMatchingService
    {
        Task<FaceQualityValidationResult> ValidateSingleFaceImageAsync(
            byte[] imageBytes,
            CancellationToken cancellationToken = default);

        Task<FaceMatchResult> CompareS3FacesAsync(
            string registeredFaceKey,
            string livenessReferenceKey,
            CancellationToken cancellationToken = default);

        Task<FaceMatchResult> CompareImageToS3ProfileAsync(
            string registeredFaceKey,
            byte[] capturedImageBytes,
            bool targetAlreadyValidated = true,
            CancellationToken cancellationToken = default);

        void EvictRegisteredProfileCache(string? registeredFaceKey);
    }
}
