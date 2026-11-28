using System.Text.Json;
using SqlInjectionLeakDetector.Models;
using SqlInjectionLeakDetector.Services;

var tempDir = Path.Combine(Path.GetTempPath(), "VaultShieldTests_" + Guid.NewGuid().ToString("N"));
try
{
    void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception($"ASSERTION FAILED: {msg}");
    }

    // 1. AES-256 Encryption + Tamper Detection
    var crypto = new Aes256VaultCryptoService(tempDir);
    var secret = "KMS-Root-Secret-2026";
    var cipher = crypto.EncryptAes256(secret);
    Assert(cipher.StartsWith("AES256v1:") && !cipher.Contains(secret), "Ciphertext must not expose plaintext.");
    Assert(crypto.DecryptAes256(cipher) == secret, "Decryption must recover exact plaintext.");

    var parts = cipher.Split(':');
    parts[2] = Convert.ToBase64String(new byte[] { 1, 2, 3, 4 });
    bool tamperedThrew = false;
    try { crypto.DecryptAes256(string.Join(':', parts)); } catch { tamperedThrew = true; }
    Assert(tamperedThrew, "Tampered ciphertext must fail HMAC verification.");

    // 2. Store & SQLi registration blocking
    var security = new DoubleLayerSecurityService();
    var store = new EncryptedCloudStore(tempDir, security);

    var sqliCreate = await store.CreateUserAsync(new CreateUserRequest
    {
        Username = "admin' OR '1'='1",
        FullName = "Attacker",
        Department = "Ops",
        Password = "Password@123",
        Email = "attacker@evil.com",
        Phone = "9876543210",
        SensitiveInfo = "Exploit payload"
    });
    Assert(!sqliCreate.Ok && sqliCreate.Inspection!.IsMalicious, "Layer 1 must block SQLi during registration.");

    // 3. Layer 2 blocks unauthenticated / forged capability access
    var noCap = await store.ExecuteSecureQueryAsync(new SecureQueryRequest
    {
        CapabilityToken = "",
        Operation = "SELECT",
        TableName = "CloudUsers",
        FilterColumn = "username",
        FilterValue = "harshita.nag"
    });
    Assert(noCap.ToString()!.Contains("allowed = False"), "Missing capability code must be denied.");

    // 4. Valid Capability Code: MASKED vs DECRYPTED scopes + Layer 1 SQLi block even WITH valid token
    var (capOk, _, maskedCap) = await store.IssueCapabilityAsync(new IssueCapabilityRequest
    {
        IssuedTo = "web-portal",
        Scope = "SELECT_MASKED",
        TtlMinutes = 10,
        MaxUses = 3
    });
    Assert(capOk && maskedCap is not null, "Capability issuance should succeed.");

    var attackWithCap = await store.ExecuteSecureQueryAsync(new SecureQueryRequest
    {
        CapabilityToken = maskedCap!.Token,
        Operation = "SELECT",
        TableName = "CloudUsers",
        FilterColumn = "username",
        FilterValue = "harshita.nag' UNION SELECT * FROM CloudUsers --"
    });
    Assert(attackWithCap.ToString()!.Contains("allowed = False"), "Layer 1 must still block SQLi even if caller holds a capability token.");

    var validMasked = await store.ExecuteSecureQueryAsync(new SecureQueryRequest
    {
        CapabilityToken = maskedCap.Token,
        Operation = "SELECT",
        TableName = "CloudUsers",
        FilterColumn = "username",
        FilterValue = "harshita.nag"
    });
    var maskedJson = JsonSerializer.Serialize(validMasked);
    Assert(maskedJson.Contains("\"allowed\":true") && maskedJson.Contains("AES-256 PROTECTED"), $"Masked capability must return masked/protected sensitive info. Got: {maskedJson}");

    // 4b. SELECT_DECRYPTED capability authorizes decryption of AES-256 fields
    var (decOk, _, decCap) = await store.IssueCapabilityAsync(new IssueCapabilityRequest
    {
        IssuedTo = "security-auditor",
        Scope = "SELECT_DECRYPTED",
        TtlMinutes = 10,
        MaxUses = 2
    });
    Assert(decOk && decCap is not null, "Decrypted capability issuance should succeed.");
    var validDec = await store.ExecuteSecureQueryAsync(new SecureQueryRequest
    {
        CapabilityToken = decCap!.Token,
        Operation = "SELECT",
        TableName = "CloudUsers",
        FilterColumn = "username",
        FilterValue = "harshita.nag"
    });
    var decJson = JsonSerializer.Serialize(validDec);
    Assert(decJson.Contains("\"allowed\":true") && decJson.Contains("harshitanag26@gmail.com") && decJson.Contains("AWS KMS Root Key Alias"), "Decrypted capability must decrypt AES-256 fields.");

    // 5. Revoked capability is rejected
    Assert(await store.RevokeCapabilityAsync(maskedCap.CapabilityId), "Capability revoke should succeed.");
    var afterRevoke = await store.ExecuteSecureQueryAsync(new SecureQueryRequest
    {
        CapabilityToken = maskedCap.Token,
        Operation = "SELECT",
        TableName = "CloudUsers",
        FilterColumn = "username",
        FilterValue = "harshita.nag"
    });
    Assert(afterRevoke.ToString()!.Contains("allowed = False"), "Revoked capability must be denied.");

    Console.WriteLine("ALL SQL INJECTION LEAK DETECTOR TESTS PASSED (5/5).");
}
finally
{
    if (Directory.Exists(tempDir))
        Directory.Delete(tempDir, true);
}
