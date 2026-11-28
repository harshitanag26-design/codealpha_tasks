using CloudBusPassSystem.Models;
using CloudBusPassSystem.Services;

var tempDir = Path.Combine(Path.GetTempPath(), "CloudBusPassTests_" + Guid.NewGuid().ToString("N"));
try
{
    void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception($"ASSERTION FAILED: {msg}");
    }

    var store = new BusPassStorageService(tempDir);
    var scaler = new CloudAutoScalerService();

    // 1. Authoritative pricing & tampering prevention
    var tampered = await store.BookPassAsync(new BookPassRequest
    {
        PassengerName = "Harshita Nag",
        PassengerEmail = "harshita@cloud.io",
        PassengerPhone = "9876543210",
        IdLast4 = "7195",
        RouteId = "RT-204",
        PassTier = "DailyPass",
        Quantity = 1,
        ClientAttemptedTotalInr = 1.00m
    }, "cloud-node-01");
    Assert(!tampered.Ok && tampered.PriceTamperingBlocked, "Tampered price must be blocked.");

    // 2. Legitimate Single Ride booking & HMAC verification
    var booked = await store.BookPassAsync(new BookPassRequest
    {
        PassengerName = "Aarav Sharma",
        PassengerEmail = "aarav@cloud.io",
        PassengerPhone = "9811223344",
        IdLast4 = "4411",
        RouteId = "RT-101",
        PassTier = "SingleRide",
        Quantity = 1
    }, "cloud-node-01");
    Assert(booked.Ok && booked.Pass is not null && booked.Pass.TotalFareInr == 40m, "Booking should compute authoritative INR 40 fare.");

    // 3. Anti-theft: wrong ID last 4 rejected
    var wrongId = await store.VerifyAndBoardAsync(new VerifyPassRequest
    {
        PassId = booked.Pass!.PassId,
        TicketCode = booked.Pass.TicketCode,
        IdLast4 = "9999"
    });
    Assert(!wrongId.Valid, "Wrong passenger ID must fail anti-theft verification.");

    // 4. Forgery detection: modified signature rejected
    var forged = await store.VerifyAndBoardAsync(new VerifyPassRequest
    {
        PassId = booked.Pass.PassId,
        TicketCode = booked.Pass.TicketCode,
        IdLast4 = "4411",
        ProvidedSignature = new string('a', 64)
    });
    Assert(!forged.Valid, "Forged HMAC signature must be rejected.");

    // 5. Valid boarding consumes single ride; second boarding is blocked (anti-cloning)
    var board1 = await store.VerifyAndBoardAsync(new VerifyPassRequest
    {
        PassId = booked.Pass.PassId,
        TicketCode = booked.Pass.TicketCode,
        IdLast4 = "4411"
    });
    Assert(board1.Valid && board1.Pass!.RemainingRides == 0, "First boarding should succeed and exhaust single ride.");

    var board2 = await store.VerifyAndBoardAsync(new VerifyPassRequest
    {
        PassId = booked.Pass.PassId,
        TicketCode = booked.Pass.TicketCode,
        IdLast4 = "4411"
    });
    Assert(!board2.Valid, "Reused single-ride ticket must be rejected.");

    // 6. Lost/stolen pass recovery & revocation
    var daily = await store.BookPassAsync(new BookPassRequest
    {
        PassengerName = "Priya Nair",
        PassengerEmail = "priya@cloud.io",
        PassengerPhone = "9765432109",
        IdLast4 = "8822",
        RouteId = "RT-101",
        PassTier = "DailyPass",
        Quantity = 1
    }, "cloud-node-02");
    Assert(daily.Ok && daily.Pass is not null, "Daily pass booking should succeed.");

    var reissue = await store.ReissueLostOrStolenPassAsync(daily.Pass!.PassId);
    Assert(reissue.Ok && reissue.NewPass is not null && reissue.NewPass.PassId != daily.Pass.PassId, "Re-issue must create new pass.");

    var oldCheck = await store.VerifyAndBoardAsync(new VerifyPassRequest
    {
        PassId = daily.Pass.PassId,
        TicketCode = daily.Pass.TicketCode,
        IdLast4 = "8822"
    });
    Assert(!oldCheck.Valid, "Revoked old pass must be rejected.");

    // 7. Dynamic auto-scaling under concurrent burst
    int peak = scaler.GetSnapshot().ActiveNodes;
    var burstTasks = Enumerable.Range(1, 50).Select(async i =>
    {
        await scaler.ExecuteOnBalancedNodeAsync(async _ =>
        {
            await Task.Delay(25);
            return i;
        });
        int curr = scaler.GetSnapshot().ActiveNodes;
        if (curr > peak) peak = curr;
    });
    await Task.WhenAll(burstTasks);
    Assert(peak > scaler.MinNodes, $"Expected dynamic scale-out above {scaler.MinNodes} nodes during burst, peak={peak}");
    var scaledIn = scaler.ScaleDownIdleNodes();
    Assert(scaledIn > 0 && scaler.GetSnapshot().ActiveNodes == scaler.MinNodes, "Scale-in should reclaim idle nodes back to MinNodes.");

    Console.WriteLine("ALL CLOUD BUS PASS SYSTEM TESTS PASSED (7/7).");
}
finally
{
    if (Directory.Exists(tempDir))
        Directory.Delete(tempDir, true);
}
