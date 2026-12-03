# Kapson Unified Retail Platform (`kapson.com` + `kapmanage` + Retail ERP + HRMS)

> **Status:** Architecture & Planning Blueprint (Documentation Only — No Code Implementation Yet)  
> **Date:** 2026-11-27  
> **Target Storefront Repo:** `https://github.com/codingnoobno1/kapson.com.git` *(currently empty)*  
> **Existing HRMS Baseline:** `https://github.com/codingnoobno1/kapson_hrms.git` @ commit `11734cf` (2026-11-18)  
> **Primary Inputs:**
> - [Kapsons_Retail_ERP_Scope_Document.docx](file:///F:/projects/deploymentadvancekapson/Kapsons_Retail_ERP_Scope_Document.docx) (Draft v0.1, 25 Nov 2026)
> - Existing `kapson_hrms` modular monolith ([structure.md](file:///F:/projects/deploymentadvancekapson/kapson/kapson/structure.md))
> - `VISPL FinSys` v4.8 UI/Domain prototype screenshots in [docs2/images refferenced](file:///F:/projects/deploymentadvancekapson/kapson/docs2/images%20refferenced) (28 screens reviewed)
> - Kapson Careers storefront reference (`/kapson_home`)
> - *Pending local copy:* `https://kapsons.wandstand.com/VisplFin/user-management.html` *(blocked on this network by FortiGuard as `Newly Observed Domain`; drop HTML or screenshot into `docs2/` to finalize User Management UI parity)*

---

## Document Map

| # | Document | Covers |
|---|---|---|
| 00 | [README.md](file:///F:/projects/deploymentadvancekapson/kapson/docs2/README.md) | Executive architecture, system topology, domain strategy, repo split, Day-1 vs Scale-Out boundary |
| 01 | [01-database-architecture.md](file:///F:/projects/deploymentadvancekapson/kapson/docs2/01-database-architecture.md) | 2-DB Auth separation, Customer DB vs Enterprise/ERP/HRMS DB separation, SQL schemas, garment SKU/Lot/FIFO data model, storefront read-projections, DB-gated Mobile API switches |
| 02 | [02-scalability-and-infra-prep.md](file:///F:/projects/deploymentadvancekapson/kapson/docs2/02-scalability-and-infra-prep.md) | Designing for millions of users & orders: stateless app rules, Redis prep, Kubernetes (AKS/K8s) prep, VM Scale Set (VMSS) prep, CDN/read-replicas/outbox — prepared in architecture, activated incrementally |
| 03 | [03-admin-kapmanage-and-storefront.md](file:///F:/projects/deploymentadvancekapson/kapson/docs2/03-admin-kapmanage-and-storefront.md) | Reusing the HRMS Admin Panel & modular architecture, `kapson.com` dynamic-brand storefront (KapKids, Kap Men, Tommy Hilfiger, Puma, etc.), nearby-store selector, Careers integration, `kapson.com/kapmanage` (domain-changeable) strict-RBAC portal launcher, Mobile API auth gate |
| 04 | [04-scope-and-finsys-mapping.md](file:///F:/projects/deploymentadvancekapson/kapson/docs2/04-scope-and-finsys-mapping.md) | End-to-end traceability matrix across the Retail ERP Scope Doc, `VISPL FinSys` screenshots, `kapson_hrms`, and `kapson.com`, plus open points & phased roadmap |

---

## Executive Architecture Overview

We **reuse the proven layered modular-monolith architecture, Identity/RBAC foundation, CMS/theme pattern, mail relay, Excel exporter, and mobile API client pattern** from `kapson_hrms`, and promote it into a **two-zone retail platform**:

1. **Zone A — Public Commerce & Storefront (`kapson.com`, hosted in `kapson.com.git`)**
   - Public retail storefront supporting **dynamic brand experiences** (KapKids, Kap Men, Tommy Hilfiger, Puma, private labels, etc.) and **Nearby Store selection** (stock, pricing, pickup/delivery ETA, future *KAPSONS NOW* 30-min dark-store delivery).
   - Integrated **Careers microsite** (`/careers`, reusing the `/kapson_home` design & recruitment pipeline).
   - **Physically separate Customer Database & Customer Auth DB** so millions of shoppers, carts, wishlists, and flash-sale orders never contend with Enterprise ERP/HRMS/Finance data.
2. **Zone B — Enterprise Management & Operations (`kapson.com/kapmanage` → changeable to `manage.kapson.com`)**
   - Strict-RBAC **Management Launcher** (`/kapmanage`) that authenticates against the **Enterprise Auth DB** and surfaces only the portals/modules authorized for the user's tenant, company, branch/store, role, and DB-enabled feature flags:
     - **Platform Admin (`/admin`)** — Reused & extended from `kapson_hrms` (tenants, domains, module switches, storefront/brand CMS, mobile API gates, roles, audit)
     - **HR & Payroll (`/hr`)** — Existing `kapson_hrms` (`11734cf`)
     - **Finance, Procurement & Inventory ERP (`/erp`)** — Based on `VISPL FinSys` + Kapson Retail ERP rules (Garment SKU/Lot/FIFO, PO/SO, GRN, IST, Replenishment, Accounts/TCS)
     - **Store Operations, VM & Projects (`/ops`)** — KPIs, PSPD, mannequin/window approvals, BD → Projects → Operations
     - **Store / Touch POS (`/pos`)** — Local-first/API-driven billing client
     - **Vendor / B2B Portal (`/vendor`)** — External brand dashboards, ranking reports, PO/SO exchange
     - **Asset Management (`/assets`)** — Separate portal per Scope Doc §2.4

```mermaid
flowchart TB
    subgraph Edge["Edge / CDN / Ingress (IIS · NGINX · Cloudflare · App Gateway)"]
        D1["kapson.com (Storefront + Dynamic Brands + /careers)"]
        D2["kapson.com/kapmanage (or manage.kapson.com later)"]
        D3["api.kapson.com (Mobile Apps · POS · Vendor · Webhooks)"]
    end

    subgraph ZoneA["Zone A — High-Scale Public Commerce (Stateless · K8s / VMSS Ready)"]
        SF["Storefront Web & BFF (Brands · Nearby Store · Cart · Checkout · Careers)"]
        CAPI["Customer Mobile & Storefront API (DB-gated)"]
        CREDIS["Redis Prep Layer (Catalog · Cart · Stock Hold · Rate Limit)"]
    end

    subgraph ZoneB["Zone B — Enterprise Suite (Reused Modular Monolith → Splittable Hosts)"]
        KM["/kapmanage RBAC Portal Launcher"]
        ADM["/admin Platform Control Plane (Reused HRMS Admin)"]
        HR["/hr HRMS & Payroll (kapson_hrms)"]
        ERP["/erp Finance · Inventory · Procurement · Replenishment · VM/PSPD"]
        VND["/vendor B2B Brand Portal"]
        AST["/assets Asset Management Portal"]
        EAPI["Enterprise & POS API Layer (Auth + DB Mobile Gate)"]
        WRK["Background Workers (Outbox Sync · FTP/Mail SO · Replenishment · Attendance)"]
    end

    subgraph DataA["Customer Data Tier (Isolated)"]
        CADB[("Customer Identity DB")]
        CSDB[("Customer & Orders DB")]
    end

    subgraph DataB["Enterprise Data Tier (Isolated)"]
        EADB[("Enterprise Identity DB")]
        EHRDB[("HRMS Schemas")]
        EERPDB[("ERP / FinSys / POS Schemas")]
    end

    D1 --> SF
    D2 --> KM
    D3 --> CAPI
    D3 --> EAPI

    SF --> CREDIS
    SF --> CADB
    SF --> CSDB
    CAPI --> CADB
    CAPI --> CSDB

    KM --> EADB
    KM --> ADM
    KM --> HR
    KM --> ERP
    KM --> VND
    KM --> AST

    ADM --> EADB
    HR --> EHRDB
    ERP --> EERPDB
    EAPI --> EADB
    EAPI --> EERPDB
    EAPI --> EHRDB

    WRK <-->|"Async Outbox Sync (Catalog, Store Stock, Orders, Careers)"| CSDB
    WRK <--> EERPDB
    WRK <--> EHRDB
```

---

## Core Design Principles (Day-1 vs. Scale-Out)

| Principle | Implemented on Day 1 (Dev / Pilot) | Prepared Now, Activated at Scale |
|---|---|---|
| **Codebase Architecture** | Layered modular monolith (`UI → BM.ITF ← BM → DL.ITF ← DL`, `Contracts`, `Composition`) matching `kapson_hrms` | Split into independent host executables/containers per slice without rewriting business logic |
| **Database Separation** | Separate logical/physical DBs for **Customer Auth**, **Customer Commerce**, **Enterprise Auth**, and **Enterprise ERP/HRMS** (separate `DbContext`s & migration histories from Day 1) | SQL Read Replicas, table partitioning (Orders, POS Bills, Stock Ledger by month/store), archive tier |
| **Caching & Backplane** | Interfaces (`IAppCache`, `IStockHoldStore`, `IDistributedLock`) wired to **In-Memory** provider by default | Flip config `Cache:Provider = Redis` → Redis Cluster (catalog, carts, flash-sale stock holds, SignalR backplane, rate limits) |
| **Compute & Orchestration** | Single IIS/Kestrel deployment with stateless code rules, `/health/live`, `/health/ready`, externalized secrets & media (`IMediaStorage`) | Dockerfiles + Helm charts (`infra/k8s/`) for Kubernetes HPA/KEDA or Azure VM Scale Set (`infra/vmss/`) |
| **Domain & `/kapmanage`** | Served at `kapson.com/kapmanage` with `ManagementPortal:BaseUrl` / `RoutePrefix` config | Move to `manage.kapson.com` (or `erp.kapson.com`, `hr.kapson.com`, `vendor.kapson.com`) purely via config + edge routing |
| **Mobile App API Gate** | Versioned APIs (`/api/mobile/v1/*`, `/api/store/v1/*`) behind Auth + DB feature switches (`MobileApiEnabled`, `MobileAccessEnabled`) | API Gateway / rate-limiting per device & app version / multi-region edge caching |
