namespace CloudBusPassSystem.Models;

public class BusRoute
{
    public string RouteId { get; set; } = string.Empty;
    public string RouteCode { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public double DistanceKm { get; set; }
    public decimal BaseSingleFareInr { get; set; }
    public int DurationMinutes { get; set; }
}

public class BookPassRequest
{
    public string PassengerName { get; set; } = string.Empty;
    public string PassengerEmail { get; set; } = string.Empty;
    public string PassengerPhone { get; set; } = string.Empty;
    public string IdLast4 { get; set; } = string.Empty;
    public string RouteId { get; set; } = string.Empty;
    public string PassTier { get; set; } = "DailyPass";
    public int Quantity { get; set; } = 1;
    public decimal? ClientAttemptedTotalInr { get; set; }
}

public class BusPass
{
    public string PassId { get; set; } = string.Empty;
    public string TicketCode { get; set; } = string.Empty;
    public string PassengerName { get; set; } = string.Empty;
    public string PassengerEmail { get; set; } = string.Empty;
    public string PassengerPhone { get; set; } = string.Empty;
    public string IdLast4 { get; set; } = string.Empty;
    public string RouteId { get; set; } = string.Empty;
    public string RouteLabel { get; set; } = string.Empty;
    public string PassTier { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitFareInr { get; set; }
    public decimal TotalFareInr { get; set; }
    public int MaxRides { get; set; }
    public int RemainingRides { get; set; }
    public string Status { get; set; } = "Active";
    public string HmacSignature { get; set; } = string.Empty;
    public string IssuedByNodeId { get; set; } = string.Empty;
    public DateTime IssuedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? LastValidatedAtUtc { get; set; }
}

public class VerifyPassRequest
{
    public string PassId { get; set; } = string.Empty;
    public string TicketCode { get; set; } = string.Empty;
    public string IdLast4 { get; set; } = string.Empty;
    public string? ProvidedSignature { get; set; }
}

public class CloudServerNode
{
    public string NodeId { get; set; } = string.Empty;
    public string AvailabilityZone { get; set; } = string.Empty;
    public string Status { get; set; } = "Healthy";
    public int ActiveConnections { get; set; }
    public long HandledRequests { get; set; }
    public double CpuPercent { get; set; }
    public double MemoryPercent { get; set; }
    public DateTime ProvisionedAtUtc { get; set; }
}

public class ScalingEvent
{
    public string EventId { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; }
    public string Action { get; set; } = string.Empty;
    public string NodeId { get; set; } = string.Empty;
    public int ClusterSizeAfter { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public class ClusterSnapshot
{
    public int ActiveNodes { get; set; }
    public int MinNodes { get; set; }
    public int MaxNodes { get; set; }
    public long TotalHandledRequests { get; set; }
    public long FailedRequests { get; set; }
    public double AvgCpuPercent { get; set; }
    public double AvgLatencyMs { get; set; }
    public List<CloudServerNode> Nodes { get; set; } = new();
    public List<ScalingEvent> ScalingEvents { get; set; } = new();
}

public class TrafficBurstRequest
{
    public int ConcurrentRequests { get; set; } = 60;
}
