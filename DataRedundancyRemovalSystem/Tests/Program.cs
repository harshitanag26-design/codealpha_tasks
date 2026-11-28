using DataRedundancyRemovalSystem.Models;
using DataRedundancyRemovalSystem.Services;

var tempDir = Path.Combine(Path.GetTempPath(), "CloudDedupeTests_" + Guid.NewGuid().ToString("N"));
try
{
    var validator = new SimilarityAndValidationService();
    var db = new CloudDatabaseService(tempDir, validator);

    void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception($"ASSERTION FAILED: {message}");
    }

    // 1. Seeded baseline count
    var initial = await db.GetRecordsAsync();
    Assert(initial.Count == 3, $"Expected 3 seeded records, got {initial.Count}");

    // 2. Validation rejects invalid email and short phone
    var invalid = await db.IngestAsync(new IngestionRequest
    {
        FullName = "A",
        Email = "bad-email",
        Phone = "123",
        Department = "",
        DataPayload = "hi"
    });
    Assert(!invalid.Success && invalid.ValidationErrors.Count >= 4, "Validation should reject invalid fields.");

    // 3. Unique record is appended
    var uniqueRes = await db.IngestAsync(new IngestionRequest
    {
        FullName = "Neha Deshmukh",
        Email = "neha.deshmukh@cloudscale.io",
        Phone = "+91 9823456789",
        Department = "Serverless Compute",
        Category = "Cluster Node",
        DataPayload = "AWS Lambda event-driven image pipeline concurrency reserve 150"
    });
    Assert(uniqueRes.Success && uniqueRes.AppendedToDatabase, "Unique record should append.");
    Assert(uniqueRes.Classification == ClassificationTypes.UniqueVerified, $"Expected Unique & Verified, got {uniqueRes.Classification}");

    // 4. Redundant duplicate (alias + formatting differences) is blocked
    var dupRes = await db.IngestAsync(new IngestionRequest
    {
        FullName = "  neha   deshmukh ",
        Email = "NEHA.DESHMUKH+test@cloudscale.io",
        Phone = "9823456789",
        Department = "Serverless Compute",
        Category = "Cluster Node",
        DataPayload = "AWS Lambda event-driven image pipeline concurrency reserve 150"
    });
    Assert(dupRes.Success && !dupRes.AppendedToDatabase, "Redundant duplicate must be blocked.");
    Assert(dupRes.Classification == ClassificationTypes.Redundant, $"Expected Redundant, got {dupRes.Classification}");

    // 5. False positive (same name, distinct email/phone/payload) is classified False Positive & appended
    var fpRes = await db.IngestAsync(new IngestionRequest
    {
        FullName = "Harshita Nag",
        Email = "harshita.sec@enterprise.org",
        Phone = "+91 9001122334",
        Department = "Security Operations",
        Category = "Audit Policy",
        DataPayload = "SOC2 automated KMS key rotation verification policy for eu-central-1"
    });
    Assert(fpRes.Success && fpRes.AppendedToDatabase, "False positive must be rescued and appended.");
    Assert(fpRes.Classification == ClassificationTypes.FalsePositive, $"Expected False Positive, got {fpRes.Classification}");

    // 6. Edit cannot introduce duplicate, valid edit succeeds
    var targetId = uniqueRes.Record!.Id;
    var badUpdate = await db.UpdateRecordAsync(targetId, new IngestionRequest
    {
        FullName = "Harshita Nag",
        Email = "harshita.nag@cloudops.io",
        Phone = "+91 9876543210",
        Department = "Cloud Infrastructure",
        Category = "IAM Account",
        DataPayload = "Primary AWS IAM Administrator provisioning key for ap-south-1 cluster"
    });
    Assert(!badUpdate.AppendedToDatabase && badUpdate.Classification == ClassificationTypes.Redundant, "Edit creating duplicate must be rejected.");

    var goodUpdate = await db.UpdateRecordAsync(targetId, new IngestionRequest
    {
        FullName = "Neha Deshmukh",
        Email = "neha.deshmukh@cloudscale.io",
        Phone = "+91 9823456789",
        Department = "Serverless Compute",
        Category = "Cluster Node",
        DataPayload = "AWS Lambda concurrency reserve 300 updated production rule"
    });
    Assert(goodUpdate.Success && goodUpdate.AppendedToDatabase, "Valid update should succeed.");

    // 7. Persistence across service reload
    var reloadedDb = new CloudDatabaseService(tempDir, validator);
    var reloadedRecords = await reloadedDb.GetRecordsAsync();
    Assert(reloadedRecords.Count == 5, $"Expected 5 persisted records after reload, got {reloadedRecords.Count}");

    // 8. Delete & Legacy Scan
    var deleted = await reloadedDb.DeleteRecordAsync(targetId);
    Assert(deleted, "Delete should remove existing record.");

    var scan = await reloadedDb.RunLegacyDatasetAuditAsync();
    Assert(scan.ScannedCount == 4 && scan.RedundantRemovedCount == 2, $"Unexpected legacy scan stats: scanned={scan.ScannedCount}, removed={scan.RedundantRemovedCount}");

    Console.WriteLine("ALL DATA REDUNDANCY REMOVAL TESTS PASSED (8/8).");
}
finally
{
    if (Directory.Exists(tempDir))
        Directory.Delete(tempDir, true);
}
