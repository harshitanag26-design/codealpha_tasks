# CodeAlpha Cloud Computing Internship — `codealpha_tasks`

**Intern:** Harshita Nag (`CA/DF1/327195`)  
**Domain:** Cloud Computing (November 2026 Batch)  
**Submission Deadline:** 30 November 2026  

---

## Completed Projects Overview

Three cloud-native projects were designed, implemented, tested, and containerized according to the official **CodeAlpha Cloud Computing Tasks & Instructions**:

| # | Task Name | Folder | Core Cloud & Security Capabilities |
|---|-----------|--------|--------------------------------------|
| 1 | **Data Redundancy Removal System** | [`DataRedundancyRemovalSystem`](./DataRedundancyRemovalSystem) | Canonical SHA-256 fingerprinting, Levenshtein & Jaccard fuzzy matching, 3-way classification (`Unique & Verified`, `Redundant`, `False Positive`), duplicate prevention, legacy batch cleanup, CRUD & metrics |
| 2 | **Detecting Data Leaks Using SQL Injection** | [`SqlInjectionLeakDetector`](./SqlInjectionLeakDetector) | AES-256-CBC + HMAC-SHA256 encryption at rest, PBKDF2-SHA256 password hashing, Layer 1 SQLi Firewall, Layer 2 HMAC-signed Capability Code gate, interactive SQLi Attack Lab |
| 3 | **Cloud-Based Bus Pass System** | [`CloudBusPassSystem`](./CloudBusPassSystem) | Dynamic auto-scaling server pool (`2`–`10` nodes) with least-connections load balancing, authoritative server pricing, HMAC-SHA256 anti-forgery passes, anti-theft ID binding, lost-pass recovery |

---

## Repository Structure

```text
codealpha_tasks/
├── .gitignore
├── README.md
├── DataRedundancyRemovalSystem/
│   ├── Models/
│   ├── Services/
│   ├── wwwroot/
│   ├── Tests/
│   ├── Dockerfile
│   └── README.md
├── SqlInjectionLeakDetector/
│   ├── Models/
│   ├── Services/
│   ├── wwwroot/
│   ├── Tests/
│   ├── Dockerfile
│   └── README.md
└── CloudBusPassSystem/
    ├── Models/
    ├── Services/
    ├── wwwroot/
    ├── Tests/
    ├── Dockerfile
    ├── docker-compose.yml
    └── README.md
```

---

## Prerequisites & Quick Start

- **.NET SDK 8.0+** (verified on .NET SDK 11.0.100 targeting `net8.0`) — zero external NuGet dependencies required.
- Optional: **Docker** for container deployment via each project's `Dockerfile`.

### Run Any Project Locally

```bash
# Task 1: Data Redundancy Removal System
cd DataRedundancyRemovalSystem
dotnet run

# Task 2: Detecting Data Leaks Using SQL Injection
cd SqlInjectionLeakDetector
dotnet run

# Task 3: Cloud-Based Bus Pass System
cd CloudBusPassSystem
dotnet run
```

### Run Automated Test Suites

```bash
dotnet run --project DataRedundancyRemovalSystem/Tests/DataRedundancyTests.csproj
dotnet run --project SqlInjectionLeakDetector/Tests/SqlInjectionTests.csproj
dotnet run --project CloudBusPassSystem/Tests/CloudBusPassTests.csproj
```
