using SqlInjectionLeakDetector.Models;
using SqlInjectionLeakDetector.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<DoubleLayerSecurityService>();
builder.Services.AddSingleton<EncryptedCloudStore>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "healthy",
    service = "Detecting Data Leaks Using SQL Injection (Double-Layer AES-256 Cloud Vault)",
    timestampUtc = DateTime.UtcNow
}));

app.MapGet("/api/summary", async (EncryptedCloudStore store) =>
    Results.Ok(await store.GetSummaryAsync()));

app.MapGet("/api/users", async (EncryptedCloudStore store) =>
    Results.Ok(await store.GetRawCiphertextUsersAsync()));

app.MapPost("/api/users", async (CreateUserRequest req, EncryptedCloudStore store) =>
{
    var (ok, errors, user, inspection) = await store.CreateUserAsync(req);
    if (!ok)
        return Results.BadRequest(new { success = false, errors, inspection });

    return Results.Ok(new
    {
        success = true,
        user = new
        {
            user!.Id,
            user.Username,
            user.FullName,
            user.Department,
            user.Role,
            user.EncryptionAlgorithm
        },
        inspection
    });
});

app.MapDelete("/api/users/{id}", async (string id, EncryptedCloudStore store) =>
{
    var deleted = await store.DeleteUserAsync(id);
    return deleted ? Results.Ok(new { deleted = true, id }) : Results.NotFound(new { message = $"User {id} not found." });
});

app.MapGet("/api/capabilities", async (EncryptedCloudStore store) =>
    Results.Ok(await store.GetCapabilitiesAsync()));

app.MapPost("/api/capabilities", async (IssueCapabilityRequest req, EncryptedCloudStore store) =>
{
    var (ok, error, cap) = await store.IssueCapabilityAsync(req);
    return ok ? Results.Ok(cap) : Results.BadRequest(new { message = error });
});

app.MapPost("/api/capabilities/{capId}/revoke", async (string capId, EncryptedCloudStore store) =>
{
    var revoked = await store.RevokeCapabilityAsync(capId);
    return revoked ? Results.Ok(new { revoked = true, capId }) : Results.NotFound(new { message = $"Capability {capId} not found." });
});

app.MapPost("/api/query", async (SecureQueryRequest req, EncryptedCloudStore store) =>
    Results.Ok(await store.ExecuteSecureQueryAsync(req)));

app.MapPost("/api/security/simulate-sqli", async (SqliAttackSimulationRequest req, EncryptedCloudStore store) =>
    Results.Ok(await store.SimulateAttackAsync(req)));

app.MapGet("/api/security/events", async (EncryptedCloudStore store) =>
    Results.Ok(await store.GetSecurityEventsAsync()));

app.MapPost("/api/reset", async (EncryptedCloudStore store) =>
{
    await store.ResetDemoAsync();
    return Results.Ok(new { reset = true });
});

app.Run();

public partial class Program { }
