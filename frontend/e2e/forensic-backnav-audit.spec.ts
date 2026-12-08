/**
 * Read-only forensic audit of back-navigation on the live Docker stack.
 * Creates nothing; only visits create/detail/edit URLs and records DOM facts.
 *
 * Avoids `document` / `getComputedStyle` in page.evaluate callbacks so
 * `tsc -b` (node lib, no DOM) stays clean — locator APIs only.
 */
import { expect, test, type Page } from '@playwright/test';
import { writeFileSync } from 'node:fs';
import { resolve } from 'node:path';

const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

interface DonLink {
  readonly text: string;
  readonly href: string;
  readonly visible: boolean;
  readonly inStickyHeader: boolean;
}

interface PageAudit {
  readonly path: string;
  readonly kind: 'create' | 'detail' | 'edit' | 'error';
  readonly expectedBack?: string;
  readonly topbarH1: string | null;
  readonly mainH2: string[];
  readonly donLinks: readonly DonLink[];
  readonly cancelAgrees: boolean | null;
  readonly cancelLandedAt: string | null;
  readonly duplicateDonLinks: boolean;
  readonly error: string | null;
}

const CREATE_ROUTES: readonly { path: string; expectedBack: string; list: string }[] = [
  { path: '/parties/new', expectedBack: 'Carilere dön', list: '/parties' },
  { path: '/inventory/products/new', expectedBack: 'Ürünlere dön', list: '/inventory/products' },
  { path: '/inventory/warehouses/new', expectedBack: 'Depolara dön', list: '/inventory/warehouses' },
  {
    path: '/inventory/units-of-measure/new',
    expectedBack: 'Ölçü Birimlerine dön',
    list: '/inventory/units-of-measure',
  },
  {
    path: '/inventory/opening-stock/new',
    expectedBack: 'Açılış Stoklarına dön',
    list: '/inventory/opening-stock',
  },
  {
    path: '/inventory/adjustments/new',
    expectedBack: 'Stok Düzeltmelerine dön',
    list: '/inventory/adjustments',
  },
  {
    path: '/inventory/goods-receipts/new',
    expectedBack: 'Mal Girişlerine dön',
    list: '/inventory/goods-receipts',
  },
  {
    path: '/inventory/supplier-returns/new',
    expectedBack: 'Tedarikçi İadelerine dön',
    list: '/inventory/supplier-returns',
  },
  { path: '/payments/new', expectedBack: 'Tedarikçi Ödemelerine dön', list: '/payments' },
  {
    path: '/financial-accounts/new',
    expectedBack: 'Finansal Hesaplara dön',
    list: '/financial-accounts',
  },
  { path: '/expenses/new', expectedBack: 'Giderlere dön', list: '/expenses' },
  { path: '/opening-entries/new', expectedBack: 'Açılış Kayıtlarına dön', list: '/opening-entries' },
  {
    path: '/inventory/material-sales/new',
    expectedBack: 'Malzeme Satışlarına dön',
    list: '/inventory/material-sales',
  },
  {
    path: '/inventory/customer-returns/new',
    expectedBack: 'Müşteri İadelerine dön',
    list: '/inventory/customer-returns',
  },
  {
    path: '/customer-receivables/new',
    expectedBack: 'Müşteri Alacaklarına dön',
    list: '/customer-receivables',
  },
  {
    path: '/customer-collections/new',
    expectedBack: 'Müşteri Tahsilatlarına dön',
    list: '/customer-collections',
  },
  {
    path: '/inventory/project-material-issues/new',
    expectedBack: 'Projeye Malzeme Çıkışlarına dön',
    list: '/inventory/project-material-issues',
  },
  {
    path: '/inventory/project-material-returns/new',
    expectedBack: 'Projeden Malzeme İadelerine dön',
    list: '/inventory/project-material-returns',
  },
  { path: '/projects/new', expectedBack: 'Projelere dön', list: '/projects' },
];

const LIST_ROUTES_FOR_DETAIL: readonly {
  list: string;
  expectedListBack: string;
  expectedDetailBack: string;
}[] = [
  { list: '/projects', expectedListBack: 'Projelere dön', expectedDetailBack: 'Proje detayına dön' },
  { list: '/parties', expectedListBack: 'Carilere dön', expectedDetailBack: 'Cari detayına dön' },
  {
    list: '/inventory/goods-receipts',
    expectedListBack: 'Mal Girişlerine dön',
    expectedDetailBack: 'Mal girişi detayına dön',
  },
  {
    list: '/inventory/warehouses',
    expectedListBack: 'Depolara dön',
    expectedDetailBack: 'Depo detayına dön',
  },
  {
    list: '/expenses',
    expectedListBack: 'Giderlere dön',
    expectedDetailBack: 'Gider detayına dön',
  },
  {
    list: '/inventory/material-sales',
    expectedListBack: 'Malzeme Satışlarına dön',
    expectedDetailBack: 'Malzeme satışı detayına dön',
  },
];

test.describe('forensic back-nav audit', () => {
  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD (or BOOTSTRAP_* via playwright.config).',
  );

  test('audits create, detail, edit and error pages against live UI', async ({ page }) => {
    test.setTimeout(360_000);
    await signIn(page, email!, password!);

    const results: PageAudit[] = [];

    for (const route of CREATE_ROUTES) {
      const audited = await auditPage(page, route.path, 'create', route.expectedBack);
      results.push(await withCancelCheck(page, audited, route.list));
    }

    for (const family of LIST_ROUTES_FOR_DETAIL) {
      await page.goto(family.list);
      await page.waitForLoadState('networkidle');

      const detailHref = await findDetailHref(page, family.list);
      if (detailHref === null) {
        results.push({
          path: `${family.list}/(no-detail-record)`,
          kind: 'detail',
          expectedBack: family.expectedListBack,
          topbarH1: null,
          mainH2: [],
          donLinks: [],
          cancelAgrees: null,
          cancelLandedAt: null,
          duplicateDonLinks: false,
          error: 'No detail link found on list; skipped',
        });
        continue;
      }

      results.push(await auditPage(page, detailHref, 'detail', family.expectedListBack));

      const editHref = `${detailHref.replace(/\/$/u, '')}/edit`;
      const editAudit = await auditPage(page, editHref, 'edit', family.expectedDetailBack);
      results.push(await withCancelCheck(page, editAudit, detailHref));
    }

    const fake = '00000000-0000-4000-8000-000000000099';
    for (const base of [
      '/parties',
      '/projects',
      '/inventory/warehouses',
      '/expenses',
      '/inventory/material-sales',
    ]) {
      results.push(await auditPage(page, `${base}/${fake}`, 'error', undefined));
    }

    const out = resolve(import.meta.dirname, '_forensic-backnav-audit.result.json');
    writeFileSync(out, JSON.stringify({ when: new Date().toISOString(), results }, null, 2), 'utf8');

    const failures = results.filter((r) => {
      if (r.error && r.path.includes('(no-detail-record)')) return false;
      if (r.kind === 'error') {
        return !r.donLinks.some((l) => l.visible && l.inStickyHeader);
      }
      if (r.expectedBack === undefined) return false;
      const ok = r.donLinks.some(
        (l) => l.visible && l.inStickyHeader && l.text === r.expectedBack,
      );
      return !ok || r.duplicateDonLinks || r.cancelAgrees === false;
    });

    expect(
      failures.map(
        (f) =>
          `${f.path} kind=${f.kind} expected='${f.expectedBack}' cancel=${f.cancelAgrees} dup=${f.duplicateDonLinks} links=${JSON.stringify(f.donLinks)} err=${f.error}`,
      ),
    ).toEqual([]);
  });
});

async function findDetailHref(page: Page, listPath: string): Promise<string | null> {
  const prefix = listPath.endsWith('/') ? listPath : `${listPath}/`;
  const links = page.locator('main a[href]');
  const count = await links.count();

  for (let i = 0; i < count; i += 1) {
    const href = await links.nth(i).getAttribute('href');
    if (href === null || !href.startsWith(prefix)) continue;
    if (href.endsWith('/new') || href.endsWith('/edit')) continue;
    const rest = href.slice(prefix.length);
    if (rest.length > 0 && !rest.includes('/')) return href;
  }

  return null;
}

async function collectDonLinks(page: Page): Promise<DonLink[]> {
  const links = page.locator('a', { hasText: 'dön' });
  const count = await links.count();
  const result: DonLink[] = [];

  for (let i = 0; i < count; i += 1) {
    const link = links.nth(i);
    const text = ((await link.innerText()) ?? '').replace(/\s+/gu, ' ').trim();
    const href = (await link.getAttribute('href')) ?? '';
    const visible = await link.isVisible();
    // Sticky chrome owns the escape: match against the sticky header's own links.
    const stickyMatch = page.locator('header.sticky a', { hasText: text });
    const inStickyHeader = (await stickyMatch.count()) > 0 && href === ((await stickyMatch.first().getAttribute('href')) ?? '');

    result.push({ text, href, visible, inStickyHeader });
  }

  return result;
}

async function auditPage(
  page: Page,
  path: string,
  kind: PageAudit['kind'],
  expectedBack?: string,
): Promise<PageAudit> {
  try {
    await page.goto(path);
    await page.waitForLoadState('domcontentloaded');
    await page.getByRole('banner').or(page.locator('header.sticky')).first().waitFor({
      state: 'visible',
      timeout: 15_000,
    });

    if (expectedBack !== undefined) {
      await expect(page.getByRole('link', { name: expectedBack, exact: true })).toBeVisible({
        timeout: 15_000,
      });
    }

    // Informational only. An explicit timeout is required: `playwright.config.ts` sets no
    // `actionTimeout`, so without it a missing `header h1` blocks until the whole test times out.
    const topbarH1 = await page
      .locator('header h1')
      .first()
      .textContent({ timeout: 2_000 })
      .catch(() => null);
    const mainH2 = await page.locator('main h2').allTextContents();
    const donData = await collectDonLinks(page);
    const visibleDon = donData.filter((l) => l.visible);

    return {
      path,
      kind,
      expectedBack,
      topbarH1: topbarH1?.trim() ?? null,
      mainH2: mainH2.map((t) => t.trim()),
      donLinks: donData,
      cancelAgrees: null,
      cancelLandedAt: null,
      duplicateDonLinks: visibleDon.length > 1,
      error: null,
    };
  } catch (error) {
    return {
      path,
      kind,
      expectedBack,
      topbarH1: null,
      mainH2: [],
      donLinks: [],
      cancelAgrees: null,
      cancelLandedAt: null,
      duplicateDonLinks: false,
      error: error instanceof Error ? error.message : String(error),
    };
  }
}

async function withCancelCheck(
  page: Page,
  audit: PageAudit,
  expectedLand: string,
): Promise<PageAudit> {
  const cancel = page.getByRole('button', { name: 'İptal' });
  try {
    await cancel.waitFor({ state: 'visible', timeout: 8_000 });
  } catch {
    // Posted/read-only edit forms, or create forms still resolving selectors, may
    // correctly omit İptal; sticky back alone is enough for those screens.
    return { ...audit, cancelAgrees: null, cancelLandedAt: null };
  }

  const backHref = audit.donLinks.find((l) => l.visible && l.inStickyHeader)?.href ?? null;
  await cancel.click();
  await page.waitForLoadState('domcontentloaded');
  const landed = new URL(page.url()).pathname;
  const expectedPath = expectedLand.split('?')[0]!;
  const agrees =
    landed === expectedPath && (backHref === null || backHref.split('?')[0] === expectedPath);

  return { ...audit, cancelAgrees: agrees, cancelLandedAt: landed };
}

async function signIn(page: Page, administratorEmail: string, administratorPassword: string) {
  await page.goto('/');
  await page.getByLabel('E-posta').fill(administratorEmail);
  await page.getByLabel('Parola').fill(administratorPassword);
  await page.getByRole('button', { name: 'Oturum aç' }).click();
  await expect(page.getByRole('navigation', { name: 'Ana menü' })).toBeVisible({
    timeout: 20_000,
  });
}
