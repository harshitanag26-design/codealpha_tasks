namespace SqlInjectionLeakDetector.Models;

public class EncryptedUserRecord
{
    public string Id { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string Role { get; set; } = "User";
    public string PasswordHash { get; set; } = string.Empty;
    public string EncryptedEmail { get; set; } = string.Empty;
    public string EncryptedPhone { get; set; } = string.Empty;
    public string EncryptedSensitiveInfo { get; set; } = string.Empty;
    public string EncryptionAlgorithm { get; set; } = "AES-256-CBC + HMAC-SHA256";
    public DateTime CreatedAtUtc { get; set; }
}

public class CreateUserRequest
{
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string Role { get; set; } = "User";
    public string Password { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string SensitiveInfo { get; set; } = string.Empty;
}

public class CapabilityCodeRecord
{
    public string CapabilityId { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public string IssuedTo { get; set; } = string.Empty;
    public string Scope { get; set; } = "SELECT_MASKED";
    public string AllowedTable { get; set; } = "CloudUsers";
    public int MaxUses { get; set; }
    public int RemainingUses { get; set; }
    public bool Revoked { get; set; }
    public DateTime IssuedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}

public class IssueCapabilityRequest
{
    public string IssuedTo { get; set; } = string.Empty;
    public string Scope { get; set; } = "SELECT_MASKED";
    public int TtlMinutes { get; set; } = 15;
    public int MaxUses { get; set; } = 5;
}

public class SecureQueryRequest
{
    public string CapabilityToken { get; set; } = string.Empty;
    public string Operation { get; set; } = "SELECT";
    public string TableName { get; set; } = "CloudUsers";
    public string FilterColumn { get; set; } = "username";
    public string FilterValue { get; set; } = string.Empty;
}

public class SqliAttackSimulationRequest
{
    public string Payload { get; set; } = string.Empty;
    public string TargetColumn { get; set; } = "username";
    public string? CapabilityToken { get; set; }
}

public class Layer1InspectionResult
{
    public bool IsMalicious { get; set; }
    public string Severity { get; set; } = "Safe";
    public int ThreatScore { get; set; }
    public List<string> MatchedRules { get; set; } = new();
    public string Explanation { get; set; } = string.Empty;
}

public class SecurityEventLog
{
    public string Id { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string LayerTriggered { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty;
    public string PayloadPreview { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
}
