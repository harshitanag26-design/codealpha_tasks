using System.Diagnostics;
using System.Text.Json;
using DataRedundancyRemovalSystem.Models;

namespace DataRedundancyRemovalSystem.Services;

public class CloudDatabaseService
{
    private readonly string _dataDir;
    private readonly string _recordsPath;
    private readonly string _auditPath;
    private readonly string _statsPath;
    private readonly SimilarityAndValidationService _validator;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private List<CloudRecord> _records = new();
    private List<AuditLogEntry> _auditLogs = new();
    private PersistedCounters _counters = new();

    private sealed class PersistedCounters
    {
        public int TotalSubmissions { get; set; }
        public int UniqueAppendedCount { get; set; }
        public int RedundantBlockedCount { get; set; }
        public int FalsePositivesRescuedCount { get; set; }
        public List<double> LatencySamplesMs { get; set; } = new();
    }

    public CloudDatabaseService(IWebHostEnvironment env, SimilarityAndValidationService validator)
        : this(Path.Combine(env.ContentRootPath, "App_Data"), validator)
    {
    }

    public CloudDatabaseService(string dataDirectory, SimilarityAndValidationService validator)
    {
        _dataDir = dataDirectory;
        _validator = validator;
        Directory.CreateDirectory(_dataDir);
        _recordsPath = Path.Combine(_dataDir, "cloud_database.json");
        _auditPath = Path.Combine(_dataDir, "audit_log.json");
        _statsPath = Path.Combine(_dataDir, "metrics.json");
        LoadOrSeed();
    }

    private void LoadOrSeed()
    {
        if (File.Exists(_recordsPath) && File.Exists(_auditPath) && File.Exists(_statsPath))
        {
            _records = JsonSerializer.Deserialize<List<CloudRecord>>(File.ReadAllText(_recordsPath), JsonOptions) ?? new();
            _auditLogs = JsonSerializer.Deserialize<List<AuditLogEntry>>(File.ReadAllText(_auditPath), JsonOptions) ?? new();
            _counters = JsonSerializer.Deserialize<PersistedCounters>(File.ReadAllText(_statsPath), JsonOptions) ?? new();
            return;
        }

        SeedInitialData();
    }

    private void SeedInitialData()
    {
        _records.Clear();
        _auditLogs.Clear();
        _counters = new PersistedCounters();

        var seedItems = new List<IngestionRequest>
        {
            new()
            {
                FullName = "Harshita Nag",
                Email = "harshita.nag@cloudops.io",
                Phone = "+91 9876543210",
                Department = "Cloud Infrastructure",
                Category = "IAM Account",
                DataPayload = "Primary AWS IAM Administrator provisioning key for ap-south-1 cluster"
            },
            new()
            {
                FullName = "Aarav Mehta",
                Email = "aarav.mehta@cloudops.io",
                Phone = "+91 9811223344",
                Department = "Kubernetes Platform",
                Category = "Cluster Node",
                DataPayload = "EKS production worker node group autoscaling policy min 2 max 10"
            },
            new()
            {
                FullName = "Priya Verma",
                Email = "priya.verma@fintech.in",
                Phone = "+91 9765432109",
                Department = "Data Engineering",
                Category = "Storage Bucket",
                DataPayload = "S3 encrypted telemetry lakehouse bucket retention 365 days"
            }
        };

        foreach (var item in seedItems)
        {
            var fp = _validator.ComputeFingerprint(item);
            var rec = new CloudRecord
            {
                Id = $"REC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                FullName = item.FullName.Trim(),
                Email = item.Email.Trim(),
                Phone = item.Phone.Trim(),
                Department = item.Department.Trim(),
                Category = item.Category.Trim(),
                DataPayload = item.DataPayload.Trim(),
                Fingerprint = fp,
                Classification = ClassificationTypes.UniqueVerified,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            _records.Add(rec);
            _counters.TotalSubmissions++;
            _counters.UniqueAppendedCount++;
            _counters.LatencySamplesMs.Add(1.2);
            _auditLogs.Insert(0, new AuditLogEntry
            {
                Id = $"AUD-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                InputName = rec.FullName,
                InputEmail = rec.Email,
                Classification = ClassificationTypes.UniqueVerified,
                ConfidenceScore = 0.99,
                ActionTaken = "Appended to Cloud DB",
                Reason = "Initial verified cloud baseline entry."
            });
        }

        Persist();
    }

    private void Persist()
    {
        File.WriteAllText(_recordsPath, JsonSerializer.Serialize(_records, JsonOptions));
        File.WriteAllText(_auditPath, JsonSerializer.Serialize(_auditLogs.Take(200).ToList(), JsonOptions));
        File.WriteAllText(_statsPath, JsonSerializer.Serialize(_counters, JsonOptions));
    }

    public async Task<List<CloudRecord>> GetRecordsAsync(string? search = null, string? category = null)
    {
        await _lock.WaitAsync();
        try
        {
            IEnumerable<CloudRecord> query = _records;
            if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(r => r.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(r =>
                    r.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    r.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    r.Email.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    r.Department.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    r.DataPayload.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            return query.OrderByDescending(r => r.UpdatedAtUtc).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<AuditLogEntry>> GetAuditLogsAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return _auditLogs.ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<DatabaseMetrics> GetMetricsAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return BuildMetrics();
        }
        finally
        {
            _lock.Release();
        }
    }

    private DatabaseMetrics BuildMetrics()
    {
        int total = _counters.TotalSubmissions;
        int blocked = _counters.RedundantBlockedCount;
        int rescued = _counters.FalsePositivesRescuedCount;
        int unique = _counters.UniqueAppendedCount;
        double storageSaved = total == 0 ? 0 : Math.Round((double)blocked / total * 100.0, 1);
        double redundancyRate = total == 0 ? 0 : Math.Round((double)blocked / total * 100.0, 1);
        double accuracy = total == 0 ? 100.0 : Math.Round((double)(unique + blocked + rescued) / total * 100.0, 1);
        double avgLatency = _counters.LatencySamplesMs.Count == 0
            ? 0
            : Math.Round(_counters.LatencySamplesMs.Average(), 2);

        return new DatabaseMetrics
        {
            TotalSubmissions = total,
            UniqueAppendedCount = unique,
            RedundantBlockedCount = blocked,
            FalsePositivesRescuedCount = rescued,
            DatabaseRecordCount = _records.Count,
            StorageSavedPercent = storageSaved,
            AccuracyScorePercent = accuracy,
            RedundancyRatePercent = redundancyRate,
            AvgValidationLatencyMs = avgLatency
        };
    }

    public async Task<IngestionResult> IngestAsync(IngestionRequest request)
    {
        var sw = Stopwatch.StartNew();
        var errors = _validator.Validate(request);
        if (errors.Count > 0)
        {
            return new IngestionResult
            {
                Success = false,
                Classification = "Validation Failed",
                AppendedToDatabase = false,
                ValidationErrors = errors,
                Reason = string.Join(" ", errors)
            };
        }

        await _lock.WaitAsync();
        try
        {
            var assessment = _validator.Classify(request, _records);
            sw.Stop();
            var elapsedMs = Math.Max(0.2, Math.Round(sw.Elapsed.TotalMilliseconds, 2));

            _counters.TotalSubmissions++;
            _counters.LatencySamplesMs.Add(elapsedMs);
            if (_counters.LatencySamplesMs.Count > 500)
                _counters.LatencySamplesMs.RemoveAt(0);

            CloudRecord? created = null;
            string actionTaken;

            if (assessment.ShouldAppend)
            {
                created = new CloudRecord
                {
                    Id = $"REC-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                    FullName = request.FullName.Trim(),
                    Email = request.Email.Trim(),
                    Phone = request.Phone.Trim(),
                    Department = request.Department.Trim(),
                    Category = string.IsNullOrWhiteSpace(request.Category) ? "Customer" : request.Category.Trim(),
                    DataPayload = request.DataPayload.Trim(),
                    Fingerprint = assessment.CanonicalFingerprint,
                    Classification = assessment.Classification,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _records.Add(created);

                if (assessment.Classification == ClassificationTypes.FalsePositive)
                {
                    _counters.FalsePositivesRescuedCount++;
                    actionTaken = "Appended (False Positive Verified)";
                }
                else
                {
                    _counters.UniqueAppendedCount++;
                    actionTaken = "Appended to Cloud DB";
                }
            }
            else
            {
                _counters.RedundantBlockedCount++;
                actionTaken = "Blocked Duplicate";
            }

            _auditLogs.Insert(0, new AuditLogEntry
            {
                Id = $"AUD-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                InputName = request.FullName.Trim(),
                InputEmail = request.Email.Trim(),
                Classification = assessment.Classification,
                ConfidenceScore = assessment.ConfidenceScore,
                MatchedRecordId = assessment.MatchedRecordId,
                ActionTaken = actionTaken,
                Reason = assessment.Reason
            });

            Persist();

            return new IngestionResult
            {
                Success = true,
                Classification = assessment.Classification,
                AppendedToDatabase = assessment.ShouldAppend,
                ConfidenceScore = assessment.ConfidenceScore,
                MatchedRecordId = assessment.MatchedRecordId,
                MatchedFields = assessment.MatchedFields,
                Reason = assessment.Reason,
                Record = created,
                Metrics = BuildMetrics()
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<IngestionResult>> IngestBatchAsync(IEnumerable<IngestionRequest> items)
    {
        var results = new List<IngestionResult>();
        foreach (var item in items)
        {
            results.Add(await IngestAsync(item));
        }
        return results;
    }

    public async Task<IngestionResult> UpdateRecordAsync(string id, IngestionRequest request)
    {
        var errors = _validator.Validate(request);
        if (errors.Count > 0)
        {
            return new IngestionResult
            {
                Success = false,
                Classification = "Validation Failed",
                AppendedToDatabase = false,
                ValidationErrors = errors,
                Reason = string.Join(" ", errors)
            };
        }

        await _lock.WaitAsync();
        try
        {
            var existing = _records.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                return new IngestionResult
                {
                    Success = false,
                    Classification = "Not Found",
                    Reason = $"Record {id} not found."
                };
            }

            var otherRecords = _records.Where(r => !r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).ToList();
            var assessment = _validator.Classify(request, otherRecords);

            if (!assessment.ShouldAppend)
            {
                _auditLogs.Insert(0, new AuditLogEntry
                {
                    Id = $"AUD-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                    TimestampUtc = DateTime.UtcNow,
                    InputName = request.FullName.Trim(),
                    InputEmail = request.Email.Trim(),
                    Classification = ClassificationTypes.Redundant,
                    ConfidenceScore = assessment.ConfidenceScore,
                    MatchedRecordId = assessment.MatchedRecordId,
                    ActionTaken = $"Update Rejected ({id})",
                    Reason = $"Edit blocked because updated values duplicate {assessment.MatchedRecordId}."
                });
                Persist();

                return new IngestionResult
                {
                    Success = true,
                    Classification = ClassificationTypes.Redundant,
                    AppendedToDatabase = false,
                    ConfidenceScore = assessment.ConfidenceScore,
                    MatchedRecordId = assessment.MatchedRecordId,
                    MatchedFields = assessment.MatchedFields,
                    Reason = $"Update rejected: {assessment.Reason}",
                    Metrics = BuildMetrics()
                };
            }

            existing.FullName = request.FullName.Trim();
            existing.Email = request.Email.Trim();
            existing.Phone = request.Phone.Trim();
            existing.Department = request.Department.Trim();
            existing.Category = string.IsNullOrWhiteSpace(request.Category) ? existing.Category : request.Category.Trim();
            existing.DataPayload = request.DataPayload.Trim();
            existing.Fingerprint = assessment.CanonicalFingerprint;
            existing.Classification = assessment.Classification;
            existing.UpdatedAtUtc = DateTime.UtcNow;

            _auditLogs.Insert(0, new AuditLogEntry
            {
                Id = $"AUD-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                InputName = existing.FullName,
                InputEmail = existing.Email,
                Classification = assessment.Classification,
                ConfidenceScore = assessment.ConfidenceScore,
                MatchedRecordId = assessment.MatchedRecordId,
                ActionTaken = $"Updated ({existing.Id})",
                Reason = $"Record {existing.Id} re-validated and updated."
            });

            Persist();

            return new IngestionResult
            {
                Success = true,
                Classification = assessment.Classification,
                AppendedToDatabase = true,
                ConfidenceScore = assessment.ConfidenceScore,
                MatchedRecordId = assessment.MatchedRecordId,
                MatchedFields = assessment.MatchedFields,
                Reason = $"Record {existing.Id} updated and verified.",
                Record = existing,
                Metrics = BuildMetrics()
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> DeleteRecordAsync(string id)
    {
        await _lock.WaitAsync();
        try
        {
            var existing = _records.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (existing is null) return false;

            _records.Remove(existing);
            _auditLogs.Insert(0, new AuditLogEntry
            {
                Id = $"AUD-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                InputName = existing.FullName,
                InputEmail = existing.Email,
                Classification = "Removed",
                ConfidenceScore = 1.0,
                MatchedRecordId = existing.Id,
                ActionTaken = $"Deleted ({existing.Id})",
                Reason = "Manually deleted from cloud database."
            });
            Persist();
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<LegacyScanResult> RunLegacyDatasetAuditAsync(List<IngestionRequest>? customDataset = null)
    {
        var dataset = customDataset ?? new List<IngestionRequest>
        {
            new()
            {
                FullName = "  harshita   nag ",
                Email = "HARSHITA.NAG+backup@cloudops.io",
                Phone = "9876543210",
                Department = "Cloud Infrastructure",
                Category = "IAM Account",
                DataPayload = "Primary AWS IAM Administrator provisioning key for ap-south-1 cluster"
            },
            new()
            {
                FullName = "Harshita Nag",
                Email = "h.nag.devops@enterprise.org",
                Phone = "+91 9123456780",
                Department = "Security Operations",
                Category = "Audit Policy",
                DataPayload = "CloudTrail multi-region SIEM alert forwarding rule for SOC team"
            },
            new()
            {
                FullName = "Rohan Kulkarni",
                Email = "rohan.kulkarni@cloudops.io",
                Phone = "+91 9988776655",
                Department = "Database Reliability",
                Category = "Database Cluster",
                DataPayload = "PostgreSQL RDS read-replica failover automation in eu-west-1"
            },
            new()
            {
                FullName = "Rohan Kulkarni",
                Email = "rohan.kulkarni@cloudops.io",
                Phone = "9988776655",
                Department = "Database Reliability",
                Category = "Database Cluster",
                DataPayload = "PostgreSQL RDS read-replica failover automation in eu-west-1"
            }
        };

        var actions = new List<AuditLogEntry>();
        int unique = 0, fp = 0, removed = 0;

        foreach (var item in dataset)
        {
            var res = await IngestAsync(item);
            if (!res.Success) continue;

            if (res.Classification == ClassificationTypes.Redundant) removed++;
            else if (res.Classification == ClassificationTypes.FalsePositive) fp++;
            else unique++;

            actions.Add(new AuditLogEntry
            {
                Id = $"SCAN-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}",
                TimestampUtc = DateTime.UtcNow,
                InputName = item.FullName.Trim(),
                InputEmail = item.Email.Trim(),
                Classification = res.Classification,
                ConfidenceScore = res.ConfidenceScore,
                MatchedRecordId = res.MatchedRecordId,
                ActionTaken = res.AppendedToDatabase ? "Appended" : "Purged Redundancy",
                Reason = res.Reason
            });
        }

        return new LegacyScanResult
        {
            ScannedCount = dataset.Count,
            KeptUniqueCount = unique,
            FalsePositivesPreservedCount = fp,
            RedundantRemovedCount = removed,
            Actions = actions,
            Metrics = await GetMetricsAsync()
        };
    }

    public async Task ResetDemoDataAsync()
    {
        await _lock.WaitAsync();
        try
        {
            SeedInitialData();
        }
        finally
        {
            _lock.Release();
        }
    }
}
