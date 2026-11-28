using System.Text.RegularExpressions;
using SqlInjectionLeakDetector.Models;

namespace SqlInjectionLeakDetector.Services;

public partial class DoubleLayerSecurityService
{
    private static readonly (string Name, Regex Pattern, int Weight)[] SqliRules =
    {
        ("Boolean Tautology (OR/AND)", new Regex(@"('|\b)\s*(or|and)\s+('?\d+'?\s*=\s*'?\d+'?|true|false)", RegexOptions.IgnoreCase | RegexOptions.Compiled), 45),
        ("UNION-Based Extraction", new Regex(@"\bunion\b(\s+all)?\s+\bselect\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), 55),
        ("Stacked Query / DDL Injection", new Regex(@";\s*(drop|delete|truncate|alter|update|insert|exec|execute|xp_cmdshell)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), 60),
        ("SQL Comment Termination", new Regex(@"(--|#|/\*|\*/)", RegexOptions.Compiled), 30),
        ("Quote Escape / Unbalanced Delimiter", new Regex(@"['""]\s*(or|and|union|;|--)", RegexOptions.IgnoreCase | RegexOptions.Compiled), 40),
        ("Time-Based Blind SQLi", new Regex(@"\b(waitfor\s+delay|sleep\s*\(|benchmark\s*\(|pg_sleep\s*\()", RegexOptions.IgnoreCase | RegexOptions.Compiled), 55),
        ("Schema / System Catalog Probing", new Regex(@"\b(information_schema|sqlite_master|sys\.tables|sysobjects|pg_catalog)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), 50),
        ("Hex / Char Obfuscation", new Regex(@"\b(char\s*\(|0x[0-9a-f]{4,}|concat\s*\()", RegexOptions.IgnoreCase | RegexOptions.Compiled), 35)
    };

    public Layer1InspectionResult InspectInputLayer1(params string?[] inputs)
    {
        var matched = new List<string>();
        int score = 0;

        foreach (var raw in inputs)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var decoded = Uri.UnescapeDataString(raw);

            foreach (var (name, pattern, weight) in SqliRules)
            {
                if (pattern.IsMatch(decoded) && !matched.Contains(name))
                {
                    matched.Add(name);
                    score += weight;
                }
            }
        }

        score = Math.Min(100, score);
        bool malicious = score >= 30 || matched.Count > 0;
        string severity = score >= 70 ? "Critical" : score >= 30 ? "High" : "Safe";
        string explanation = malicious
            ? $"Layer 1 SQLi Firewall blocked input (Threat Score {score}/100). Detected: {string.Join(", ", matched)}."
            : "Layer 1 Lexical & Structural Inspector passed: no SQL injection signatures found.";

        return new Layer1InspectionResult
        {
            IsMalicious = malicious,
            Severity = severity,
            ThreatScore = score,
            MatchedRules = matched,
            Explanation = explanation
        };
    }

    public static string MaskValue(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext)) return "***";
        if (plaintext.Length <= 4) return "****";
        return $"{plaintext[..2]}{new string('*', Math.Min(8, plaintext.Length - 4))}{plaintext[^2..]}";
    }
}
