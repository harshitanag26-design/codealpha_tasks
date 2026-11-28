using CloudBusPassSystem.Models;
using CloudBusPassSystem.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<CloudAutoScalerService>();
builder.Services.AddSingleton<BusPassStorageService>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", (CloudAutoScalerService scaler) =>
{
    var snap = scaler.GetSnapshot();
    return Results.Ok(new
    {
        status = "healthy",
        service = "Cloud-Based Bus Pass System",
        activeNodes = snap.ActiveNodes,
        timestampUtc = DateTime.UtcNow
    });
});

app.MapGet("/api/routes", (BusPassStorageService store) => Results.Ok(store.GetRoutes()));

app.MapGet("/api/pricing/quote", (string routeId, string passTier, int quantity, BusPassStorageService store) =>
{
    var quoteReq = new BookPassRequest
    {
        PassengerName = "Quote Preview",
        PassengerEmail = "quote@cloudtransit.io",
        PassengerPhone = "9876543210",
        IdLast4 = "0000",
        RouteId = routeId,
        PassTier = passTier,
        Quantity = Math.Max(1, quantity)
    };
    var (valid, errors, unit, total, route) = store.CalculateAuthoritativePricing(quoteReq);
    return valid
        ? Results.Ok(new { routeId, routeCode = route!.RouteCode, passTier, quantity, unitFareInr = unit, totalFareInr = total })
        : Results.BadRequest(new { errors });
});

app.MapGet("/api/passes", async (string? q, BusPassStorageService store) =>
    Results.Ok(await store.SearchPassesAsync(q)));

app.MapPost("/api/passes/book", async (BookPassRequest req, BusPassStorageService store, CloudAutoScalerService scaler) =>
{
    var (res, nodeId, latencyMs) = await scaler.ExecuteOnBalancedNodeAsync(
        node => store.BookPassAsync(req, node));

    if (!res.Ok)
        return Results.BadRequest(new { success = false, priceTamperingBlocked = res.PriceTamperingBlocked, errors = res.Errors, handledByNode = nodeId, latencyMs });

    return Results.Ok(new { success = true, pass = res.Pass, handledByNode = nodeId, latencyMs });
});

app.MapPost("/api/passes/verify", async (VerifyPassRequest req, BusPassStorageService store, CloudAutoScalerService scaler) =>
{
    var (res, nodeId, latencyMs) = await scaler.ExecuteOnBalancedNodeAsync(
        _ => store.VerifyAndBoardAsync(req));

    return Results.Ok(new { valid = res.Valid, reason = res.Reason, pass = res.Pass, handledByNode = nodeId, latencyMs });
});

app.MapPost("/api/passes/{passId}/reissue", async (string passId, BusPassStorageService store) =>
{
    var (ok, msg, newPass) = await store.ReissueLostOrStolenPassAsync(passId);
    return ok ? Results.Ok(new { success = true, message = msg, pass = newPass }) : Results.BadRequest(new { success = false, message = msg });
});

app.MapDelete("/api/passes/{passId}", async (string passId, BusPassStorageService store) =>
{
    var deleted = await store.DeletePassAsync(passId);
    return deleted ? Results.Ok(new { deleted = true, passId }) : Results.NotFound(new { message = $"Pass {passId} not found." });
});

app.MapGet("/api/cluster/status", (CloudAutoScalerService scaler) => Results.Ok(scaler.GetSnapshot()));

app.MapPost("/api/cluster/scale-in", (CloudAutoScalerService scaler) =>
{
    var removed = scaler.ScaleDownIdleNodes();
    return Results.Ok(new { scaledDownNodes = removed, cluster = scaler.GetSnapshot() });
});

app.MapPost("/api/cluster/simulate-burst", async (TrafficBurstRequest req, BusPassStorageService store, CloudAutoScalerService scaler) =>
{
    int count = Math.Clamp(req.ConcurrentRequests, 5, 150);
    int peakNodes = scaler.GetSnapshot().ActiveNodes;
    int succeeded = 0;

    var tasks = Enumerable.Range(1, count).Select(async i =>
    {
        var (res, nodeId, _) = await scaler.ExecuteOnBalancedNodeAsync(async node =>
        {
            await Task.Delay(18); // Simulate concurrent cloud transaction processing
            return await store.BookPassAsync(new BookPassRequest
            {
                PassengerName = $"Burst Commuter {i}",
                PassengerEmail = $"commuter{i}@cloudtransit.io",
                PassengerPhone = $"98000{i:D5}",
                IdLast4 = $"{1000 + (i % 9000)}",
                RouteId = "RT-101",
                PassTier = "SingleRide",
                Quantity = 1
            }, node, persistToDisk: false);
        });
        if (res.Ok) Interlocked.Increment(ref succeeded);
        int currNodes = scaler.GetSnapshot().ActiveNodes;
        if (currNodes > peakNodes) peakNodes = currNodes;
    });

    await Task.WhenAll(tasks);
    await store.FlushAsync();

    return Results.Ok(new
    {
        requestedConcurrency = count,
        succeededRequests = succeeded,
        zeroDropped = succeeded == count,
        peakProvisionedNodes = peakNodes,
        cluster = scaler.GetSnapshot()
    });
});

app.MapGet("/api/security/alerts", async (BusPassStorageService store) =>
    Results.Ok(await store.GetSecurityAlertsAsync()));

app.MapPost("/api/reset", async (BusPassStorageService store, CloudAutoScalerService scaler) =>
{
    await store.ResetDemoAsync();
    scaler.ScaleDownIdleNodes();
    return Results.Ok(new { reset = true });
});

app.Run();

public partial class Program { }
