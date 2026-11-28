# Cloud-Based Bus Pass System (CloudTransit Pass)

## 1. Project Name
**Cloud-Based Bus Pass System** — *CodeAlpha Cloud Computing Task 3*

## 2. Project Description
A scalable, fault-tolerant online bus ticket and pass booking platform built for the cloud. It prevents ticket loss, theft, forgery, and client-side price tampering while dynamically provisioning server nodes to handle high-traffic bursts reliably.

## 3. Technologies Used
- **Backend:** C# / ASP.NET Core 8 Minimal API
- **Cloud Scalability Engine:** Dynamic auto-scaler (`2`–`10` virtual nodes) with least-connections load balancing and scale-in reclamation
- **Pass Security:** `HMAC-SHA256` cryptographic ticket signing, passenger ID binding, authoritative server-side fare engine
- **Frontend:** Responsive HTML5, CSS3, Vanilla JavaScript
- **Cloud Deployment:** `Dockerfile` and multi-replica `docker-compose.yml`

## 4. Features
- **Authoritative Server Pricing:** Computes fares strictly on the server and blocks tampered client fare submissions.
- **Anti-Theft & Anti-Forgery Verification:** Signs every pass with HMAC-SHA256, binds it to the passenger's ID last-4 digits, and enforces single/quota ride limits at boarding.
- **Anti-Loss Cloud Wallet & Pass Recovery:** Search and recover passes anytime by email/phone/ID, or revoke a lost/stolen pass and re-issue a fresh signed pass with remaining rides preserved.
- **Dynamic Server Auto-Scaling:** Monitors concurrent connection load/CPU and provisions additional cloud nodes automatically during traffic bursts, with a built-in **60x High-Traffic Burst Simulator**.

## 5. Folder Structure
```text
CloudBusPassSystem/
├── CloudBusPassSystem.csproj
├── Dockerfile
├── docker-compose.yml
├── Program.cs
├── Models/
│   └── BusPassModels.cs
├── Services/
│   ├── CloudAutoScalerService.cs
│   └── BusPassStorageService.cs
├── wwwroot/
│   ├── index.html
│   ├── styles.css
│   └── app.js
├── Tests/
│   ├── CloudBusPassTests.csproj
│   └── Program.cs
└── README.md
```

## 6. Installation and Running Instructions
```bash
cd CloudBusPassSystem
dotnet run
```
Open the local URL printed in the terminal.

Run automated tests:
```bash
dotnet run --project Tests/CloudBusPassTests.csproj
```

Run multi-replica deployment with Docker Compose:
```bash
docker compose up --build
```

## 7. How to Use the Application
1. Select a route, pass tier, and quantity in **Book Tamper-Proof Cloud Bus Pass** (optionally check the price-tampering simulation box to verify server protection).
2. Click **Verify** on any pass in the **Cloud Pass Wallet** and submit **Verify Signature & Board** to validate HMAC integrity and deduct a ride.
3. Click **Re-issue** on an active pass to simulate lost/stolen pass revocation and replacement.
4. Click **Simulate High-Traffic Burst (60x)** in the header to watch the auto-scaler dynamically provision new cloud server nodes with zero dropped requests.
