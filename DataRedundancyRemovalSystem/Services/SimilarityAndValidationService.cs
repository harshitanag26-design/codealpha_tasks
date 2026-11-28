using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DataRedundancyRemovalSystem.Models;

namespace DataRedundancyRemovalSystem.Services;

public record ClassificationAssessment(
    string Classification,
    bool ShouldAppend,
    double ConfidenceScore,
    string? MatchedRecordId,
    List<string> MatchedFields,
    string Reason,
    string CanonicalFingerprint
);

public partial class SimilarityAndValidationService
{
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"[^a-z0-9\s]", RegexOptions.Compiled)]
    private static partial Regex NonAlphaNumRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceRegex();

    public List<string> Validate(IngestionRequest request)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length < 2)
            errors.Add("Full Name is required and must be at least 2 characters.");

        if (string.IsNullOrWhiteSpace(request.Email) || !EmailRegex().IsMatch(request.Email.Trim()))
            errors.Add("A valid Email address is required.");

        var digits = NormalizePhone(request.Phone);
        if (digits.Length < 10 || digits.Length > 15)
            errors.Add("Phone number must contain between 10 and 15 digits.");

        if (string.IsNullOrWhiteSpace(request.Department) || request.Department.Trim().Length < 2)
            errors.Add("Department / Cloud Tenant is required.");

        if (string.IsNullOrWhiteSpace(request.DataPayload) || request.DataPayload.Trim().Length < 5)
            errors.Add("Data Payload must be at least 5 characters.");

        return errors;
    }

    public string NormalizeText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var lowered = input.Trim().ToLowerInvariant();
        var cleaned = NonAlphaNumRegex().Replace(lowered, " ");
        return MultiSpaceRegex().Replace(cleaned, " ").Trim();
    }

    public string NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return string.Empty;
        var parts = email.Trim().ToLowerInvariant().Split('@');
        if (parts.Length != 2) return email.Trim().ToLowerInvariant();

        var local = parts[0];
        var plusIdx = local.IndexOf('+');
        if (plusIdx > 0) local = local[..plusIdx];
        if (parts[1] is "gmail.com" or "googlemail.com")
            local = local.Replace(".", string.Empty);

        return $"{local}@{parts[1]}";
    }

    public string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.Length > 10 ? digits[^10..] : digits;
    }

    public string ComputeFingerprint(IngestionRequest request)
    {
        var canonical = string.Join("|",
            NormalizeText(request.FullName),
            NormalizeEmail(request.Email),
            NormalizePhone(request.Phone),
            NormalizeText(request.Category),
            NormalizeText(request.DataPayload));

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public ClassificationAssessment Classify(IngestionRequest candidate, IReadOnlyList<CloudRecord> existingRecords)
    {
        var fingerprint = ComputeFingerprint(candidate);
        var normName = NormalizeText(candidate.FullName);
        var normEmail = NormalizeEmail(candidate.Email);
        var normPhone = NormalizePhone(candidate.Phone);
        var normDept = NormalizeText(candidate.Department);
        var normPayload = NormalizeText(candidate.DataPayload);

        var exact = existingRecords.FirstOrDefault(r => r.Fingerprint == fingerprint);
        if (exact is not null)
        {
            return new ClassificationAssessment(
                ClassificationTypes.Redundant,
                false,
                1.00,
                exact.Id,
                new List<string> { "Canonical SHA-256 Fingerprint", "All Core Fields" },
                $"Exact canonical match with existing record {exact.Id} after whitespace, case, and email-alias normalization.",
                fingerprint);
        }

        CloudRecord? bestFalsePositiveCandidate = null;
        double bestFalsePositiveScore = 0;
        List<string> bestFalsePositiveFields = new();
        string bestFalsePositiveReason = string.Empty;

        foreach (var existing in existingRecords)
        {
            var exName = NormalizeText(existing.FullName);
            var exEmail = NormalizeEmail(existing.Email);
            var exPhone = NormalizePhone(existing.Phone);
            var exDept = NormalizeText(existing.Department);
            var exPayload = NormalizeText(existing.DataPayload);

            var nameSim = CombinedSimilarity(normName, exName);
            var payloadSim = CombinedSimilarity(normPayload, exPayload);
            var emailExact = normEmail == exEmail;
            var phoneExact = normPhone == exPhone;
            var deptExact = normDept == exDept;

            var matchedFields = new List<string>();
            if (emailExact) matchedFields.Add("Email");
            if (phoneExact) matchedFields.Add("Phone");
            if (nameSim >= 0.80) matchedFields.Add($"Name ({nameSim:P0})");
            if (payloadSim >= 0.70) matchedFields.Add($"Payload ({payloadSim:P0})");
            if (deptExact) matchedFields.Add("Department");

            if (emailExact && phoneExact)
            {
                return new ClassificationAssessment(
                    ClassificationTypes.Redundant,
                    false,
                    0.98,
                    existing.Id,
                    matchedFields,
                    $"Duplicate entity detected: Email and Phone match existing record {existing.Id}. Blocked to maintain cloud DB integrity.",
                    fingerprint);
            }

            if ((emailExact || phoneExact) && (nameSim >= 0.80 || payloadSim >= 0.80))
            {
                var conf = Math.Round(0.88 + 0.10 * Math.Max(nameSim, payloadSim), 2);
                return new ClassificationAssessment(
                    ClassificationTypes.Redundant,
                    false,
                    conf,
                    existing.Id,
                    matchedFields,
                    $"Redundant entry detected: Primary contact identifier and {(nameSim >= payloadSim ? "Name" : "Payload")} closely match {existing.Id}.",
                    fingerprint);
            }

            if (nameSim >= 0.88 && payloadSim >= 0.85 && deptExact)
            {
                var conf = Math.Round((nameSim + payloadSim) / 2.0, 2);
                return new ClassificationAssessment(
                    ClassificationTypes.Redundant,
                    false,
                    conf,
                    existing.Id,
                    matchedFields,
                    $"High semantic overlap ({conf:P0}) across Name, Department, and Payload with {existing.Id}. Classified as Redundant.",
                    fingerprint);
            }

            var heuristicOverlap = (nameSim * 0.45) + (payloadSim * 0.35) + (deptExact ? 0.15 : 0.0) + (emailExact || phoneExact ? 0.05 : 0.0);
            var isDistinctEntity = !emailExact && !phoneExact && (payloadSim < 0.85 || !deptExact);
            var isSharedContactDistinctRecord = (emailExact ^ phoneExact) && nameSim < 0.60 && payloadSim < 0.55;

            if ((nameSim >= 0.72 || payloadSim >= 0.45 || isSharedContactDistinctRecord) && (isDistinctEntity || isSharedContactDistinctRecord))
            {
                var overlapScore = Math.Round(Math.Clamp(Math.Max(heuristicOverlap, Math.Max(nameSim * 0.65, payloadSim * 0.65)), 0.35, 0.82), 2);
                if (overlapScore > bestFalsePositiveScore)
                {
                    bestFalsePositiveScore = overlapScore;
                    bestFalsePositiveCandidate = existing;
                    bestFalsePositiveFields = new List<string>();
                    if (nameSim >= 0.72) bestFalsePositiveFields.Add($"Similar Name ({nameSim:P0})");
                    if (payloadSim >= 0.45) bestFalsePositiveFields.Add($"Payload Overlap ({payloadSim:P0})");
                    if (deptExact) bestFalsePositiveFields.Add("Same Department");
                    if (emailExact) bestFalsePositiveFields.Add("Shared Email");
                    if (phoneExact) bestFalsePositiveFields.Add("Shared Phone");

                    bestFalsePositiveReason = isSharedContactDistinctRecord
                        ? $"Heuristic flagged shared contact with {existing.Id}, but Name ({nameSim:P0}) and Payload ({payloadSim:P0}) confirm a distinct record. Classified as False Positive and safely appended."
                        : $"Candidate collision with {existing.Id} ({string.Join(", ", bestFalsePositiveFields)}), but distinct Email, Phone, and unique payload context verify this is NOT a duplicate. Classified as False Positive and appended.";
                }
            }
        }

        if (bestFalsePositiveCandidate is not null)
        {
            return new ClassificationAssessment(
                ClassificationTypes.FalsePositive,
                true,
                bestFalsePositiveScore,
                bestFalsePositiveCandidate.Id,
                bestFalsePositiveFields,
                bestFalsePositiveReason,
                fingerprint);
        }

        return new ClassificationAssessment(
            ClassificationTypes.UniqueVerified,
            true,
            0.99,
            null,
            new List<string>(),
            "No canonical or semantic overlap found. Entry validated and appended to the cloud database.",
            fingerprint);
    }

    public static double CombinedSimilarity(string a, string b)
    {
        if (string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b)) return 1.0;
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0.0;
        if (a == b) return 1.0;

        var lev = LevenshteinSimilarity(a, b);
        var jac = JaccardTokenSimilarity(a, b);
        return Math.Max(lev, jac);
    }

    private static double LevenshteinSimilarity(string a, string b)
    {
        int n = a.Length, m = b.Length;
        var prev = new int[m + 1];
        var curr = new int[m + 1];

        for (int j = 0; j <= m; j++) prev[j] = j;

        for (int i = 1; i <= n; i++)
        {
            curr[0] = i;
            for (int j = 1; j <= m; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, curr) = (curr, prev);
        }

        int maxLen = Math.Max(n, m);
        return maxLen == 0 ? 1.0 : 1.0 - (double)prev[m] / maxLen;
    }

    private static double JaccardTokenSimilarity(string a, string b)
    {
        var tokensA = a.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var tokensB = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (tokensA.Count == 0 && tokensB.Count == 0) return 1.0;
        if (tokensA.Count == 0 || tokensB.Count == 0) return 0.0;

        int intersection = tokensA.Count(t => tokensB.Contains(t));
        int union = tokensA.Count + tokensB.Count - intersection;
        return union == 0 ? 0.0 : (double)intersection / union;
    }
}
