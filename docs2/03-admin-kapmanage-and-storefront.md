# 03 — Unified Admin Panel, `/kapmanage`, Strict RBAC, Mobile API & Dynamic `kapson.com` Storefront

> **Goal:** Reuse the proven `kapson_hrms` Admin Panel, Identity/RBAC engine, and CMS/Theme pattern to power:
> 1. **`kapson.com`** — Dynamic-brand retail storefront (KapKids, Kap Men, Tommy Hilfiger, Puma, etc.) + **Select Store Nearby** + **Careers page** (`/careers`, reusing the `/kapson_home` design).
> 2. **`kapson.com/kapmanage`** *(domain-changeable via config to `manage.kapson.com` later)* — A single strict-RBAC **Management Launcher** exposing all authorized internal & B2B portals.
> 3. **Mobile App API Layer** — Passing through the Auth layer + DB-driven enable/disable switches.

---

## 1. Domain & URL Routing Strategy (Changeable by Config)

Everything starts cleanly under `kapson.com` (single domain or subdomain-mapped at IIS/NGINX/Cloudflare edge) while keeping internal route prefixes decoupled via configuration (`PortalRoutingOptions`):

| Surface | Initial Route (Now) | Future Domain (Config + Edge Change Only) | Auth Zone |
|---|---|---|---|
| **Main Retail Storefront** | `kapson.com/` | `www.kapson.com` / `kapson.com` | Public + Zone A (`CustomerAuth`) |
| **Dynamic Brand Storefronts** | `kapson.com/b/{brandSlug}` (e.g. `/b/kapkids`, `/b/kap-men`, `/b/tommy-hilfiger`, `/b/puma`) | Optional custom subdomains (`kapkids.kapson.com`) | Public + Zone A (`CustomerAuth`) |
| **Store Locator / Nearby Store** | `kapson.com/stores` (and header store-picker modal) | `kapson.com/stores` | Public + Zone A |
| **Careers & Candidate Onboarding** | `kapson.com/careers` (replaces/aliases `/kapson_home`), `/careers/{slug}`, `/onboarding` | `careers.kapson.com` | Public + Zone B (`Candidate` portal) |
| **Unified Management Hub** | **`kapson.com/kapmanage`** | **`manage.kapson.com`** *(configurable via `ManagementPortal:Host` / `BasePath`)* | Zone B (`EnterpriseAuth`) — **Strict RBAC** |
| **Platform Admin Panel** *(reused HRMS Admin)* | `kapson.com/kapmanage/admin` *(or `/admin`)* | `admin.kapson.com` | Zone B (`AccountPortal.Platform`) |
| **HR & Payroll Portal** *(existing `kapson_hrms`)* | `kapson.com/kapmanage/hr` *(or `/hr`)* | `hr.kapson.com` | Zone B (`AccountPortal.Hr`) |
| **Retail ERP & Finance (`VISPL FinSys`)** | `kapson.com/kapmanage/erp` | `erp.kapson.com` | Zone B (`AccountPortal.Erp`) |
| **Store Operations, VM & Projects** | `kapson.com/kapmanage/ops` | `ops.kapson.com` | Zone B (`AccountPortal.Operations`) |
| **POS Terminal / Store Console** | `kapson.com/kapmanage/pos` | `pos.kapson.com` | Zone B (`AccountPortal.Pos`) |
| **Vendor / B2B Brand Portal** | `kapson.com/kapmanage/vendor` | `vendor.kapson.com` | Zone B (`AccountPortal.Vendor`) |
| **Asset Management Portal** *(Scope Doc §2.4)* | `kapson.com/kapmanage/assets` | `assets.kapson.com` | Zone B (`AccountPortal.AssetAdmin`) |
| **Customer & Enterprise Mobile APIs** | `kapson.com/api/store/v1/*` & `kapson.com/api/mobile/v1/*` | `api.kapson.com` | Zone A JWT / Zone B JWT + DB Gate |

### How Domain-Changeability Works in Code
- Introduce `PortalRoutingOptions` in `appsettings.json` / `TenantDomains` DB table (activating `TenantEntity.PrimaryDomain`, which is currently stored in SQL but only used by mobile tenant discovery).
- All links rendered in `/kapmanage`, emails (`CandidateLinks` / `VendorLinks`), and post-login redirects read from `IPortalUrlResolver` instead of hardcoded `/admin` or `/kapson_home` strings.
- Moving `/kapmanage` to `manage.kapson.com` becomes a **config + DNS/IIS/Ingress update** with zero Razor/controller rewrites.

---

## 2. `kapson.com` Storefront Architecture (Dynamic Branding + Nearby Store + Careers)

### 2.1 Dynamic Multi-Brand Engine (Reusing HRMS CareerSite CMS Pattern)
Just as `kapson_hrms` already lets `/admin/career-site` configure themes, colours, logos, hero sections, and visibility toggles per tenant (`CareerSiteEntity`, `ThemeTemplateEntity`, `MediaAssetEntity`), **`kapson.com` generalizes this into `BrandStorefrontConfig`** managed from `/kapmanage/admin/storefront`:

- **Default Storefront (`kapson.com`):** Multi-brand flagship showcasing all active brands, seasonal drops (`SS26`, `AW26`, `Festive`, `Core`), promotions, and brand tiles.
- **Dynamic Brand Experiences (`/b/{brandSlug}` or brand switcher bar):**
  - Examples: **KapKids**, **Kap Men**, **Tommy Hilfiger**, **Puma**, **US Polo**, **Pepe**, private labels — **100% DB-driven**, zero code deployment to add a new brand!
  - Per-brand configurable fields:
    - `BrandSlug`, `DisplayName`, `LogoMediaId`, `FaviconMediaId`
    - Theme palette (`PrimaryColor`, `AccentColor`, `SurfaceColor`, typography template)
    - Hero banners, campaign strips, lookbook sections (toggleable/orderable like `homeSections` in `kapson-career-site.json`)
    - Linked `merch.Brands` / `SubBrands` / `Categories` (automatically filters catalog to that brand's active SKUs)
    - Custom SEO metadata & optional custom domain/subdomain mapping
    - Store availability linkage (only show in-stock items for the user's selected nearby store if store-mode is active)

### 2.2 "Select Store Nearby" Architecture
- **Persistent Store Selector in Header:** Auto-detects via browser Geolocation API (with explicit user permission) OR manual Pincode / City / Store search.
- **What Selecting a Store Dynamically Updates:**
  1. **Brand availability:** Shows which brands (e.g., Tommy Hilfiger, Puma, KapKids) are physically stocked at that store.
  2. **Live SKU & Size stock:** Reads `StoreStockProjection` (cached in Redis when enabled) so out-of-stock sizes are clearly marked or offered via nearby warehouse/IST shipping.
  3. **Fulfillment modes:** *Click & Collect (In-Store Pickup)*, *Same-Day / Standard Delivery*, and future **30-minute delivery (`KAPSONS NOW`)** for stores flagged `IsDarkStoreEnabled = true`.
  4. **Store-level campaigns & timings:** Address, map pin, contact, store hours, and local festival offers.

### 2.3 Careers Page Integration
- The existing Kapson Careers experience (shown in your `/kapson_home` screenshot: **Home · About us · Open positions · Track my application · Find your role**) is mounted cleanly at **`kapson.com/careers`** (and linked from the storefront header/footer).
- Keeps **100% compatibility** with `kapson_hrms` Recruitment, Public Apply (`/api/public/v1/openings/*`), Candidate Activation, and 8-section Candidate Onboarding (`/onboarding`) — with zero leakage of internal `/kapmanage` routes to storefront visitors.

---

## 3. `/kapmanage` — Unified Strict-RBAC Management Hub

Visiting `kapson.com/kapmanage` (or future `manage.kapson.com`) provides a **single branded Enterprise Sign-In** (inspired by `VISPL FinSys` login: Company / Financial Year / Username / Password, plus separate *"Vendor / B2B Partner?"* link) and lands on a **RBAC-filtered Portal Launcher**:

```mermaid
flowchart LR
    U["Enterprise / Vendor User"] --> KM["kapson.com/kapmanage\n(Enterprise Auth Sign-In)"]
    KM --> CHECK{"Verify EnterpriseAuthDb:\n1. Active & Not Locked\n2. Non-Name Username Policy\n3. Tenant & Module Enabled\n4. Portal & Role Claims"}
    CHECK -->|"Denied"| DENY["Access Denied / Audit Logged"]
    CHECK -->|"Authorized"| HUB["/kapmanage Portal Launcher\n(Renders ONLY permitted portal cards)"]

    HUB -->|"Platform Role"| P1["Platform Admin (/admin)\nTenants · Brands CMS · RBAC · Mobile API Gates"]
    HUB -->|"HR Role"| P2["HR & Payroll (/hr)\nExisting kapson_hrms"]
    HUB -->|"ERP / Finance Role"| P3["Retail ERP & FinSys (/erp)\nInventory · Procurement · Accounts · Replenishment"]
    HUB -->|"Ops / VM / BD / Director"| P4["Operations, VM & Projects (/ops)\nKPIs · PSPD · Store Lifecycle"]
    HUB -->|"Store Cashier / Manager"| P5["POS Console (/pos)"]
    HUB -->|"External Brand Partner"| P6["Vendor / B2B Portal (/vendor)"]
    HUB -->|"Facility / Asset Team"| P7["Asset Management (/assets)"]
```

### Strict RBAC & Scope Enforcement Model
Extending `Vispl.HRManagement.Identity` (`AdminIdentityDbContext`, `HrRole`, `RolePermissionEntity`, `PermissionMatrix.razor`) with the multi-dimensional scoping visible across `VISPL FinSys` screenshots:

1. **Portal Isolation (Preserved & Extended from `PortalSeparationTests`):**
   - `AccountPortal` enum expands cleanly:
     - `0 = Platform` (Vertex Super-Admin — `/admin`)
     - `1 = Hr` (HR Portal — `/hr`)
     - `2 = Employee` (Employee Self-Service & Mobile App)
     - `3 = Candidate` (External Applicant Onboarding)
     - `4 = Erp` (Head-Office Retail ERP & `VISPL FinSys` — `/erp`)
     - `5 = Operations` (Store Ops, VM/PSPD, BD, Projects, Director — `/ops`)
     - `6 = Pos` (Store Cashier / Touch POS — `/pos`)
     - `7 = Vendor` (External Brand / B2B Portal — `/vendor`)
     - `8 = AssetAdmin` (Separate Asset & Maintenance Portal — `/assets`)
   - Users **cannot** cross portal boundaries unless explicitly granted multi-portal access (e.g., a Director with read-only `Operations` + `Erp` dashboards); `/admin` remains strictly isolated to `AccountPortal.Platform`.
2. **Fine-Grained Permission Catalog (Extending `HrPermissionCatalog`):**
   - Keep all existing ~70 HR/Employee permissions intact.
   - Add domain permission groups:
     - `STOREFRONT.*` (manage dynamic brands, themes, banners, nearby-store directory, publish)
     - `MERCH.*` (manage brands, seasons, size sets, colours, brand mappings, 7-section garment item master, SKU/EAN rules)
     - `PROC.*` (buying plans, PO create/approve, SO import, GRN receive, 3-way match override, PI post)
     - `INV.*` (stock summary, opening stock, material issue, stock transfer/IST, stock adjustment, replenishment config/control — *note Scope Doc RP-07: auto-replenishment control strictly restricted to KAPSONS Operations roles*)
     - `FIN.*` (CoA, vouchers, journal/payment approval, GST/TCS, Balance Sheet/P&L, Bank Reconciliation, Year-End Close/Reopen)
     - `POS.*` (billing, normal/exchange/damaged return approval, dual-MRP override, shift close)
     - `VM.*` / `PROJ.*` / `BD.*` (PSPD view/configure, mannequin & window approval, BD location studies, Projects checkpoints)
     - `VENDOR.*` (own-brand-only PO/SO view, sales & ranking dashboard — row-level filtered by `AllowedBrandIds`)
     - `ASSET.*` (fixed asset registry, maintenance tickets)
3. **Organizational Data Scoping (From `VISPL FinSys` Context Bar):**
   - Every Enterprise user assignment carries optional scope bindings in `EnterpriseAuthDb`:
     - `AllowedCompanyIds` (e.g., VISPL India Pvt Ltd / Kapson Retail)
     - `AllowedBranchOrStoreIds` (All branches vs. specific store/warehouse)
     - `AllowedBrandIds` (mandatory for `Vendor` portal; optional for category buyers handling Denim vs. Shirts vs. T-Shirts per Scope Doc §3.1/§7.3)
     - `AllowedFinancialYears` (FY lock enforcement when a year is closed)
   - Every query and API controller enforces `(TenantKey, CompanyId, StoreId/BrandId)` scope from the verified server-side claims — never trusting client-supplied IDs.
4. **Non-Name Username Enforcement (Scope Doc §4.4 / Table 16):**
   - Add a custom `IUserValidator<EnterpriseUser>` rejecting usernames that contain the user's legal first or last name (case-insensitive substring check) and defaulting to opaque structured codes (e.g., `KPS-FIN-0041`, `KPS-STR04-POS2`, `VND-PEPE-01`).
5. **Reused & Extended Admin Panel (`/admin`):**
   - Keeps all 10 existing cards in [AdminDashboard.razor](file:///F:/projects/deploymentadvancekapson/kapson/kapson/Vispl.HRManagement.UI/Components/Admin/Pages/AdminDashboard.razor) (Clients/Tenants, Career Site, HR Masters, Jobs, Media, Accounts, Roles, Leave Policies, Holidays, Shifts + Mail + Company Policies).
   - Adds new Admin Control Plane sections:
     - **Storefront & Dynamic Brands CMS** (manage `kapson.com`, KapKids, Kap Men, Tommy, Puma themes, banners, store visibility)
     - **Stores, Warehouses & Serviceability** (manage store groups, geo-coordinates, pincodes, dark-store flags)
     - **Module & Mobile API Switches** (per-tenant / per-portal enable toggles for HRMS, ERP, POS, Vendor, Storefront, and Mobile APIs)
     - **System & Security Audit Log** (unified view matching `VISPL FinSys` Administration → Audit Log)

> **Pending Refinement Note (`VISPL FinSys` `user-management.html`):**  
> Because `https://kapsons.wandstand.com/VisplFin/user-management.html` was blocked by FortiGuard (`Newly Observed Domain`) during analysis, please save/drop that HTML (or a screenshot of `user-management.html` and `role-management.html`) into `docs2/`. Once provided, we will align exact UI columns, status filters, company/branch assignment widgets, and approval-limit fields with `VISPL FinSys`.

---

## 4. Mobile App API Layer (Auth + DB-Gated Pipeline)

All mobile apps (existing **Employee MAUI app**, **HR MAUI app**, future **Customer Shopping / KAPSONS NOW app**, **Operations/Director Mobile Reporting app**, and **Mobile/Touch POS**) pass through a strict, uniform middleware pipeline:

```mermaid
flowchart LR
    REQ["Mobile / POS API Request\n(Bearer JWT + X-Device-Id + X-App-Id + X-App-Version)"]
    MW1["1. Edge / Rate Limiter\n(Memory → Redis)"]
    MW2["2. JWT Signature & Expiry\n(Customer Key vs Enterprise Key)"]
    MW3["3. DB Channel & App Gate\n• Tenant MobileApiEnabled?\n• AppVersion >= Minimum?\n• User IsActive & MobileAccessEnabled?\n• Device Not Revoked?"]
    MW4["4. Portal & RBAC Scope Check\n• AllowedPortal matches route?\n• Permission claim + Store/Brand scope?"]
    CTL["Versioned Controller\n(/api/store/v1/* | /api/mobile/v1/* | /api/pos/v1/*)"]

    REQ --> MW1 --> MW2 --> MW3 --> MW4 --> CTL
```

- **Zero-trust DB toggle:** If an admin flips off `TenantChannelPolicies.ErpMobileReportingApiEnabled` OR disables `User.MobileAccessEnabled` in `/admin`, active mobile sessions are blocked on the very next request (checked via cached policy + short-lived JWT + Redis revocation list when enabled), matching the exact live-revocation behavior already implemented in [HrIdentityExtensions.cs](file:///F:/projects/deploymentadvancekapson/kapson/kapson/Vispl.HRManagement.Identity/Shared/HrIdentityExtensions.cs#L99-L120).
- **Contract-first (`NotReadyProxy` pattern):** Reuse the `Vispl.HRManagement.Api` + `NotReadyProxy` (`501`) + `ApiSurfaceTests` + `ImplementedEndpoints` pattern so mobile/POS client contracts can be finalized early while modules roll out incrementally without silent regressions.
