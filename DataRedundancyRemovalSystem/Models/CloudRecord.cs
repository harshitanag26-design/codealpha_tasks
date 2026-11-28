namespace DataRedundancyRemovalSystem.Models;

public static class ClassificationTypes
{
    public const string UniqueVerified = "Unique & Verified";
    public const string Redundant = "Redundant";
    public const string FalsePositive = "False Positive";
}

public class CloudRecord
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string Category { get; set; } = "Customer";
    public string DataPayload { get; set; } = string.Empty;
    public string Fingerprint { get; set; } = string.Empty;
    public string Classification { get; set; } = ClassificationTypes.UniqueVerified;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public class IngestionRequest
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string Category { get; set; } = "Customer";
    public string DataPayload { get; set; } = string.Empty;
}

public class BatchIngestionRequest
{
    public List<IngestionRequest> Records { get; set; } = new();
}

public class IngestionResult
{
    public bool Success { get; set; }
    public string Classification { get; set; } = string.Empty;
    public bool AppendedToDatabase { get; set; }
    public double ConfidenceScore { get; set; }
    public string? MatchedRecordId { get; set; }
    public List<string> MatchedFields { get; set; } = new();
    public string Reason { get; set; } = string.Empty;
    public List<string> ValidationErrors { get; set; } = new();
    public CloudRecord? Record { get; set; }
    public DatabaseMetrics? Metrics { get; set; }
}

public class AuditLogEntry
{
    public string Id { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; }
    public string InputName { get; set; } = string.Empty;
    public string InputEmail { get; set; } = string.Empty;
    public string Classification { get; set; } = string.Empty;
    public double ConfidenceScore { get; set; }
    public string? MatchedRecordId { get; set; }
    public string ActionTaken { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

public class DatabaseMetrics
{
    public int TotalSubmissions { get; set; }
    public int UniqueAppendedCount { get; set; }
    public int RedundantBlockedCount { get; set; }
    public int FalsePositivesRescuedCount { get; set; }
    public int DatabaseRecordCount { get; set; }
    public double StorageSavedPercent { get; set; }
    public double AccuracyScorePercent { get; set; }
    public double RedundancyRatePercent { get; set; }
    public double AvgValidationLatencyMs { get; set; }
}

public class LegacyScanResult
{
    public int ScannedCount { get; set; }
    public int KeptUniqueCount { get; set; }
    public int FalsePositivesPreservedCount { get; set; }
    public int RedundantRemovedCount { get; set; }
    public List<AuditLogEntry> Actions { get; set; } = new();
    public DatabaseMetrics Metrics { get; set; } = new();
}
