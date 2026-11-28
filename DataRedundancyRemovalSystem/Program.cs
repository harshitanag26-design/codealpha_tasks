using DataRedundancyRemovalSystem.Models;
using DataRedundancyRemovalSystem.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<SimilarityAndValidationService>();
builder.Services.AddSingleton<CloudDatabaseService>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "healthy",
    service = "Data Redundancy Removal System",
    timestampUtc = DateTime.UtcNow
}));

app.MapGet("/api/metrics", async (CloudDatabaseService db) =>
    Results.Ok(await db.GetMetricsAsync()));

app.MapGet("/api/records", async (string? search, string? category, CloudDatabaseService db) =>
    Results.Ok(await db.GetRecordsAsync(search, category)));

app.MapGet("/api/audit", async (CloudDatabaseService db) =>
    Results.Ok(await db.GetAuditLogsAsync()));

app.MapPost("/api/records", async (IngestionRequest request, CloudDatabaseService db) =>
{
    var result = await db.IngestAsync(request);
    if (!result.Success)
        return Results.BadRequest(result);

    return Results.Ok(result);
});

app.MapPost("/api/records/batch", async (BatchIngestionRequest batch, CloudDatabaseService db) =>
{
    if (batch.Records is null || batch.Records.Count == 0)
        return Results.BadRequest(new { message = "At least one record is required for batch ingestion." });

    var results = await db.IngestBatchAsync(batch.Records);
    return Results.Ok(new
    {
        processed = results.Count,
        appended = results.Count(r => r.AppendedToDatabase),
        blockedRedundant = results.Count(r => r.Classification == ClassificationTypes.Redundant),
        falsePositivesRescued = results.Count(r => r.Classification == ClassificationTypes.FalsePositive),
        results,
        metrics = await db.GetMetricsAsync()
    });
});

app.MapPut("/api/records/{id}", async (string id, IngestionRequest request, CloudDatabaseService db) =>
{
    var result = await db.UpdateRecordAsync(id, request);
    if (!result.Success && result.Classification == "Not Found")
        return Results.NotFound(result);
    if (!result.Success)
        return Results.BadRequest(result);

    return Results.Ok(result);
});

app.MapDelete("/api/records/{id}", async (string id, CloudDatabaseService db) =>
{
    var deleted = await db.DeleteRecordAsync(id);
    return deleted ? Results.Ok(new { deleted = true, id }) : Results.NotFound(new { message = $"Record {id} not found." });
});

app.MapPost("/api/audit/legacy-scan", async (BatchIngestionRequest? custom, CloudDatabaseService db) =>
{
    var customList = custom?.Records is { Count: > 0 } ? custom.Records : null;
    var scanResult = await db.RunLegacyDatasetAuditAsync(customList);
    return Results.Ok(scanResult);
});

app.MapPost("/api/reset", async (CloudDatabaseService db) =>
{
    await db.ResetDemoDataAsync();
    return Results.Ok(new { reset = true, metrics = await db.GetMetricsAsync() });
});

app.Run();

public partial class Program { }
