# 01 — Database & Two-Tier Auth Separation Architecture

> **Goal:** Physically isolate high-volume public shoppers/orders from internal Enterprise ERP/HRMS/Finance data, enforce **2-DB authentication separation**, preserve every existing `kapson_hrms` table and migration untouched, and design cleanly for Garment Retail ERP (`Kapsons_Retail_ERP_Scope_Document.docx` + `VISPL FinSys`).

---

## 1. Physical Database Topology (4-Database / 2-Zone Model)

To support **millions of storefront users and orders** while maintaining **strict enterprise security and compliance (DPDP Act, GST/TCS/IFRS auditability)**, persistence is split into **two isolated security zones**, each with its own **2-DB separation (Identity DB + Domain DB)**:

| Zone | Database | Purpose | Scale Profile | Managed By |
|---|---|---|---|---|
| **Zone A (Public Commerce)** | **`KapsonCustomerAuthDb`** | Shopper identities (phone OTP, email/password, OAuth/SSO), shopper refresh tokens, device sessions, MFA/lockout, consent & DPDP logs | Millions of accounts; high read/login spikes during sales | `CustomerIdentityDbContext` |
| **Zone A (Public Commerce)** | **`KapsonStoreDb`** | Storefront CMS & dynamic brand themes, storefront catalog read-model, nearby-store availability cache, customer profiles/addresses, wishlists, carts, online orders, payments, returns, loyalty points | Millions of rows; massive read-heavy catalog + bursty checkout writes | `StorefrontDbContext` |
| **Zone B (Enterprise)** | **`KapsonEnterpriseAuthDb`** *(evolves `AdminIdentityDbContext`)* | Internal users (`Platform`, `Hr`, `Employee`, `Candidate`, `Erp`, `Pos`, `Vendor`, `AssetAdmin`), roles, fine-grained permissions, company/branch/store/brand access scopes, DB-driven Mobile API switches, refresh tokens, audit log | Thousands of internal/brand users; strict RBAC & compliance | `EnterpriseIdentityDbContext` *(extended from `AdminIdentityDbContext`)* |
| **Zone B (Enterprise)** | **`KapsonEnterpriseDb`** *(or split into **`VisplHRManagement`** + **`KapsonErpDb`**)* | **HRMS (`VisplHRManagement`)**: existing 59 tables untouched (`employee`, `payroll`, `platform`, `recruitment`, `workforce`). **Retail ERP (`KapsonErpDb`)**: Finance/FinSys, Garment Masters, Procurement, Inventory/Lots/FIFO, Replenishment/IST, POS Ledger, VM/PSPD, BD/Projects, Assets, Vendor Portal | Transactional ACID core; high-write POS & stock ledger | Separate `DbContext` per bounded context (`HrManagementDbContext`, `FinanceDbContext`, `InventoryDbContext`, `ProcurementDbContext`, `PosDbContext`, `OperationsDbContext`, `AssetsDbContext`) |

> **Day-1 Dev Flexibility:** In local development, all 4 databases can run on one SQL Server instance (`localhost` / `localhost\SQLEXPRESS`) via 4 distinct connection strings (`ConnectionStrings:CustomerAuth`, `ConnectionStrings:Storefront`, `ConnectionStrings:EnterpriseAuth`, `ConnectionStrings:HrManagement`, `ConnectionStrings:EnterpriseErp`). Moving them to separate SQL servers, Azure SQL Elastic Pools, or read-replica clusters requires **only connection-string changes — zero code changes**.

```mermaid
flowchart LR
    subgraph ZoneA["Zone A — Customer / Storefront DBs"]
        CA[("KapsonCustomerAuthDb\n• CustomerUsers (OTP/Email/OAuth)\n• CustomerRefreshTokens\n• CustomerDevices\n• ConsentAudit")]
        CS[("KapsonStoreDb\n• BrandStorefronts & Themes\n• StoreLocations (Geo/DarkStore)\n• CatalogProjection (SKU/Price)\n• StoreStockProjection\n• Carts & Reservations\n• OnlineOrders & Payments\n• LoyaltyLedger")]
    end

    subgraph ZoneB["Zone B — Enterprise Auth & ERP/HRMS DBs"]
        EA[("KapsonEnterpriseAuthDb\n• EnterpriseUsers (Non-Name Rule)\n• Portal & Module Grants\n• RolePermissions & OrgScopes\n• MobileApiAccessSwitches\n• SecurityAuditLog")]
        HR[("VisplHRManagement (Existing)\n• platform.* (Tenants, CareerSite)\n• employee.* · payroll.*\n• recruitment.* · workforce.*")]
        ERP[("KapsonErpDb (New Bounded Contexts)\n• master.* (Brand/SKU/Size/Colour)\n• proc.* (PO/SO/GRN/PI)\n• inv.* (Lots/FIFO/IST/Replenish)\n• pos.* (Counter Bills/Returns)\n• fin.* (CoA/Vouchers/TCS/BS)\n• vm.* · proj.* · asset.*")]
    end

    ERP -->|"Async Outbox Sync\n(Published Catalog, MRP, Store Qty)"| CS
    CS -->|"Async Order Outbox\n(Paid Online Orders & Returns)"| ERP
    HR <-->|"Read/Apply API\n(Published Jobs & Applications)"| CS
    EA -.->|"Zero FK / Strict Isolation"| CA
```

---

## 2. Two-DB Authentication Separation Details

Why keep **Customer Auth** and **Enterprise Auth** completely separate (reusing the same proven ASP.NET Core Identity + JWT + Cookie architecture pattern from `Vispl.HRManagement.Identity`)?

1. **Blast-Radius & Security Isolation:** A credential-stuffing attack or traffic spike on `kapson.com` during a festival sale can never lock out, throttle, or expose internal Finance/HR/POS/Admin accounts.
2. **Different Identity Rules:**
   - **Customer Auth (`KapsonCustomerAuthDb`):** Phone-OTP / email-first, social login optional, guest-cart merge, relaxed passwordless UX, long-lived mobile refresh tokens, zero ERP permissions.
   - **Enterprise Auth (`KapsonEnterpriseAuthDb`):** Enforces Scope Doc §4.4 (**usernames must never be based on a person's name** — e.g., opaque employee/role codes like `KPS-INV-0142`, validated against `FirstName`/`LastName` at account creation), strict 10+ char password complexity, 5-attempt lockout, forced first-login change, mandatory `AccountPortal` separation, Company/Branch/Store/Brand/FY claim scoping, and separate cookie/JWT signing keys.
3. **Separate Cryptographic Boundaries:**
   - Distinct Data Protection `ApplicationName` and key ring for Customer vs. Enterprise.
   - Distinct JWT Issuer/Audience/Signing Keys (`kapson.customer.api` vs. `vispl.enterprise.api`). A Customer JWT can never validate against an Enterprise/POS/HR/Admin endpoint even if a route guard is misconfigured.
   - Host-only cookies with unique names (`__Host-Kapson.Store.Auth.v1` vs. `__Host-Kapson.Manage.Auth.v1`).

---

## 3. Schema Design by Bounded Context

### 3.1 Zone A — `KapsonStoreDb` (Storefront & Customers)

| Schema | Key Tables | Purpose |
|---|---|---|
| `cms` | `BrandStorefronts`, `BrandThemes`, `StorefrontBanners`, `StorefrontSections`, `NavigationMenus`, `MediaAssets` | Dynamic branding (`kapkids`, `kap-men`, `tommy-hilfiger`, `puma`, custom slugs/subdomains, colours, logos, hero banners, curated collections — reusing the proven `CareerSiteEntity` + `ThemeTemplateEntity` CMS pattern) |
| `store` | `StoreDirectory`, `StoreServiceabilityPincodes`, `StoreBrandAvailability` | Physical stores & future dark stores with `Latitude`/`Longitude`, serviceable pincodes, operating hours, pickup/30-min *KAPSONS NOW* capability, and brands stocked at each store |
| `catalog` | `CatalogProducts`, `CatalogSkus`, `CatalogMedia`, `StoreSkuAvailability`, `ActivePromotions` | Denormalized, read-optimized projection synced asynchronously from `KapsonErpDb` (indexed for faceted search by brand, store, gender, category, season, fit, colour, size, price) |
| `customer` | `CustomerProfiles`, `CustomerAddresses`, `Wishlists`, `SavedStores` | Shopper profile, saved delivery addresses, preferred nearby store |
| `checkout` | `Carts`, `CartItems`, `StockReservations`, `OnlineOrders`, `OnlineOrderLines`, `PaymentTransactions`, `OnlineReturns`, `OrderOutbox` | High-concurrency cart & order capture; `OrderOutbox` reliably forwards confirmed orders to `KapsonErpDb` (for inventory deduction, store/dark-store fulfillment, and accounting) |
| `loyalty` | `LoyaltyAccounts`, `LoyaltyPointsLedger`, `CouponRedemptions` | CRM Loyalty points & campaign redemption (Scope Doc Module #6 & #7) |

### 3.2 Zone B — `VisplHRManagement` (Existing HRMS — Untouched Baseline)
Keep the existing **59 tables & 29 migrations** (`platform`, `employee`, `payroll`, `recruitment`, `workforce`) in `HrManagementDbContext` completely intact so Phase 1 Module #3 (**HR & Payroll**) and the Careers/Onboarding backend remain 100% stable and backward-compatible.
- Add only a lightweight `TenantModuleEntitlements` / `TenantDomains` extension in `platform` (or `EnterpriseAuthDb`) for platform-wide control from `/admin`.
- **Naming separation rule:** Existing `workforce.GatePasses` remains exclusively for *employee off-site gate passes*; goods-inward gate passes live under `proc.GoodsGatePasses` in `KapsonErpDb`.

### 3.3 Zone B — `KapsonErpDb` (Retail ERP + `VISPL FinSys` Bounded Contexts)

Each domain owns a dedicated SQL schema and its own EF Core `DbContext` + dedicated `__EFMigrationsHistory` table:

| Schema | `DbContext` | Key Tables (Synthesizing Scope Doc + `VISPL FinSys`) |
|---|---|---|
| `org` | `ErpCoreDbContext` | `Companies`, `Branches`, `Warehouses`, `Stores` (linked to `StoreGroups` & `WarehouseStoreGroups`), `FinancialYears`, `CompanyFyMappings`, `CostCentres`, `Currencies`, `FxRates`, `FxRateAlerts` |
| `merch` | `MerchandiseDbContext` | `Brands` (incl. `CountryOfOrigin` — intl country = separate brand per §4.3, `OwnershipType`: ThirdParty vs OwnBrand, `BrandSlug` for storefront), `SubBrands`, `Seasons` (`AW`, `SS`, `CORE`, `FST` + fresh-season windows), `ItemCategories`, `ItemSubCategories`, `ItemGroups` (default Sales/Purchase/Inventory/COGS GL accounts), `Colours` (colour-wheel hex), `SizeSets`, `Sizes` (multi-standard e.g. UK7 / Indian 26), `BrandColourMappings`, `BrandSizeMappings`, `Fabrics`, `UnitsOfMeasure`, `HsnSacCodes`, `ItemTaxCategories`, `GarmentStyles` (numeric Product No., Core vs Fashion, predefined Grade e.g. `A+`, 7-section FinSys attributes), `Skus` (predefined SKU per style × colour × size, auto own-brand EAN/SKU series), `PriceLists` |
| `proc` | `ProcurementDbContext` | `Vendors` (brand contacts routed by category e.g. denim/shirts/t-shirts), `BuyingPlans` (fit-wise seasonal forecast), `PurchaseOrders`, `PurchaseOrderLines` (store-wise qty, MOQ, ±tolerance %), `BrandSalesOrders` (ingested via FTP/email), `FtpEmailInboxLogs`, `GoodsGatePasses` (`PR-07`), `GoodsReceiptNotes`, `GrnLines` (3-way match vs PO Basic Rate & MRP + over-supply tolerance flag/block), `PurchaseInwards`, `PurchaseBills` (auto **TCS** calculation) |
| `inv` | `InventoryDbContext` | `StockLots` (**unique Lot Code per purchase bill**, bill date for FIFO ageing, Basic Rate, MRP), `StockPieces` / `LotBalances` (lot × SKU × warehouse/store qty, `rowversion` concurrency), `StockLedger` (immutable append-only movement log: Opening Stock, GRN/PI, POS Sale, Return, IST Out/In, Material Issue, Adjustment), `InterStoreTransfers` (enforcing **45-day location ageing rule** & brand-info notification), `ReplenishmentRules` (per SKU × store: `MinStock`, `MaxStock`, `ReplenishmentWindowDays`, `WeekCover`), `ReplenishmentRuns` & `AutoReplenishmentQueue` (fresh-period auto PO vs IST vs Buyer Review) |
| `pos` | `PosDbContext` | `PosTerminals`, `PosShifts`, `PosBills`, `PosBillLines` (FIFO lot allocation + dual-MRP selection record), `PosReturns` (Normal / Exchange / Damaged with item-verification scan), `Promotions`, `PromotionRules` (Core vs Fashion discount caps) |
| `fin` | `FinanceDbContext` | `ChartOfAccounts` (hierarchical Dr/Cr/Postable), `PlGroups`, `BalanceSheetGroups`, `TaxCodes` (GST/TDS/TCS), `BankCashAccounts`, `NarrationMasters`, `Vouchers` (Journal, Payment, Receipt, Purchase, Sales, Opening Entry, GRNI auto-postings), `VoucherLines`, `Budgets`, `BankReconciliations`, `YearEndClosures` |
| `vm` | `OperationsDbContext` | `StoreLayouts` (floor area sq ft per brand/category/zone), `PspdSnapshots` (automated daily profit ÷ sq ft by store/category/sub-category/product/brand), `MannequinOutfits`, `WindowLayoutSubmissions` (photo + AI comparison score + approval workflow), `StoreKpiTargets` (daily/weekly/yearly), `OperationalAlerts` |
| `proj` | `OperationsDbContext` | `BdLocationStudies` (country/state/city research, photos, reminders, AI location score), `StoreProjects`, `ProjectCheckpoints`, `ProjectWeeklyTasks`, `ProjectApprovals` (BD → Projects → Operations handover chain) |
| `asset` | `AssetsDbContext` | `FixedAssets` (ACs, computers, POS hardware, fixtures), `AssetAssignments` (store/office), `MaintenanceTickets`, `AmcContracts` |
| `compliance` | `OperationsDbContext` | `CsFilings`, `StatutoryAgendas`, `ConversationRoutingTickets` (agent-based department routing) |
| `integration` | `ErpCoreDbContext` | `OutboxMessages`, `InboxMessages` (idempotent event delivery between `KapsonErpDb`, `KapsonStoreDb`, `VisplHRManagement`, FTP/Email, and AI/Security webhooks) |

---

## 4. DB-Driven Mobile App & Channel Feature Gates

Per your requirement (*"leave room for mobile app API layer passing through auth layer if enabled in DB"*), gating is enforced at **three DB levels** inside `KapsonEnterpriseAuthDb` (and mirrored for Customer apps in `KapsonCustomerAuthDb`):

1. **Tenant / Platform Level (`TenantChannelPolicies`):**
   - `CustomerWebEnabled`, `CustomerMobileApiEnabled`
   - `HrPortalEnabled` *(already exists on `TenantEntity`)*, `HrMobileApiEnabled`, `EmployeeMobileApiEnabled`
   - `ErpPortalEnabled`, `ErpMobileReportingApiEnabled`, `PosApiEnabled`, `VendorPortalEnabled`, `AssetsPortalEnabled`
   - `MinimumAppVersion` per app head (`kapsons-shop`, `kapsons-employee`, `kapsons-hr`, `kapsons-ops`, `kapsons-pos`)
2. **User Account Level (`EnterpriseUsers` / `AdminUser`):**
   - `MobileAccessEnabled` *(already exists on `AdminUser`)* — must be `true` for any mobile token issuance or refresh.
   - `AllowedApiChannels` / `AccountPortal` — ensures an employee account cannot obtain POS or Vendor API tokens, and turning off access invalidates tokens immediately on refresh/validation.
3. **Device Level (`RegisteredDevices` — currently `NotReadyProxy` in HRMS, promoted to real table):**
   - Device binding, revocation, push token, last seen, OS/app version — enforced in `MobileAuthController` and JWT validation middleware.

---

## 5. Crucial Data Integrity & Compliance Rules (Carried Over + Added)

- **Multi-Tenant Ready:** Every table in `KapsonEnterpriseDb` and `KapsonStoreDb` carries `TenantKey` (default `kapson`) + `RowVersion` (`timestamp`) for optimistic concurrency.
- **SQL-Level Integrity:** Adopt the `HrManagementDbContext.Integrity.cs` discipline for ERP tables: `RESTRICT` (`NO ACTION`) FKs, `CHECK` constraints (non-negative stock where disallowed, `MaxStock >= MinStock`, `BasicRate <= Mrp`, balanced voucher `SUM(Dr) = SUM(Cr)` enforced at posting service + verification query, valid GST/HSN/TCS rates).
- **Encryption at Rest for PII/Secrets:** Reuse `ISensitiveValueProtector` (ASP.NET Core Data Protection) for Aadhaar, bank account numbers, vendor FTP passwords, and payment gateway tokens; mask on read.
- **Valuation Flexibility:** Support both **FIFO (Lot-wise by Purchase Bill)** — mandatory for Kapson retail garments & POS per Scope Doc §6.3 — and **Weighted Average** (shown in `VISPL FinSys` Item Master & Stock Summary for consumables/non-lot items).
- **Timezone Safety:** Store timestamps in `datetimeoffset` (UTC) and resolve business calendar dates (POS business day, 45-day IST ageing, fresh-season window, attendance) via `ITenantClock` using `TenantEntity.TimeZoneId` / `Store.TimeZoneId`.
