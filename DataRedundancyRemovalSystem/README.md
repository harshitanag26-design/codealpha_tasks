# Data Redundancy Removal System (CloudDedupe Guard)

## 1. Project Name
**Data Redundancy Removal System** — *CodeAlpha Cloud Computing Task 1*

## 2. Project Description
A cloud database ingestion and deduplication platform that validates incoming records against existing cloud entries, classifies every submission as **Unique & Verified**, **Redundant**, or **False Positive**, prevents duplicate records from polluting the cloud database, and preserves legitimate distinct entries that naive filters might misclassify.

## 3. Technologies Used
- **Backend:** C# / ASP.NET Core 8 Minimal API (`Microsoft.NET.Sdk.Web`)
- **Deduplication & Cryptography:** `SHA-256` canonical fingerprinting, Levenshtein & Jaccard token similarity
- **Persistence:** Thread-safe JSON cloud database store (`App_Data/cloud_database.json`, `audit_log.json`, `metrics.json`)
- **Frontend:** Responsive HTML5, CSS3, Vanilla JavaScript
- **Containerization:** Docker (`Dockerfile`)

## 4. Features
- **3-Way Intelligent Classification:** Distinguishes exact/semantic **Redundant** duplicates from **False Positives** (e.g., two different individuals sharing a name) and **Unique & Verified** records.
- **Validation Mechanism:** Validates full name, email format, 10–15 digit phone, department, and payload before database comparison.
- **Duplicate Prevention on Create & Edit:** Blocks duplicates during both single ingestion, batch ingestion, and record edits.
- **Legacy Batch Audit:** Scans batches of dirty legacy data, purges duplicates, rescues false positives, and reports storage savings and accuracy metrics.
- **Full CRUD & Audit Log:** Search, filter by category, edit with re-validation, delete, and inspect real-time audit logs.

## 5. Folder Structure
```text
DataRedundancyRemovalSystem/
├── DataRedundancyRemovalSystem.csproj
├── Dockerfile
├── Program.cs
├── Models/
│   └── CloudRecord.cs
├── Services/
│   ├── SimilarityAndValidationService.cs
│   └── CloudDatabaseService.cs
├── wwwroot/
│   ├── index.html
│   ├── styles.css
│   └── app.js
├── Tests/
│   ├── DataRedundancyTests.csproj
│   └── Program.cs
└── README.md
```

## 6. Installation and Running Instructions
```bash
cd DataRedundancyRemovalSystem
dotnet run
```
Open the local URL printed in the terminal (e.g. `http://localhost:5000`).

Run automated tests:
```bash
dotnet run --project Tests/DataRedundancyTests.csproj
```

Run with Docker:
```bash
docker build -t cloud-dedupe-guard .
docker run -p 8080:8080 cloud-dedupe-guard
```

## 7. How to Use the Application
1. Click **+ Unique Entry**, **! Redundant Duplicate**, or **~ False Positive Case** to populate realistic test data (or enter your own).
2. Click **Validate & Append to Cloud DB** to see the real-time classification verdict and confidence score.
3. Click **Run Legacy Batch Audit** in the header to test multi-record deduplication and false-positive preservation.
4. Use the search bar, category filter, **Edit**, and **Delete** buttons on the Verified Cloud Database table to manage stored entries.
