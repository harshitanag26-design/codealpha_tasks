using System.Diagnostics;
using CloudBusPassSystem.Models;

namespace CloudBusPassSystem.Services;

public class CloudAutoScalerService
{
    private readonly object _sync = new();
    private readonly List<CloudServerNode> _nodes = new();
    private readonly List<ScalingEvent> _scalingEvents = new();
    private readonly List<double> _latencySamples = new();
    private readonly string[] _zones = { "ap-south-1a", "ap-south-1b", "ap-south-1c" };

    private int _nextNodeNum = 1;
    private long _totalHandled;
    private long _failedRequests;

    public int MinNodes { get; } = 2;
    public int MaxNodes { get; } = 10;

    public CloudAutoScalerService()
    {
        for (int i = 0; i < MinNodes; i++)
            AddNodeInternal("Initial cloud cluster baseline");
    }

    private CloudServerNode AddNodeInternal(string reason)
    {
        var num = _nextNodeNum++;
        var node = new CloudServerNode
        {
            NodeId = $"cloud-node-{num:D2}",
            AvailabilityZone = _zones[(num - 1) % _zones.Length],
            Status = "Healthy",
            ActiveConnections = 0,
            HandledRequests = 0,
            CpuPercent = 14.0,
            MemoryPercent = 28.0,
            ProvisionedAtUtc = DateTime.UtcNow
        };
        _nodes.Add(node);
        _scalingEvents.Insert(0, new ScalingEvent
        {
            EventId = $"SCL-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}",
            TimestampUtc = DateTime.UtcNow,
            Action = "SCALE_OUT",
            NodeId = node.NodeId,
            ClusterSizeAfter = _nodes.Count,
            Reason = reason
        });
        if (_scalingEvents.Count > 50) _scalingEvents.RemoveAt(_scalingEvents.Count - 1);
        return node;
    }

    public async Task<(T Result, string NodeId, double LatencyMs)> ExecuteOnBalancedNodeAsync<T>(Func<string, Task<T>> operation)
    {
        var sw = Stopwatch.StartNew();
        CloudServerNode target;

        lock (_sync)
        {
            // Dynamic auto-scaling check: if average active connections per node >= 4 or CPU >= 70%, provision a new server node
            double avgConn = _nodes.Average(n => n.ActiveConnections);
            double avgCpu = _nodes.Average(n => n.CpuPercent);
            if ((avgConn >= 3.5 || avgCpu >= 70.0) && _nodes.Count < MaxNodes)
            {
                AddNodeInternal($"High traffic detected (avg {avgConn:F1} conn/node, CPU {avgCpu:F0}%) -> provisioned new server.");
            }

            target = _nodes.OrderBy(n => n.ActiveConnections).ThenBy(n => n.CpuPercent).First();
            target.ActiveConnections++;
            target.CpuPercent = Math.Min(98.0, Math.Round(15.0 + target.ActiveConnections * 14.5, 1));
            target.MemoryPercent = Math.Min(92.0, Math.Round(28.0 + target.ActiveConnections * 6.0, 1));
        }

        try
        {
            var result = await operation(target.NodeId);
            sw.Stop();
            var ms = Math.Max(0.4, Math.Round(sw.Elapsed.TotalMilliseconds, 2));

            lock (_sync)
            {
                target.HandledRequests++;
                _totalHandled++;
                _latencySamples.Add(ms);
                if (_latencySamples.Count > 300) _latencySamples.RemoveAt(0);
            }

            return (result, target.NodeId, ms);
        }
        catch
        {
            lock (_sync) { _failedRequests++; }
            throw;
        }
        finally
        {
            lock (_sync)
            {
                target.ActiveConnections = Math.Max(0, target.ActiveConnections - 1);
                target.CpuPercent = Math.Max(12.0, Math.Round(15.0 + target.ActiveConnections * 14.5, 1));
                target.MemoryPercent = Math.Max(24.0, Math.Round(28.0 + target.ActiveConnections * 6.0, 1));
            }
        }
    }

    public int ScaleDownIdleNodes()
    {
        lock (_sync)
        {
            int removed = 0;
            while (_nodes.Count > MinNodes)
            {
                var idle = _nodes.LastOrDefault(n => n.ActiveConnections == 0);
                if (idle is null) break;
                _nodes.Remove(idle);
                removed++;
                _scalingEvents.Insert(0, new ScalingEvent
                {
                    EventId = $"SCL-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}",
                    TimestampUtc = DateTime.UtcNow,
                    Action = "SCALE_IN",
                    NodeId = idle.NodeId,
                    ClusterSizeAfter = _nodes.Count,
                    Reason = "Traffic cooled down -> reclaimed idle cloud node to optimize cost."
                });
            }
            return removed;
        }
    }

    public ClusterSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return new ClusterSnapshot
            {
                ActiveNodes = _nodes.Count,
                MinNodes = MinNodes,
                MaxNodes = MaxNodes,
                TotalHandledRequests = _totalHandled,
                FailedRequests = _failedRequests,
                AvgCpuPercent = _nodes.Count == 0 ? 0 : Math.Round(_nodes.Average(n => n.CpuPercent), 1),
                AvgLatencyMs = _latencySamples.Count == 0 ? 0 : Math.Round(_latencySamples.Average(), 2),
                Nodes = _nodes.Select(n => new CloudServerNode
                {
                    NodeId = n.NodeId,
                    AvailabilityZone = n.AvailabilityZone,
                    Status = n.Status,
                    ActiveConnections = n.ActiveConnections,
                    HandledRequests = n.HandledRequests,
                    CpuPercent = n.CpuPercent,
                    MemoryPercent = n.MemoryPercent,
                    ProvisionedAtUtc = n.ProvisionedAtUtc
                }).ToList(),
                ScalingEvents = _scalingEvents.ToList()
            };
        }
    }
}
