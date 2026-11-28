using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CloudBusPassSystem.Models;

namespace CloudBusPassSystem.Services;

public partial class BusPassStorageService
{
    private readonly string _dataDir;
    private readonly string _passesPath;
    private readonly string _eventsPath;
    private readonly byte[] _hmacSecret;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex EmailRegex();

    private static readonly List<BusRoute> Routes = new()
    {
        new() { RouteId = "RT-101", RouteCode = "EXP-101", Origin = "Central Metro Hub", Destination = "Tech Park Phase 2", DistanceKm = 18.5, BaseSingleFareInr = 40m, DurationMinutes = 35 },
        new() { RouteId = "RT-204", RouteCode = "AIR-204", Origin = "City Terminal", Destination = "International Airport", DistanceKm = 32.0, BaseSingleFareInr = 120m, DurationMinutes = 55 },
        new() { RouteId = "RT-309", RouteCode = "UNI-309", Origin = "North Campus", Destination = "Innovation District", DistanceKm = 12.0, BaseSingleFareInr = 30m, DurationMinutes = 25 },
        new() { RouteId = "RT-412", RouteCode = "CIR-412", Origin = "East Ring Corridor", Destination = "West Business Bay", DistanceKm = 24.0, BaseSingleFareInr = 60m, DurationMinutes = 45 }
    };

    private static readonly Dictionary<string, (string Label, decimal Multiplier, int ValidDays, int RidesPerUnit)> TierRules = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SingleRide"] = ("Single Ride Ticket", 1.0m, 1, 1),
        ["DailyPass"] = ("24-Hour Unlimited Pass", 2.2m, 1, 6),
        ["WeeklyPass"] = ("7-Day Commuter Pass", 10.5m, 7, 20),
        ["MonthlyCommuter"] = ("30-Day Monthly Pass (20% Saver)", 36.0m, 30, 60),
        ["StudentMonthly"] = ("30-Day Student Pass (35% Concession)", 26.0m, 30, 60)
    };

    private List<BusPass> _passes = new();
    private List<string> _securityAlerts = new();

    public BusPassStorageService(IWebHostEnvironment env)
        : this(Path.Combine(env.ContentRootPath, "App_Data"))
    {
    }

    public BusPassStorageService(string dataDirectory)
    {
        _dataDir = dataDirectory;
        Directory.CreateDirectory(_dataDir);
        _passesPath = Path.Combine(_dataDir, "bus_passes.json");
        _eventsPath = Path.Combine(_dataDir, "security_alerts.json");

        var keyPath = Path.Combine(_dataDir, "pass_hmac.key");
        if (File.Exists(keyPath))
        {
            _hmacSecret = Convert.FromBase64String(File.ReadAllText(keyPath).Trim());
        }
        else
        {
            _hmacSecret = RandomNumberGenerator.GetBytes(32);
            File.WriteAllText(keyPath, Convert.ToBase64String(_hmacSecret));
        }

        LoadOrSeed();
    }

    private void LoadOrSeed()
    {
        if (File.Exists(_passesPath) && File.Exists(_eventsPath))
        {
            _passes = JsonSerializer.Deserialize<List<BusPass>>(File.ReadAllText(_passesPath), JsonOpts) ?? new();
            _securityAlerts = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_eventsPath), JsonOpts) ?? new();
            return;
        }

        SeedInitialPasses();
    }

    private void SeedInitialPasses()
    {
        _passes.Clear();
        _securityAlerts.Clear();

        var demo = CreateSignedPass(
            new BookPassRequest
            {
                PassengerName = "Harshita Nag",
                PassengerEmail = "harshitanag26@gmail.com",
                PassengerPhone = "+91 9876543210",
                IdLast4 = "7195",
                RouteId = "RT-101",
                PassTier = "MonthlyCommuter",
                Quantity = 1
            },
            Routes[0],
            "cloud-node-01");

        _passes.Add(demo);
        Persist();
    }

    private void Persist()
    {
        File.WriteAllText(_passesPath, JsonSerializer.Serialize(_passes, JsonOpts));
        File.WriteAllText(_eventsPath, JsonSerializer.Serialize(_securityAlerts.Take(100).ToList(), JsonOpts));
    }

    public IReadOnlyList<BusRoute> GetRoutes() => Routes;

    public (bool Valid, List<string> Errors, decimal UnitFare, decimal TotalFare, BusRoute? Route) CalculateAuthoritativePricing(BookPassRequest req)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(req.PassengerName) || req.PassengerName.Trim().Length < 2)
            errors.Add("Passenger Name is required.");
        if (string.IsNullOrWhiteSpace(req.PassengerEmail) || !EmailRegex().IsMatch(req.PassengerEmail.Trim()))
            errors.Add("Valid Passenger Email is required.");
        if (string.IsNullOrWhiteSpace(req.PassengerPhone) || req.PassengerPhone.Count(char.IsDigit) < 10)
            errors.Add("Phone number must contain at least 10 digits.");
        if (string.IsNullOrWhiteSpace(req.IdLast4) || req.IdLast4.Trim().Length != 4 || !req.IdLast4.Trim().All(char.IsLetterOrDigit))
            errors.Add("ID Verification Last 4 characters are required (anti-theft binding).");
        if (req.Quantity < 1 || req.Quantity > 10)
            errors.Add("Quantity must be between 1 and 10.");

        var route = Routes.FirstOrDefault(r => r.RouteId.Equals(req.RouteId, StringComparison.OrdinalIgnoreCase));
        if (route is null)
            errors.Add("Valid Bus Route selection is required.");

        if (!TierRules.TryGetValue(req.PassTier ?? string.Empty, out var rule))
            errors.Add("Valid Pass Tier is required.");

        if (errors.Count > 0 || route is null)
            return (false, errors, 0m, 0m, route);

        var unit = Math.Round(route.BaseSingleFareInr * rule.Multiplier, 2);
        var total = Math.Round(unit * req.Quantity, 2);
        return (true, errors, unit, total, route);
    }

    private string ComputePassSignature(BusPass pass)
    {
        var payload = $"{pass.PassId}|{pass.TicketCode}|{pass.PassengerEmail.ToLowerInvariant()}|{pass.IdLast4.ToUpperInvariant()}|{pass.RouteId}|{pass.TotalFareInr:F2}|{pass.ExpiresAtUtc:O}";
        var sig = HMACSHA256.HashData(_hmacSecret, Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(sig).ToLowerInvariant();
    }

    private BusPass CreateSignedPass(BookPassRequest req, BusRoute route, string nodeId)
    {
        var rule = TierRules[req.PassTier];
        var unit = Math.Round(route.BaseSingleFareInr * rule.Multiplier, 2);
        var total = Math.Round(unit * req.Quantity, 2);
        var now = DateTime.UtcNow;

        var pass = new BusPass
        {
            PassId = $"BP-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            TicketCode = $"TKT-{RandomNumberGenerator.GetInt32(100000, 999999)}",
            PassengerName = req.PassengerName.Trim(),
            PassengerEmail = req.PassengerEmail.Trim(),
            PassengerPhone = req.PassengerPhone.Trim(),
            IdLast4 = req.IdLast4.Trim().ToUpperInvariant(),
            RouteId = route.RouteId,
            RouteLabel = $"{route.RouteCode}: {route.Origin} -> {route.Destination}",
            PassTier = req.PassTier,
            Quantity = req.Quantity,
            UnitFareInr = unit,
            TotalFareInr = total,
            MaxRides = rule.RidesPerUnit * req.Quantity,
            RemainingRides = rule.RidesPerUnit * req.Quantity,
            Status = "Active",
            IssuedByNodeId = nodeId,
            IssuedAtUtc = now,
            ExpiresAtUtc = now.AddDays(rule.ValidDays)
        };
        pass.HmacSignature = ComputePassSignature(pass);
        return pass;
    }

    public async Task<(bool Ok, List<string> Errors, bool PriceTamperingBlocked, BusPass? Pass)> BookPassAsync(BookPassRequest req, string nodeId, bool persistToDisk = true)
    {
        var (valid, errors, _, authoritativeTotal, route) = CalculateAuthoritativePricing(req);
        if (!valid || route is null)
            return (false, errors, false, null);

        await _lock.WaitAsync();
        try
        {
            if (req.ClientAttemptedTotalInr.HasValue && req.ClientAttemptedTotalInr.Value != authoritativeTotal)
            {
                var alert = $"[{DateTime.UtcNow:HH:mm:ss} UTC] PRICE TAMPERING BLOCKED on {nodeId}: client submitted INR {req.ClientAttemptedTotalInr.Value:F2}, authoritative server fare is INR {authoritativeTotal:F2}.";
                _securityAlerts.Insert(0, alert);
                if (persistToDisk) Persist();
                return (false, new List<string> { $"Incorrect pricing rejected: server-verified fare is INR {authoritativeTotal:F2}, not INR {req.ClientAttemptedTotalInr.Value:F2}." }, true, null);
            }

            var pass = CreateSignedPass(req, route, nodeId);
            _passes.Insert(0, pass);
            if (persistToDisk) Persist();
            return (true, new List<string>(), false, pass);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<(bool Valid, string Reason, BusPass? Pass)> VerifyAndBoardAsync(VerifyPassRequest req)
    {
        await _lock.WaitAsync();
        try
        {
            var pass = _passes.FirstOrDefault(p =>
                p.PassId.Equals(req.PassId?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                p.TicketCode.Equals(req.TicketCode?.Trim(), StringComparison.OrdinalIgnoreCase));

            if (pass is null)
            {
                _securityAlerts.Insert(0, $"[{DateTime.UtcNow:HH:mm:ss} UTC] ANTI-THEFT ALERT: Invalid or unknown pass/ticket code '{req.PassId}/{req.TicketCode}'.");
                Persist();
                return (false, "Pass not found or Ticket Code mismatch.", null);
            }

            var expectedSig = ComputePassSignature(pass);
            var sigToCheck = string.IsNullOrWhiteSpace(req.ProvidedSignature) ? pass.HmacSignature : req.ProvidedSignature.Trim();
            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(expectedSig),
                    Encoding.UTF8.GetBytes(sigToCheck.ToLowerInvariant())))
            {
                _securityAlerts.Insert(0, $"[{DateTime.UtcNow:HH:mm:ss} UTC] FORGERY BLOCKED on {pass.PassId}: HMAC-SHA256 signature mismatch.");
                Persist();
                return (false, "Forgery detected: HMAC-SHA256 cryptographic signature mismatch!", pass);
            }

            if (!pass.IdLast4.Equals(req.IdLast4?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                _securityAlerts.Insert(0, $"[{DateTime.UtcNow:HH:mm:ss} UTC] THEFT PREVENTION on {pass.PassId}: Passenger ID binding mismatch.");
                Persist();
                return (false, "Anti-theft check failed: Passenger ID Last-4 does not match pass owner.", pass);
            }

            if (pass.Status == "Revoked")
                return (false, "This pass was revoked (re-issued due to loss/theft). Use the newly issued pass.", pass);

            if (pass.ExpiresAtUtc < DateTime.UtcNow)
            {
                pass.Status = "Expired";
                Persist();
                return (false, "Pass has expired.", pass);
            }

            if (pass.RemainingRides <= 0)
            {
                pass.Status = "Used";
                Persist();
                return (false, "No rides remaining — duplicate/cloned boarding rejected.", pass);
            }

            pass.RemainingRides--;
            pass.LastValidatedAtUtc = DateTime.UtcNow;
            if (pass.RemainingRides == 0)
                pass.Status = "Used";

            Persist();
            return (true, $"Boarding approved! Remaining rides: {pass.RemainingRides}/{pass.MaxRides}.", pass);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<(bool Ok, string Message, BusPass? NewPass)> ReissueLostOrStolenPassAsync(string passId)
    {
        await _lock.WaitAsync();
        try
        {
            var oldPass = _passes.FirstOrDefault(p => p.PassId.Equals(passId, StringComparison.OrdinalIgnoreCase));
            if (oldPass is null) return (false, $"Pass {passId} not found.", null);
            if (oldPass.Status is "Revoked" or "Used")
                return (false, $"Pass {passId} cannot be re-issued because its status is '{oldPass.Status}'.", null);

            oldPass.Status = "Revoked";
            var fresh = new BusPass
            {
                PassId = $"BP-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TicketCode = $"TKT-{RandomNumberGenerator.GetInt32(100000, 999999)}",
                PassengerName = oldPass.PassengerName,
                PassengerEmail = oldPass.PassengerEmail,
                PassengerPhone = oldPass.PassengerPhone,
                IdLast4 = oldPass.IdLast4,
                RouteId = oldPass.RouteId,
                RouteLabel = oldPass.RouteLabel,
                PassTier = oldPass.PassTier,
                Quantity = oldPass.Quantity,
                UnitFareInr = oldPass.UnitFareInr,
                TotalFareInr = oldPass.TotalFareInr,
                MaxRides = oldPass.MaxRides,
                RemainingRides = oldPass.RemainingRides,
                Status = "Active",
                IssuedByNodeId = "cloud-recovery-service",
                IssuedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = oldPass.ExpiresAtUtc
            };
            fresh.HmacSignature = ComputePassSignature(fresh);
            _passes.Insert(0, fresh);
            _securityAlerts.Insert(0, $"[{DateTime.UtcNow:HH:mm:ss} UTC] PASS RECOVERY: Revoked lost/stolen {oldPass.PassId} and re-issued {fresh.PassId} with {fresh.RemainingRides} rides.");
            Persist();
            return (true, $"Old pass {oldPass.PassId} revoked. New pass {fresh.PassId} issued safely.", fresh);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<BusPass>> SearchPassesAsync(string? query = null)
    {
        await _lock.WaitAsync();
        try
        {
            IEnumerable<BusPass> items = _passes;
            if (!string.IsNullOrWhiteSpace(query))
            {
                var q = query.Trim();
                items = items.Where(p =>
                    p.PassId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    p.TicketCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    p.PassengerName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    p.PassengerEmail.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    p.PassengerPhone.Contains(q, StringComparison.OrdinalIgnoreCase));
            }
            return items.ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> DeletePassAsync(string passId)
    {
        await _lock.WaitAsync();
        try
        {
            var p = _passes.FirstOrDefault(x => x.PassId.Equals(passId, StringComparison.OrdinalIgnoreCase));
            if (p is null) return false;
            _passes.Remove(p);
            Persist();
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<string>> GetSecurityAlertsAsync()
    {
        await _lock.WaitAsync();
        try { return _securityAlerts.ToList(); }
        finally { _lock.Release(); }
    }

    public async Task FlushAsync()
    {
        await _lock.WaitAsync();
        try { Persist(); }
        finally { _lock.Release(); }
    }

    public async Task ResetDemoAsync()
    {
        await _lock.WaitAsync();
        try { SeedInitialPasses(); }
        finally { _lock.Release(); }
    }
}
