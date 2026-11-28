# Detecting Data Leaks Using SQL Injection (VaultShield)

## 1. Project Name
**Detecting Data Leaks Using SQL Injection** — *CodeAlpha Cloud Computing Task 2*

## 2. Project Description
A lightweight cloud security vault and SQL injection defense system that protects user credentials and sensitive records using **AES-256 encryption** at rest and enforces a **double-layer security protocol** combining a lexical/structural SQLi detection firewall (Layer 1) with an HMAC-SHA256 **Capability Code mechanism** (Layer 2) for secure, authorized SQL execution.

## 3. Technologies Used
- **Backend:** C# / ASP.NET Core 8 Minimal API
- **Encryption & Integrity:** `AES-256-CBC` + `HMAC-SHA256` (Encrypt-then-MAC), `PBKDF2-SHA256` (100,000 iterations)
- **Double-Layer Security:** Regex/AST SQLi pattern inspector + signed, expiring, usage-capped capability tokens
- **Frontend:** Lightweight responsive HTML5, CSS3, Vanilla JavaScript (runs in any modern browser)
- **Containerization:** Docker (`Dockerfile`)

## 4. Features
- **AES-256 Encrypted Cloud Storage:** Passwords are PBKDF2-hashed; emails, phones, and sensitive notes are encrypted with unique random IVs and authenticated with HMAC-SHA256.
- **Layer 1 — SQLi Firewall:** Detects boolean tautologies (`' OR '1'='1`), `UNION SELECT`, stacked DDL queries (`; DROP`), comments, blind time delays (`SLEEP`/`WAITFOR`), and hex/char obfuscation.
- **Layer 2 — Capability Code Gate:** Requires a signed, short-lived, usage-limited capability token (`SELECT_MASKED` or `SELECT_DECRYPTED`) and restricts queries to whitelisted parameterized templates.
- **Interactive SQLi Attack Lab:** Compares unprotected legacy string concatenation against double-layer protection with zero rows leaked.
- **Security Audit Stream:** Logs every encryption, capability issuance/revocation, and blocked attack.

## 5. Folder Structure
```text
SqlInjectionLeakDetector/
├── SqlInjectionLeakDetector.csproj
├── Dockerfile
├── Program.cs
├── Models/
│   └── VaultModels.cs
├── Services/
│   ├── Aes256VaultCryptoService.cs
│   ├── DoubleLayerSecurityService.cs
│   └── EncryptedCloudStore.cs
├── wwwroot/
│   ├── index.html
│   ├── styles.css
│   └── app.js
├── Tests/
│   ├── SqlInjectionTests.csproj
│   └── Program.cs
└── README.md
```

## 6. Installation and Running Instructions
```bash
cd SqlInjectionLeakDetector
dotnet run
```
Open the local URL printed in the terminal.

Run automated tests:
```bash
dotnet run --project Tests/SqlInjectionTests.csproj
```

Run with Docker:
```bash
docker build -t vaultshield-sqli .
docker run -p 8080:8080 vaultshield-sqli
```

## 7. How to Use the Application
1. Use **Layer 2: Capability Code Authority** to issue a signed token (`SELECT_MASKED` or `SELECT_DECRYPTED`).
2. In the **Double-Layer SQL Injection Attack Lab**, click attack presets (`' OR '1'='1`, `UNION SELECT`, `; DROP TABLE`, `SLEEP(5)`) or `Valid User Lookup` and run the test with or without a capability code.
3. Add new encrypted users via **Store Sensitive User Record (AES-256)** and inspect the ciphertext stored in the **Cloud Vault Storage** table.
4. Revoke capability codes anytime to immediately block further server access.
