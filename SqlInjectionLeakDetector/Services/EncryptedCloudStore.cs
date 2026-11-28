using System.Text.Json;
using System.Text.RegularExpressions;
using SqlInjectionLeakDetector.Models;

namespace SqlInjectionLeakDetector.Services;

public partial class EncryptedCloudStore
{
    private readonly string _dataDir;
    private readonly string _usersPath;
    private readonly string _capsPath;
    private readonly string _eventsPath;
    private readonly Aes256VaultCryptoService _crypto;
    private readonly DoubleLayerSecurityService _security;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly HashSet<string> AllowedTables = new(StringComparer.OrdinalIgnoreCase) { "CloudUsers" };
    private static readonly HashSet<string> AllowedColumns = new(StringComparer.OrdinalIgnoreCase) { "username", "department", "role", "id" };
    private static readonly HashSet<string> AllowedScopes = new(StringComparer.OrdinalIgnoreCase) { "SELECT_MASKED", "SELECT_DECRYPTED" };

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex EmailRegex();

    private List<EncryptedUserRecord> _users = new();
    private List<CapabilityCodeRecord> _capabilities = new();
    private List<SecurityEventLog> _events = new();

    public EncryptedCloudStore(IWebHostEnvironment env, DoubleLayerSecurityService security)
        : this(Path.Combine(env.ContentRootPath, "App_Data"), security)
    {
    }

    public EncryptedCloudStore(string dataDirectory, DoubleLayerSecurityService security)
    {
        _dataDir = dataDirectory;
        _security = security;
        Directory.CreateDirectory(_dataDir);
        _crypto = new Aes256VaultCryptoService(_dataDir);
        _usersPath = Path.Combine(_dataDir, "encrypted_users.json");
        _capsPath = Path.Combine(_dataDir, "capability_codes.json");
        _eventsPath = Path.Combine(_dataDir, "security_events.json");
        LoadOrSeed();
    }

    private void LoadOrSeed()
    {
        if (File.Exists(_usersPath) && File.Exists(_capsPath) && File.Exists(_eventsPath))
        {
            _users = JsonSerializer.Deserialize<List<EncryptedUserRecord>>(File.ReadAllText(_usersPath), JsonOpts) ?? new();
            _capabilities = JsonSerializer.Deserialize<List<CapabilityCodeRecord>>(File.ReadAllText(_capsPath), JsonOpts) ?? new();
            _events = JsonSerializer.Deserialize<List<SecurityEventLog>>(File.ReadAllText(_eventsPath), JsonOpts) ?? new();
            return;
        }

        SeedBaseline();
    }

    private void SeedBaseline()
    {
        _users.Clear();
        _capabilities.Clear();
        _events.Clear();

        var seeds = new[]
        {
            new CreateUserRequest
            {
                Username = "harshita.nag",
                FullName = "Harshita Nag",
                Department = "Cloud Security",
                Role = "CloudAdmin",
                Password = "Vault@2026!Secure",
                Email = "harshitanag26@gmail.com",
                Phone = "+91 9876543210",
                SensitiveInfo = "AWS KMS Root Key Alias: alias/prod-vault-2026 | Clearance L3"
            },
            new CreateUserRequest
            {
                Username = "rohan.devops",
                FullName = "Rohan Kulkarni",
                Department = "Platform Engineering",
                Role = "Engineer",
                Password = "Kube#Node99!Pass",
                Email = "rohan.k@cloudops.io",
                Phone = "+91 9811223344",
                SensitiveInfo = "Production DB Bastion Certificate Serial: 99A4-FF12-880C"
            },
            new CreateUserRequest
            {
                Username = "ananya.auditor",
                FullName = "Ananya Iyer",
                Department = "Compliance",
                Role = "Auditor",
                Password = "Audit$Pass2026!",
                Email = "ananya.iyer@enterprise.org",
                Phone = "+91 9765432109",
                SensitiveInfo = "ISO-27001 Vault Key Escrow Reference: ESC-IND-4421"
            }
        };

        foreach (var s in seeds)
        {
            _users.Add(BuildEncryptedUser(s));
        }

        _events.Add(new SecurityEventLog
        {
            Id = $"SEC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            TimestampUtc = DateTime.UtcNow,
            EventType = "Vault Initialized",
            LayerTriggered = "AES-256 Storage Layer",
            Severity = "Info",
            PayloadPreview = "3 Baseline Users",
            Outcome = "Encrypted at Rest",
            Details = "All credentials hashed with PBKDF2-SHA256 and sensitive fields encrypted with AES-256-CBC + HMAC-SHA256."
        });

        Persist();
    }

    private EncryptedUserRecord BuildEncryptedUser(CreateUserRequest req) => new()
    {
        Id = $"USR-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
        Username = req.Username.Trim(),
        FullName = req.FullName.Trim(),
        Department = req.Department.Trim(),
        Role = string.IsNullOrWhiteSpace(req.Role) ? "User" : req.Role.Trim(),
        PasswordHash = _crypto.HashPasswordPbkdf2(req.Password),
        EncryptedEmail = _crypto.EncryptAes256(req.Email.Trim()),
        EncryptedPhone = _crypto.EncryptAes256(req.Phone.Trim()),
        EncryptedSensitiveInfo = _crypto.EncryptAes256(req.SensitiveInfo.Trim()),
        CreatedAtUtc = DateTime.UtcNow
    };

    private void Persist()
    {
        File.WriteAllText(_usersPath, JsonSerializer.Serialize(_users, JsonOpts));
        File.WriteAllText(_capsPath, JsonSerializer.Serialize(_capabilities, JsonOpts));
        File.WriteAllText(_eventsPath, JsonSerializer.Serialize(_events.Take(200).ToList(), JsonOpts));
    }

    public List<string> ValidateUserRequest(CreateUserRequest req)
    {
        var errs = new List<string>();
        if (string.IsNullOrWhiteSpace(req.Username) || req.Username.Trim().Length < 3)
            errs.Add("Username must be at least 3 characters.");
        if (string.IsNullOrWhiteSpace(req.FullName) || req.FullName.Trim().Length < 2)
            errs.Add("Full Name is required.");
        if (string.IsNullOrWhiteSpace(req.Department))
            errs.Add("Department is required.");
        if (string.IsNullOrWhiteSpace(req.Password) || req.Password.Length < 8)
            errs.Add("Password must be at least 8 characters.");
        if (string.IsNullOrWhiteSpace(req.Email) || !EmailRegex().IsMatch(req.Email.Trim()))
            errs.Add("Valid Email is required.");
        if (string.IsNullOrWhiteSpace(req.Phone) || req.Phone.Count(char.IsDigit) < 10)
            errs.Add("Phone must have at least 10 digits.");
        if (string.IsNullOrWhiteSpace(req.SensitiveInfo) || req.SensitiveInfo.Trim().Length < 5)
            errs.Add("Sensitive Info must be at least 5 characters.");
        return errs;
    }

    public async Task<(bool Ok, List<string> Errors, EncryptedUserRecord? User, Layer1InspectionResult? Inspection)> CreateUserAsync(CreateUserRequest req)
    {
        var errors = ValidateUserRequest(req);
        if (errors.Count > 0) return (false, errors, null, null);

        var layer1 = _security.InspectInputLayer1(req.Username, req.FullName, req.Department, req.Email, req.SensitiveInfo);
        await _lock.WaitAsync();
        try
        {
            if (layer1.IsMalicious)
            {
                _events.Insert(0, new SecurityEventLog
                {
                    Id = $"SEC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                    TimestampUtc = DateTime.UtcNow,
                    EventType = "SQLi Registration Attempt",
                    LayerTriggered = "Layer 1: SQLi Firewall",
                    Severity = layer1.Severity,
                    PayloadPreview = req.Username,
                    Outcome = "Blocked",
                    Details = layer1.Explanation
                });
                Persist();
                return (false, new List<string> { layer1.Explanation }, null, layer1);
            }

            if (_users.Any(u => u.Username.Equals(req.Username.Trim(), StringComparison.OrdinalIgnoreCase)))
                return (false, new List<string> { $"Username '{req.Username.Trim()}' already exists." }, null, layer1);

            var user = BuildEncryptedUser(req);
            _users.Add(user);
            _events.Insert(0, new SecurityEventLog
            {
                Id = $"SEC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                EventType = "User Encrypted & Stored",
                LayerTriggered = "AES-256 + Layer 1 Verified",
                Severity = "Info",
                PayloadPreview = user.Username,
                Outcome = "Stored Safely",
                Details = $"Stored {user.Id} with AES-256-CBC + HMAC-SHA256 ciphertext."
            });
            Persist();
            return (true, new List<string>(), user, layer1);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<object>> GetRawCiphertextUsersAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return _users.Select(u => (object)new
            {
                u.Id,
                u.Username,
                u.FullName,
                u.Department,
                u.Role,
                passwordHashPreview = u.PasswordHash.Length > 28 ? u.PasswordHash[..28] + "..." : u.PasswordHash,
                encryptedEmailPreview = u.EncryptedEmail.Length > 34 ? u.EncryptedEmail[..34] + "..." : u.EncryptedEmail,
                encryptedPhonePreview = u.EncryptedPhone.Length > 34 ? u.EncryptedPhone[..34] + "..." : u.EncryptedPhone,
                encryptedSensitivePreview = u.EncryptedSensitiveInfo.Length > 38 ? u.EncryptedSensitiveInfo[..38] + "..." : u.EncryptedSensitiveInfo,
                u.EncryptionAlgorithm,
                u.CreatedAtUtc
            }).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> DeleteUserAsync(string id)
    {
        await _lock.WaitAsync();
        try
        {
            var user = _users.FirstOrDefault(u => u.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (user is null) return false;
            _users.Remove(user);
            _events.Insert(0, new SecurityEventLog
            {
                Id = $"SEC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                EventType = "User Deleted",
                LayerTriggered = "Vault Admin",
                Severity = "Info",
                PayloadPreview = user.Username,
                Outcome = "Removed",
                Details = $"Removed encrypted user record {user.Id}."
            });
            Persist();
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<(bool Ok, string? Error, CapabilityCodeRecord? Capability)> IssueCapabilityAsync(IssueCapabilityRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.IssuedTo) || req.IssuedTo.Trim().Length < 2)
            return (false, "IssuedTo principal name is required.", null);
        if (!AllowedScopes.Contains(req.Scope))
            return (false, "Scope must be SELECT_MASKED or SELECT_DECRYPTED.", null);

        var ttl = Math.Clamp(req.TtlMinutes, 1, 120);
        var uses = Math.Clamp(req.MaxUses, 1, 50);

        await _lock.WaitAsync();
        try
        {
            var capId = $"CAP-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
            var issuedAt = DateTime.UtcNow;
            var expiresAt = issuedAt.AddMinutes(ttl);
            var payloadJson = JsonSerializer.Serialize(new
            {
                capId,
                issuedTo = req.IssuedTo.Trim(),
                scope = req.Scope.ToUpperInvariant(),
                table = "CloudUsers",
                exp = expiresAt.ToString("O")
            });

            var signed = $"CAP.{_crypto.SignCapabilityPayload(payloadJson)}";
            var record = new CapabilityCodeRecord
            {
                CapabilityId = capId,
                Token = signed,
                IssuedTo = req.IssuedTo.Trim(),
                Scope = req.Scope.ToUpperInvariant(),
                AllowedTable = "CloudUsers",
                MaxUses = uses,
                RemainingUses = uses,
                Revoked = false,
                IssuedAtUtc = issuedAt,
                ExpiresAtUtc = expiresAt
            };

            _capabilities.Insert(0, record);
            _events.Insert(0, new SecurityEventLog
            {
                Id = $"SEC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                EventType = "Capability Code Issued",
                LayerTriggered = "Layer 2: Capability Authority",
                Severity = "Info",
                PayloadPreview = $"{capId} ({record.Scope})",
                Outcome = "Authorized",
                Details = $"Issued signed capability code to '{record.IssuedTo}' for {uses} uses (TTL {ttl} min)."
            });
            Persist();
            return (true, null, record);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<CapabilityCodeRecord>> GetCapabilitiesAsync()
    {
        await _lock.WaitAsync();
        try { return _capabilities.ToList(); }
        finally { _lock.Release(); }
    }

    public async Task<bool> RevokeCapabilityAsync(string capId)
    {
        await _lock.WaitAsync();
        try
        {
            var cap = _capabilities.FirstOrDefault(c => c.CapabilityId.Equals(capId, StringComparison.OrdinalIgnoreCase));
            if (cap is null) return false;
            cap.Revoked = true;
            _events.Insert(0, new SecurityEventLog
            {
                Id = $"SEC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                EventType = "Capability Revoked",
                LayerTriggered = "Layer 2: Capability Authority",
                Severity = "Warning",
                PayloadPreview = cap.CapabilityId,
                Outcome = "Revoked",
                Details = $"Capability code {cap.CapabilityId} revoked; server access denied for future queries."
            });
            Persist();
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<object> ExecuteSecureQueryAsync(SecureQueryRequest req)
    {
        // LAYER 1: Inspect all query parameters against SQLi patterns
        var layer1 = _security.InspectInputLayer1(req.TableName, req.FilterColumn, req.FilterValue, req.Operation);
        await _lock.WaitAsync();
        try
        {
            if (layer1.IsMalicious)
            {
                _events.Insert(0, new SecurityEventLog
                {
                    Id = $"SEC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                    TimestampUtc = DateTime.UtcNow,
                    EventType = "SQL Injection Attempt",
                    LayerTriggered = "Layer 1: SQLi Firewall",
                    Severity = layer1.Severity,
                    PayloadPreview = req.FilterValue,
                    Outcome = "Blocked (0 rows leaked)",
                    Details = layer1.Explanation
                });
                Persist();

                return new
                {
                    allowed = false,
                    blockedBy = "Layer 1: SQL Injection Detection Firewall",
                    layer1,
                    parameterizedSql = "REJECTED BEFORE EXECUTION",
                    rows = Array.Empty<object>()
                };
            }

            // LAYER 2: Validate signed Capability Code + Whitelisted Table/Column AST
            if (string.IsNullOrWhiteSpace(req.CapabilityToken) || !req.CapabilityToken.StartsWith("CAP."))
            {
                LogDeniedLayer2("Missing or malformed capability code", req.FilterValue);
                return new
                {
                    allowed = false,
                    blockedBy = "Layer 2: Capability Code Gate",
                    reason = "Access denied: a valid signed Capability Code is required to inject SQL and query the cloud server.",
                    layer1,
                    rows = Array.Empty<object>()
                };
            }

            var body = req.CapabilityToken[4..];
            if (!_crypto.VerifyCapabilitySignature(body, out _))
            {
                LogDeniedLayer2("Forged or tampered capability signature", req.FilterValue);
                return new
                {
                    allowed = false,
                    blockedBy = "Layer 2: Capability Code Gate",
                    reason = "Access denied: capability code HMAC-SHA256 signature verification failed.",
                    layer1,
                    rows = Array.Empty<object>()
                };
            }

            var cap = _capabilities.FirstOrDefault(c => c.Token == req.CapabilityToken);
            if (cap is null || cap.Revoked || cap.ExpiresAtUtc < DateTime.UtcNow || cap.RemainingUses <= 0)
            {
                var why = cap is null ? "Unknown capability code."
                    : cap.Revoked ? "Capability code has been revoked."
                    : cap.ExpiresAtUtc < DateTime.UtcNow ? "Capability code has expired."
                    : "Capability code usage quota exhausted.";

                LogDeniedLayer2(why, req.FilterValue);
                return new
                {
                    allowed = false,
                    blockedBy = "Layer 2: Capability Code Gate",
                    reason = $"Access denied: {why}",
                    layer1,
                    rows = Array.Empty<object>()
                };
            }

            if (!AllowedTables.Contains(req.TableName) || !AllowedColumns.Contains(req.FilterColumn) ||
                !req.Operation.Equals("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                LogDeniedLayer2($"Disallowed SQL operation/table/column ({req.Operation} {req.TableName}.{req.FilterColumn})", req.FilterValue);
                return new
                {
                    allowed = false,
                    blockedBy = "Layer 2: Parameterized AST Whitelist",
                    reason = "Access denied: only whitelisted parameterized SELECT queries on CloudUsers are permitted.",
                    layer1,
                    rows = Array.Empty<object>()
                };
            }

            cap.RemainingUses--;
            var filterVal = (req.FilterValue ?? string.Empty).Trim();
            IEnumerable<EncryptedUserRecord> matches = _users;
            if (!string.IsNullOrEmpty(filterVal))
            {
                matches = req.FilterColumn.ToLowerInvariant() switch
                {
                    "username" => matches.Where(u => u.Username.Equals(filterVal, StringComparison.OrdinalIgnoreCase)),
                    "department" => matches.Where(u => u.Department.Equals(filterVal, StringComparison.OrdinalIgnoreCase)),
                    "role" => matches.Where(u => u.Role.Equals(filterVal, StringComparison.OrdinalIgnoreCase)),
                    "id" => matches.Where(u => u.Id.Equals(filterVal, StringComparison.OrdinalIgnoreCase)),
                    _ => Enumerable.Empty<EncryptedUserRecord>()
                };
            }

            bool decryptAllowed = cap.Scope.Equals("SELECT_DECRYPTED", StringComparison.OrdinalIgnoreCase);
            var rows = matches.Select(u =>
            {
                var emailPlain = _crypto.DecryptAes256(u.EncryptedEmail);
                var phonePlain = _crypto.DecryptAes256(u.EncryptedPhone);
                var infoPlain = _crypto.DecryptAes256(u.EncryptedSensitiveInfo);
                return new
                {
                    u.Id,
                    u.Username,
                    u.FullName,
                    u.Department,
                    u.Role,
                    email = decryptAllowed ? emailPlain : DoubleLayerSecurityService.MaskValue(emailPlain),
                    phone = decryptAllowed ? phonePlain : DoubleLayerSecurityService.MaskValue(phonePlain),
                    sensitiveInfo = decryptAllowed ? infoPlain : $"[AES-256 PROTECTED — requires SELECT_DECRYPTED] {u.EncryptedSensitiveInfo[..24]}...",
                    decryptionGranted = decryptAllowed
                };
            }).ToList();

            var paramSql = string.IsNullOrEmpty(filterVal)
                ? $"SELECT id, username, full_name, department, role FROM {cap.AllowedTable} /* Scope: {cap.Scope} */"
                : $"SELECT id, username, full_name, department, role FROM {cap.AllowedTable} WHERE {req.FilterColumn.ToLowerInvariant()} = @p0 /* @p0 = '{filterVal}' */";

            _events.Insert(0, new SecurityEventLog
            {
                Id = $"SEC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                EventType = "Secure Parameterized Query",
                LayerTriggered = $"Double-Layer Passed ({cap.CapabilityId})",
                Severity = "Info",
                PayloadPreview = paramSql,
                Outcome = $"Returned {rows.Count} row(s) [{cap.Scope}]",
                Details = $"Executed via capability {cap.CapabilityId}. Remaining uses: {cap.RemainingUses}."
            });
            Persist();

            return new
            {
                allowed = true,
                blockedBy = (string?)null,
                capabilityId = cap.CapabilityId,
                scope = cap.Scope,
                remainingUses = cap.RemainingUses,
                parameterizedSql = paramSql,
                layer1,
                rows
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    private void LogDeniedLayer2(string reason, string preview)
    {
        _events.Insert(0, new SecurityEventLog
        {
            Id = $"SEC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            TimestampUtc = DateTime.UtcNow,
            EventType = "Unauthorized Server Query",
            LayerTriggered = "Layer 2: Capability Code Gate",
            Severity = "High",
            PayloadPreview = string.IsNullOrWhiteSpace(preview) ? "(empty)" : preview,
            Outcome = "Denied (0 rows leaked)",
            Details = reason
        });
        Persist();
    }

    public async Task<object> SimulateAttackAsync(SqliAttackSimulationRequest req)
    {
        var payload = req.Payload ?? string.Empty;
        var col = AllowedColumns.Contains(req.TargetColumn) ? req.TargetColumn : "username";
        var layer1 = _security.InspectInputLayer1(payload);

        var legacySql = $"SELECT * FROM CloudUsers WHERE {col} = '{payload}'";
        bool wouldLeakInLegacy = layer1.IsMalicious;

        var protectedResult = await ExecuteSecureQueryAsync(new SecureQueryRequest
        {
            CapabilityToken = req.CapabilityToken ?? string.Empty,
            Operation = "SELECT",
            TableName = "CloudUsers",
            FilterColumn = col,
            FilterValue = payload
        });

        return new
        {
            attackPayload = payload,
            unprotectedLegacySimulation = new
            {
                constructedSql = legacySql,
                vulnerable = wouldLeakInLegacy,
                simulatedImpact = wouldLeakInLegacy
                    ? $"CRITICAL DATA LEAK RISK: Without double-layer defense, '{payload}' alters SQL AST and could expose {_users.Count} user rows!"
                    : "Query stayed within single literal string."
            },
            doubleLayerProtectedResult = protectedResult
        };
    }

    public async Task<List<SecurityEventLog>> GetSecurityEventsAsync()
    {
        await _lock.WaitAsync();
        try { return _events.ToList(); }
        finally { _lock.Release(); }
    }

    public async Task<object> GetSummaryAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return new
            {
                encryptedUsersCount = _users.Count,
                activeCapabilitiesCount = _capabilities.Count(c => !c.Revoked && c.ExpiresAtUtc > DateTime.UtcNow && c.RemainingUses > 0),
                blockedAttacksCount = _events.Count(e => e.Outcome.Contains("Blocked", StringComparison.OrdinalIgnoreCase) || e.Outcome.Contains("Denied", StringComparison.OrdinalIgnoreCase)),
                totalEventsCount = _events.Count,
                encryptionStandard = "AES-256-CBC + HMAC-SHA256 / PBKDF2-SHA256"
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ResetDemoAsync()
    {
        await _lock.WaitAsync();
        try { SeedBaseline(); }
        finally { _lock.Release(); }
    }
}
