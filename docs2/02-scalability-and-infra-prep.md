# 02 — Scalability & Infrastructure Prep Blueprint (Millions of Users & Orders)

> **Philosophy:** **Prepare the architecture on Day 1 so scaling to millions of users & orders never requires a rewrite, while keeping Day-1 development simple, cheap, and fast** (single server / local SQL / in-memory cache at launch; flip config + infra templates to activate Redis, Kubernetes, VM Scale Sets, and Read Replicas as traffic grows).

---

## 1. Day-1 vs. Scale-Out Readiness Matrix

| Layer | Day 1 (Development & Initial Launch) | Prepared Hook in Codebase (Built Now) | Activated at Scale (Millions of Users/Orders) |
|---|---|---|---|
| **Compute (Stateless Web & API)** | Single IIS/Kestrel node (reusing [deploy.ps1](file:///F:/projects/deploymentadvancekapson/kapson/kapson/deploy/deploy.ps1) model) | 100% stateless app processes; no local sticky files; `/health/live` & `/health/ready`; graceful `SIGTERM` drain | **Kubernetes (AKS/EKS/K8s)** with HPA/KEDA **OR** **Azure VM Scale Sets (VMSS)** behind Application Gateway / Load Balancer |
| **Redis Layer** | **Not required to run locally** (`Cache:Provider = Memory`) | Abstractions: `IAppCache`, `IStockHoldStore`, `IDistributedLock`, `IRateLimitStore`, `DataProtection` & `SignalR` provider switches | Flip `Cache:Provider = Redis` → **Redis Cluster / Azure Cache for Redis** (catalog cache, carts, flash-sale stock holds, distributed locks, JWT deny-list, SignalR backplane, shared Data Protection keys) |
| **Database Tier** | 4 logical DBs on 1 SQL Server (`CustomerAuth`, `Storefront`, `EnterpriseAuth`, `EnterpriseErp/HRMS`) | Separate `DbContext`s, separate `IReadDbContext` vs `IWriteDbContext` registration, async Outbox pattern | Dedicated SQL instances per zone, **SQL Read Replicas** for catalog/reporting/PSPD, monthly table partitioning (`OnlineOrders`, `PosBills`, `StockLedger`) |
| **Media & Brand Assets** | Local filesystem via existing `IMediaStorage` abstraction (`.data/media`) | `IMediaStorage` already abstracts file storage! | Swap implementation to **Azure Blob Storage / S3 + Cloudflare CDN** for garment photos, VM mannequin images, brand banners |
| **Async Messaging & Workers** | SQL-backed **Transactional Outbox** polled by `BackgroundService` (`Vispl.HRManagement.Worker` pattern) | `IOutboxPublisher` / `IIntegrationEventHandler<T>` in `Contracts` | Swap transport to **Azure Service Bus / RabbitMQ / Kafka** + KEDA worker autoscaling for order spikes, FTP/email PO-SO ingestion, and replenishment runs |
| **Edge & Static Delivery** | Cloudflare Tunnel / IIS reverse proxy (already uses `UseForwardedHeaders()`) | Subdomain-ready routing, `Cache-Control` / `ETag` headers on public catalog & brand themes | **Cloudflare / Azure Front Door CDN + WAF** absorbing 80–90% of `kapson.com` browsing traffic before origin |

---

## 2. Mandatory Stateless Rules (Enforced From Commit 1)

If we follow these 7 rules from Day 1, Kubernetes and VMSS scale-out becomes a **configuration exercise instead of a refactor**:

1. **Zero In-Process Session State:** No `ISession` stored in server RAM; authentication is cookie (encrypted via shared Data Protection key store) or stateless JWT Bearer.
2. **Externalizable Data Protection Keys:** Never hardcode `.data-protection-keys` on local disk in multi-node mode — support config switch `DataProtection:Storage = FileSystem | Redis | BlobStorage`.
3. **No Local Disk Writes for Business Files:** All product photos, brand logos, resumes, VM mannequin photos, and BD/Projects site photos go strictly through `IMediaStorage` (local disk in Dev, Blob/S3 + CDN in Scale-Out).
4. **No In-Memory Single-Node Locks for Inventory/Orders:** Stock reservation during checkout and lot allocation during GRN/POS use `IDistributedLock` + SQL optimistic concurrency (`RowVersion`) + idempotency keys (`Idempotency-Key` header, already used in `MobileApiClient.cs`!).
5. **Read/Write Separation Ready:** Every read-heavy storefront/reporting query uses `AsNoTracking()` and resolves through an `IStorefrontReadContext` / `IErpReadContext` that defaults to the primary connection string on Day 1 and points to `ConnectionStrings:StorefrontReadReplica` when replicas are added.
6. **Health Probes Built In:**
   - `GET /health/live` — fast process liveness (no DB call; safe for K8s `livenessProbe` / VMSS health probe).
   - `GET /health/ready` — verifies SQL connectivity + (when enabled) Redis connectivity; controls K8s `readinessProbe` / Load Balancer rotation so rolling deploys drop zero requests.
7. **Storefront Rendering Choice for Scale:**
   - **Enterprise portals (`/kapmanage`, `/admin`, `/hr`, `/erp`)** can continue using **Blazor Interactive Server** (low-to-medium concurrent internal users; rich productivity UI).
   - **Public `kapson.com` storefront** (millions of shoppers) should use **stateless SSR / Razor / Blazor Static SSR + lightweight JS islands (or Next.js/API-backed frontend)** behind CDN caching — **NOT stateful Blazor Interactive Server circuits** (which hold ~100–300 KB RAM + an open WebSocket per anonymous browser tab and cannot be CDN-cached).

---

## 3. Redis Layer Preparation (`Cache:Provider`)

### Code-Level Preparation (Zero Local Setup Required Initially)
Define a small infrastructure project `Vispl.Platform.Caching` (or `Shared/Caching`) configured via `appsettings.json`:

```json
"Caching": {
  "Provider": "Memory",          // "Memory" (Day 1) | "Redis" (Scale-Out)
  "RedisConnectionString": "",
  "InstancePrefix": "kapson:",
  "EnableSignalRBackplane": false,
  "EnableOutputCache": true,
  "EnableDistributedRateLimiting": false
}
```

### Planned Redis Workloads (When Activated)
| Key Namespace | Data Stored | TTL / Eviction | Why Needed at Millions Scale |
|---|---|---|---|
| `kapson:brand:{slug}:theme` | Dynamic brand storefront layout, banners, nav | 5–15 min + event-invalidated | Instant brand switching (KapKids, Tommy, Puma) with 0 DB hits |
| `kapson:store:geo:{pincode}` | Nearest stores, dark-store ETA, brand availability | 15 min | Powers "Select Store Nearby" at sub-5ms latency |
| `kapson:catalog:sku:{storeId}:{skuId}` | Price, MRP, available qty, promo badge | 30–60s + invalidation on stock change | Absorbs millions of product-page views |
| `kapson:cart:{customerId}` | Active shopping cart | Sliding 7 days (persisted async to SQL) | Fast cart updates without SQL write contention |
| `kapson:hold:{storeId}:{skuId}` | Short-lived checkout stock reservation (Lua atomic decr) | 10 min TTL | Prevents overselling during festival/flash sales |
| `kapson:auth:revoked:{jti}` | Revoked JWT / forced logout / disabled `MobileAccessEnabled` | Token remaining lifetime | Instant revocation across all K8s pods / VMSS nodes |
| `kapson:ratelimit:{ip|user}` | Sliding-window API & OTP rate limits | 1–15 min | Protects login, OTP, checkout, and mobile APIs |
| `kapson:dp:keys` & `kapson:signalr:*` | Shared Data Protection keys & SignalR backplane | Persistent / pub-sub | Seamless multi-node cookies and real-time notifications |

---

## 4. Kubernetes (`infra/k8s/`) Layer Preparation

Prepared as **blueprint manifests / Helm chart skeletons** (not provisioned on Day 1), targeting containerized deployment once traffic or multi-service separation warrants it:

```text
infra/
├── docker/
│   ├── Dockerfile.storefront      # Public kapson.com + /careers (stateless, horizontally scaled)
│   ├── Dockerfile.enterprise      # /kapmanage, /admin, /hr, /erp, /vendor (or split per host)
│   ├── Dockerfile.api             # Public Mobile + Store + POS API gateway/host
│   └── Dockerfile.worker          # Background workers (Outbox, FTP/SO, Replenishment, Attendance)
├── k8s/
│   └── helm/kapson-platform/
│       ├── Chart.yaml
│       ├── values.dev.yaml        # 1 replica, Memory cache
│       ├── values.prod.yaml       # Multi-replica, Redis, Read-Replicas, Ingress TLS
│       └── templates/
│           ├── deployment-*.yaml  # livenessProbe (/health/live), readinessProbe (/health/ready)
│           ├── hpa-*.yaml         # CPU/Memory autoscaling (e.g., Storefront 2 → 50 pods)
│           ├── keda-worker.yaml   # Queue/Outbox-depth autoscaling for order/notification workers
│           ├── pdb.yaml           # PodDisruptionBudget for zero-downtime upgrades
│           └── ingress.yaml       # Host/path routing: kapson.com, manage.kapson.com, api.kapson.com
```

---

## 5. VM Scale Set (`infra/vmss/`) Layer Preparation

Because Vertex already operates Windows/IIS servers (per [deploy.ps1](file:///F:/projects/deploymentadvancekapson/kapson/kapson/deploy/deploy.ps1)), **VM Scale Sets (VMSS)** provide an alternative (or stepping stone before full Kubernetes) that uses familiar Windows/Linux VMs:

- **Topology:** Cloudflare / Azure Front Door → Application Gateway (TLS termination, WAF, path/host routing) → **2 separate VM Scale Sets**:
  1. **`vmss-storefront` (Linux/Windows Kestrel/IIS):** Hosts stateless `kapson.com` storefront + Customer API. Autoscales on CPU/HTTP request queue (e.g., 2 → 20 instances) during peak retail sales.
  2. **`vmss-enterprise` (Windows IIS / Linux Kestrel):** Hosts `/kapmanage`, `/admin`, `/hr`, `/erp`, `/vendor`, Enterprise API. Fixed or modestly autoscaled (2–4 instances with Application Gateway cookie affinity only where Blazor Server circuits require it, backed by Redis Data Protection & SignalR backplane).
- **VMSS Image & Deployment Prep (`infra/vmss/`):**
  - Parameterized deployment script extending `deploy.ps1` principles: **never embed server-specific paths or secrets inside the VM image**; pull secrets from Azure Key Vault / environment variables; run EF migrations **once** in a pre-deploy job (never concurrently on every booting VMSS instance — set `Database:InitializeOnStartup = false` in multi-instance production!).
  - Health probe endpoint: `/health/ready`.

---

## 6. Handling Millions of Orders Without Bottlenecks

1. **Checkout Pipeline (Asynchronous ERP Decoupling):**
   - `kapson.com` validates stock against `StoreStockProjection` + atomic `IStockHoldStore` hold → captures payment → writes `OnlineOrder` + `OrderOutbox` row inside one fast transaction in `KapsonStoreDb` → returns Order Confirmation immediately (<200 ms).
   - Background `OrderSyncWorker` consumes `OrderOutbox`, allocates exact **FIFO Lot(s)** in `KapsonErpDb`, posts accounting entry, notifies the selected **Nearby Store / Dark Store** for packing/dispatch, and updates `StoreStockProjection`.
2. **Database Partitioning & Indexing Prep:**
   - Partition high-growth append tables (`checkout.OnlineOrders`, `pos.PosBills`, `inv.StockLedger`, `identity.SecurityAuditLog`) by `CreatedUtc` (monthly/quarterly) + composite index `(TenantKey, StoreId, CreatedUtc)`.
   - Maintain a fast materialized `inv.CurrentStoreSkuStock` summary table alongside the immutable `inv.StockLedger` so POS and storefront never `SUM()` millions of historical movements.
3. **Store POS Offline Resilience:**
   - Store billing terminals cache local SKU/MRP/Lot/Promo snapshot and queue bills locally if broadband drops, syncing idempotently via `POST /api/pos/v1/bills/batch` once reconnected.
4. **Preventing Startup Migration Races:**
   - Current HRMS runs `InitializeHrManagementAsync()` on startup (safe for 1 IIS process). In K8s / VMSS (multiple instances booting simultaneously), **migrations must run via a dedicated CI/CD step or K8s init/migration job**, with `Database:InitializeOnStartup = false` on app pods/VMs.
