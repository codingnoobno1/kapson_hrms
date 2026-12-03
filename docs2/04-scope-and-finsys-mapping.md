# 04 — End-to-End Scope Mapping (`Retail ERP Scope Doc` ↔ `VISPL FinSys` ↔ `kapson_hrms` ↔ `kapson.com`)

> **Purpose:** Complete traceability mapping of every module, requirement, channel, and integration in [Kapsons_Retail_ERP_Scope_Document.docx](file:///F:/projects/deploymentadvancekapson/Kapsons_Retail_ERP_Scope_Document.docx) against:
> - What is **already built** in `kapson_hrms` (`11734cf`)
> - What is **already prototyped/designed** in `VISPL FinSys` ([docs2/images refferenced](file:///F:/projects/deploymentadvancekapson/kapson/docs2/images%20refferenced))
> - What must be **built or extended** for `kapson.com` + `/kapmanage` + Retail ERP

---

## 1. Inventory of `VISPL FinSys` Reference Screens Reviewed (28 Screenshots)

| Screenshot(s) | Screen / Module | Key Capabilities Observed | Alignment with Kapson Retail ERP |
|---|---|---|---|
| `012422` | Login (`VISPLFS` v4.8) | Multi-company, Financial Year, Language, Username/Password, **`Sign in to Vendor / B2B Portal`**, Register/Track vendor, GST/TDS/TCS/IFRS | Directly models `/kapmanage` + `/vendor` entry UX (must add non-name username validator per Scope Doc §4.4) |
| `012502`, `012528` | Executive Financial Dashboard | Entity/Period/Currency/Prior-Year switcher, AR Overdue & AP Due & Budget Variance alerts, KPI cards, monthly Revenue/Expense/Margin chart, PDF/Excel export | Strong foundation for Module #4 (Accounts) & Director executive dashboards |
| `012539`, `013120`, `013131` | Chart of Accounts & Balance Sheet | Hierarchical CoA (Level 1–3, Dr/Cr, Postable), IFRS Statement of Financial Position, Working Capital, Current Ratio, Debt/Equity, Trial Balance | Covers core Accounting backbone (Module #4); add TCS automation on brand purchase bills |
| `012549` | Currency Master | ISO 4217 multi-currency registry, auto FX rate sync, rate-movement threshold alerts | Ready for international brands / multi-currency finance |
| `012601`, `012730`–`012831` | **Item Master (7-Section Garment Wizard)** | 1. Classification (`Garment · style with colour × size SKUs`, Brand, Category/Sub-category, Account Group) · 2. Style details (Season, Gender, Age, Fabric/GSM, Fit, Pattern, Occasion, Origin) · 3. Colour × Size SKU matrix · 4. Units/Packing/MOQ · 5. Pricing/MRP/HSN/GST · 6. Accounting GL mapping · 7. Inventory control (Valuation, Min/Max, Reorder, Warehouse, Track Batches) | **~75% aligned with Kapson Merchandise Masters!** **Deltas to add:** predefined numeric Product No. → SKU formula, Core vs. Fashion flag, predefined Grade (`A+`), Brand-to-Kapson Colour/Size mapping tables, **FIFO Lot-per-bill** option alongside Weighted Average, auto own-brand EAN series |
| `012625`, `012641`, `012703`, `012713` | Item Groups, Brands, Seasons | Hierarchical Item Groups with default Sales/Purchase A/C; Brands with Manufacturer & Country of Origin; Seasons (`AW25`, `AW26`, **`CORE · never out of stock`**, `FST26`, `SS25`, `SS26`) with selling windows | Directly maps to Scope Doc §4.1, §4.3 (country-specific brand), and §8.2 (fresh season windows + Core vs Fashion) |
| `012941`, `012951` | HSN / SAC Codes | HSN/SAC registry with Chapter, India GST %, Compensation cess | Ready for Indian GST compliance across garment categories |
| `013015`, `013027`, `013054`, `013103`, `013150`, `013201` | GRN, Stock Summary, Material Issue, Opening Stock | Barcode scan line entry, PO reference, **live Accounting Effect preview (`Dr 1300 Inventory / Cr GRNI` & `Opening balance equity`)**, Stock Summary with **At/Below Reorder, Out of Stock, Over Max**, filter by Warehouse/Group/Category/Season/Colour/Size | Strong base for Inventory & Stock Transactions! **Deltas to add:** Gate Pass scan before GRN (`PR-07`), 3-way match on Basic Rate & MRP + over-supply tolerance block (`PR-08/PR-10`), unique Lot Code per purchase bill, 45-day IST eligibility rule, automated Replenishment decision engine |
| *Sidebar visible (`012641`, `013015`)* | Full FinSys Menu | Masters (12), Inventory (14), Stock (6), Trade Reports (6), Budget, Vouchers, Financial Reports (11), Administration (`User Management`, `Role Management`, `Audit Log`, `Year-End Close`, `Carry Forward`, `Reopen Year`, `System Settings`, `Vendor / B2B Portal`) | Provides the blueprint for `/kapmanage/erp` shell (multi-tab workspace + Company/Branch/FY/Currency top context bar) |

---

## 2. Phase 1 Modules Mapping (11 Modules)

| # | Scope Doc Module | `kapson_hrms` (`11734cf`) | `VISPL FinSys` Prototype | New Target Portal & DB | Gap / Work Required |
|---|---|---|---|---|---|
| 1 | **Procurement, Merchandise & Inventory** (`PM-01..08`, `PR-01..10`, `AU-01..04`) | None *(HR Masters only)* | Item Master (7-step), Brands, Seasons, Colours, Size Sets, HSN, Warehouses, GRN, Stock Transfer, Opening Stock, Stock Summary | `/kapmanage/erp` (`merch`, `proc`, `inv` in `KapsonErpDb`) | Build backend + add Brand Colour/Size mapping, Excel brand import, PO→SO FTP/email parser, Gate Pass→GRN 3-way match (Rate+MRP) & tolerance block, Lot-per-bill FIFO, own-brand auto EAN/SKU, Core vs Fashion, Grade (`A+`) |
| 2 | **Supply Chain Management** | None | Warehouses & Stock Transfer UI | `/kapmanage/erp` (`org`, `inv`) | Add Warehouse + Store grouping; close detailed SCM rules with KAPSONS |
| 3 | **Payroll (HR & Payroll)** | **BUILT & PRODUCTION-READY** (8-section Employee Master, Recruitment, Onboarding, Attendance, Shifts, Leave, Loans, Grade Salaries, Payroll, Bank Transfers, Org Chart, HR & Employee MAUI apps) | None | `/kapmanage/hr` (`VisplHRManagement`) | Plug into `/kapmanage` launcher + enforce non-name username policy + link Payroll journal summary to `FinanceDbContext` |
| 4 | **Accounts & Finance** | Bank accounts & payroll advice only | **Extensive UI prototype** (CoA, Vouchers, Dashboard, Multi-currency, Balance Sheet, P&L, Cash Flow, AR/AP Ageing, Bank Reco, Year-End Close) | `/kapmanage/erp` (`fin` in `KapsonErpDb`) | Build full double-entry .NET backend + **automatic TCS** on brand purchase bills + GRNI/POS/Payroll auto-postings |
| 5 | **Point of Sale (POS)** (`SL-01..04`) | None | None | `/kapmanage/pos` + Local-first POS client (`pos` in `KapsonErpDb`) | Build Retail POS: barcode/EAN scan, FIFO selling, **dual-MRP pop-up**, Normal/Exchange/Damaged return with item verification, loyalty & promo engine |
| 6 | **CRM – Loyalty Management** | None | Customer master only | `KapsonStoreDb` (`loyalty`) + POS API | Gather loyalty earn/burn/tier rules with KAPSONS; share wallet across POS & `kapson.com` |
| 7 | **Discount / Promotion / Scheme Campaigns** | None | Price Lists only | `/kapmanage/erp` (`pos.Promotions`) synced to POS & `kapson.com` | Build Fashion (higher) vs. Core (lower) discount rules, festival campaigns, store/brand-targeted schemes |
| 8 | **Stock Replenishment** (`RP-01..07`, `PL-01..03`, `AU-06..07`) | None | Min/Max & Reorder Level fields on Item Master + Reorder/Over-Max filter in Stock Summary | `/kapmanage/erp` + Worker (`inv`) | Build fresh-season window rule, auto-PO (no approval), **45-day location rule** for IST (brand informed only), cost-analysis screener, max-stock ceiling, strict KAPSONS-only Operations control |
| 9 | **Mobile Reporting** | Pattern built (`Mobile.Client` + HR/Employee MAUI + SignalR + KPIs) | Financial/Inventory/Sales/Purchase dashboards in web UI | Mobile API (`/api/mobile/v1/ops/*`) + MAUI Reporting App (DB-gated) | Build Operations/Director KPIs (daily/weekly/yearly targets), push/pull alerts, AI flaw alerts |
| 10 | **Mobile & Touch POS** | MAUI build & APK pipeline built ([deploy.ps1](file:///F:/projects/deploymentadvancekapson/kapson/kapson/deploy/deploy.ps1)) | None | Touch POS App → `/api/pos/v1/*` (DB-gated) | Build touch billing UI over shared POS REST API + offline queue |
| 11 | **Vendor / B2B Portal** (`PL-04`, `RP-06`) | Portal separation & MailSender pattern built | Login entry + Vendor/B2B menu item | `/kapmanage/vendor` (`AccountPortal.Vendor`) | Build brand-scoped sales/chart dashboard, automated ranking reports & category-contact emails (denim/shirts/t-shirts), PO/SO FTP/email exchange status |

---

## 3. Phase 2 Modules & Additional Functional Areas Mapping

| Category | Scope Area | Target Portal / Service | Architectural Placement |
|---|---|---|---|
| **Phase 2 (#12–17)** | Order Processing, Logistics & Warehouse Mgmt, Budgets Mgmt, Automatic PO System, Quotation Mgmt, Production Planning (own-brand in-house, direct bill without PO) | `/kapmanage/erp` (`proc`, `inv`, `fin`, `mfg`) | Plugs into same `KapsonErpDb` masters; `Budget Setup` already prototyped in FinSys; confirm Phase 1 vs Phase 2 boundary for Automatic PO |
| **Visual Merchandising (`VM-01..06`)** | Automated **PSPD**, store floor layouts, mannequin outfit approvals (replacing WhatsApp), AI window-layout comparison | `/kapmanage/ops` (`vm` schema) + AI service webhook | Uses POS daily profit + `StoreLayouts` sq ft; photos via `IMediaStorage` |
| **Store Lifecycle (§5.1)** | **BD** (location science, photos, reminders) → **Projects** (Director checkpoints, weekly tasks, AI approvals 12 wks post-handover) → **Operations** | `/kapmanage/ops` (`proj` schema) | Shared handover record carrying photos/targets/approvals forward without re-entry |
| **Admin / Asset Management** | Fixed assets (ACs, computers, equipment) + maintenance | **`/kapmanage/assets`** (separate portal per §2.4, `asset` schema) | Distinct from `/admin` (Vertex Platform Admin) and `/hr` |
| **Online (`KAPSONS.com`)** | Dynamic-brand storefront (KapKids, Kap Men, Tommy, Puma) + Nearby Store + Careers + Director website analytics + future dark stores & **KAPSONS NOW** (30-min delivery) | **`kapson.com`** (`KapsonStoreDb` + `KapsonCustomerAuthDb`, repo `kapson.com.git`) | Separate high-scale stateless tier syncing catalog/stock/orders asynchronously with `KapsonErpDb` |
| **IT & Security / AI** | Customer tracking, footfall, object detection, AI location/window/operations flaw alerts | External AI/CV microservices → `/api/integrations/v1/ai/*` | Decoupled from core .NET ERP; pushes structured events/alerts into `OperationsDbContext` |
| **CS + Filing & Quality & System Tracking** | Company Secretarial basic agenda, Quality (TBD), Agent-based conversation routing to departments | `/kapmanage/ops` (`compliance` schema) | Lightweight workflow & ticket-routing module once requirements are confirmed |

---

## 4. Open Points & Risks to Close Before Coding Phase 1 ERP

From Section 13 of the Scope Document plus architectural cross-checks:

1. **SKU on MRP Change (Open Point #1 — Conflicting Discussions):** Confirm whether SKU stays constant (article distinguished by `MRP + Bill No.`) or changes when MRP changes. *Blocks `merch.Skus` & `pos.PosBills` key design.*
2. **Replenishment Window & 45-Day Rule (Open Points #2, #3, #4):** Confirm window length (10–15 days? per brand/category?), manual vs. week-cover min/max calculation, and exact interaction between replenishment window and 45-day IST rule.
3. **Missing Open Points #5–#14 in Scope Doc Table 18:** Rows 5–14 are currently blank in the `.docx` (including Open Point #5 referenced in §12.2 for Phase 1 Replenishment vs. Phase 2 Auto-PO boundary, PO over-supply tolerance block vs. warning rule `PR-10`, and confirming §2.5 *"Debugging actions and instruments"*).
4. **Underspecified Phase 1 Areas:** Detailed discovery still needed for **SCM (#2)**, **CRM/Loyalty (#6)**, **Accounts/Finance (#4)** statutory scope beyond TCS/GST, and **Quality**.
5. **`VISPL FinSys` `user-management.html` Parity:** Supply local copy/screenshot of `user-management.html` and `role-management.html` into `docs2/` (blocked by FortiGuard on this machine) to lock down exact User Management UI/fields before building `/kapmanage/admin/accounts`.

---

## 5. Recommended Phased Execution Roadmap (For `kapson.com.git`)

| Stage | Focus | Deliverables |
|---|---|---|
| **Stage 0 (Current)** | Architecture & Scope Sign-Off | Review these `docs2/*.md` blueprints, close Open Points #1–#5+, review `user-management.html` |
| **Stage 1 — Foundation & `kapson.com` Shell** | Repo setup in `kapson.com.git` | 2-Zone / 4-DB scaffolding (`CustomerAuth`, `Storefront`, `EnterpriseAuth`, `EnterpriseErp`), stateless & Redis/K8s/VMSS interfaces (Memory provider on Day 1), **`kapson.com`** dynamic-brand storefront + Nearby Store selector + Careers integration (`/careers`), **`/kapmanage`** RBAC portal launcher + extended `/admin` Control Plane + DB-gated Mobile API middleware |
| **Stage 2 — Retail Masters & Core Inventory** | `merch` + `inv` + `proc` | 7-section Garment Item Master (FinSys UX + Kapson SKU/Brand Mapping/Lot/FIFO rules), PO/SO/GRN/PI + 3-way match, Stock Summary, IST (45-day rule), Replenishment engine, Outbox sync to `kapson.com` catalog & nearby-store stock |
| **Stage 3 — POS, Vendor Portal, Finance & Ops** | `pos` + `vendor` + `fin` + `vm/proj/asset` | Local-first Store & Touch POS (FIFO + dual-MRP), Vendor/B2B Portal + FTP/email SO worker, FinSys Accounts/TCS/Balance Sheet, VM/PSPD, BD→Projects→Ops, Asset Portal, HRMS Payroll GL bridge |
| **Stage 4 — Scale-Out Activation** | Production traffic ramp | Enable Redis Cluster (`Cache:Provider = Redis`), CDN + Blob media storage, SQL Read Replicas, deploy Kubernetes Helm charts or VM Scale Sets, enable Mobile Reporting & Customer/KAPSONS NOW mobile apps |
