# Demo Runbook — First Employer Demonstration

Pre-demo checkpoint output for PKG-07 / PILOT-01 (see `docs/ACTIVE_TASK.md`). This is
demo preparation and dry-run evidence, not the PILOT-01 hardening package itself —
permissions, audit trail, CI Playwright and formal UAT are still future work.

## Preparation steps (before the demo)

1. Ensure Docker Desktop is running, then from the repository root:
   ```bash
   docker compose up -d --build
   ```
   Confirm all three containers are healthy: `docker compose ps`.
2. Confirm `.env` has `BOOTSTRAP_ADMIN_EMAIL` / `BOOTSTRAP_ADMIN_PASSWORD` set (local
   dev values only — never real credentials).
3. Load the demo dataset (see "Demo dataset" below) if the database doesn't already
   have it. The dataset was built once through the real application/import paths and
   currently lives in the local Docker volume `construction-erp-pgdata`.
4. Do one practice run-through of the screen order below before the actual demo,
   using the same login.

## Login / setup assumptions

- URL: `http://localhost:8080` (Nginx-fronted local Docker stack, `ASPNETCORE_ENVIRONMENT=Development`).
- Sign in as the seeded administrator (`admin@construction-erp.local`, local dev
  password from `.env`). There is currently only one account — see "Known
  limitations" below regarding user provisioning.
- The demo is driven by you (the operator), not handed to the employer to click
  through unsupervised — there is no second user account yet.

## Demo dataset

Built entirely through the running application (API/UI/CSV import), not raw SQL:

- **Units of measure (4):** ADET, TORBA, M3, KG
- **Products (6):** CIM-001 Çimento 50kg, DEMIR-12 İnşaat Demiri Ø12mm,
  TUGLA-001 Delikli Tuğla, KUM-001 Kırma Kum (created via CSV product import),
  BOYA-001 Dış Cephe Boyası 20L, CIVI-001 Çelik Çivi 10cm (created manually via
  the Products screen)
- **Warehouse:** the default `ANA-DEPO` (seeded automatically, no second warehouse
  added — kept simple for the demo)
- **Parties (8):** 4 suppliers (Akçay Yapı Malzemeleri, Demir Çelik Ticaret, Beton
  Hazır Sanayi, Ana Yapı Market), 4 customers (Yılmaz İnşaat Taahhüt, Öztürk
  Gayrimenkul, Kaya Yapı Kooperatifi, Şahin Mühendislik)
- **Projects (3):** PRJ-BAHCE (Bahçelievler Konut Projesi), PRJ-KADIKOY (Kadıköy
  Ofis Binası), PRJ-MALTEPE (Maltepe AVM İnşaatı) — each linked to a customer party
- **Financial account:** KASA-01 Merkez Kasa (Cash/TRY), opened with a ₺150.000
  opening balance through Açılış Kayıtları
- **Opening stock:** CIM-001, DEMIR-12, TUGLA-001, KUM-001 imported via the CSV
  opening-stock import (INV-08), each carrying an opening unit cost
- **Stock valuation cutover:** posted once (see "Known limitations" — no UI exists
  for this yet, so it was activated via the same authenticated API the UI calls)
- **Purchasing:** one Goods Receipt from Akçay Yapı Malzemeleri (BOYA-001 × 60,
  CIVI-001 × 500), posted, ₺129.500 total
- **Supplier payment:** ₺80.000 partial payment against that receipt's expense
- **Project material issue:** CIM-001 × 150 and TUGLA-001 × 2000 issued to
  PRJ-BAHCE, ₺36.250 total cost
- **Material sale:** DEMIR-12 × 500 sold to Öztürk Gayrimenkul (PRJ-KADIKOY),
  mixed cash/credit (₺15.000 cash / ₺17.500 credit)
- **Customer return:** 50 KG of that sale returned (damaged goods), ₺3.250 credit

## Demo screen order and business story

1. **Login** — secure cookie session, no visible tokens.
2. **Dashboard** — orient on record counts (3 projects, 8 parties); explain the
   "Finansal özet: Hazırlanıyor" panel honestly states reporting is still coming
   rather than showing invented numbers.
3. **Projects / Parties** — show the three projects and the supplier/customer list;
   click into Öztürk Gayrimenkul to preview the receivable statement (used again in
   step 8).
4. **Products / Warehouses** — show the product catalog and the single `Ana Depo`
   warehouse.
5. **Goods Receipt** — open the posted GRN from Akçay Yapı Malzemeleri; show the
   settlement summary (expense amount, remaining debt).
6. **Supplier payment** — from that Goods Receipt, click **Ödeme Kaydet**, show the
   ₺80.000 posted payment and the reduced remaining debt on the expense.
7. **Project material issue** — open the PRJ-BAHCE material issue; show the frozen
   unit costs and the ₺36.250 total, then open the project and show **Malzeme
   Maliyeti / Toplam Proje Maliyeti** reflecting the same figure.
8. **Material sale** — open the DEMIR-12 sale to Öztürk Gayrimenkul; show the
   mixed cash/credit split and the automatically posted receivable + collection.
9. **Customer return** — open the 50 KG return; show the credit and the stock
   re-entering at the frozen sale cost.
10. **CSV import** — walk through `İçe Aktarma`: explain the preview/commit/
    re-upload-is-a-no-op flow (already exercised for products and opening stock);
    this is the story for how the employer's own historical data would be migrated.
11. **Close on reconciliation** — party statement (Öztürk Gayrimenkul) showing
    receivable → collection → return credit netting to ₺14.250; financial account
    detail (KASA-01) showing opening balance + collections − payments = ₺85.000.
    This is the "the numbers are trustworthy" close.

## Known limitations to avoid or explain during the first demo

- **Only one user account exists** (the seeded administrator). There is no user
  provisioning, roles or permission-matrix UI yet — every action in this demo is
  taken as Administrator. If asked "can my staff each have their own login?", the
  honest answer is: not yet, that's the next package (PILOT-01) after this demo.
- **No append-only audit trail yet.** If asked "who did what, when", explain this
  is scoped for the next package, not built yet.
- **No dedicated stock-on-hand / valuation summary screen.** Current quantities and
  costs are visible per-document (goods receipt lines, issue lines, sale lines) and
  via the stock valuation API, but there isn't yet a single "current stock levels"
  page. Avoid promising a live inventory dashboard; show it through documents
  instead.
- **No UI for activating stock valuation.** The one-time cutover that turns the
  system from quantity-only to cost-valued has a working backend but no screen;
  it was activated once during data prep via the same API the UI itself calls.
  Don't try to demo "how do you turn on valuation" — treat it like the pre-seeded
  `Ana Depo` warehouse, an administrative setup step, not a feature to click through.
- **"Gider kaydı" (expense count) on the Dashboard only counts manually entered
  expenses**, by the existing Expenses-list scope decision — it will show 0 even
  though a posted purchase-receipt expense exists. This is expected, not a bug;
  the purchase-receipt expense is reachable from its Goods Receipt via **Ödeme
  Kaydet** instead.
- **No customer-facing legal invoice generation, POS, or online sales** — this is
  an internal operational tool, not a billing system, by design (INV-07/INV-05
  scope decisions).
- **No warehouse transfers or stock-count sessions** — deferred per ADR-011; only
  a single warehouse is used in this demo for that reason.
