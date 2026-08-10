import { expect, type Page } from '@playwright/test';

/**
 * Shared main-menu navigation for the authenticated specs.
 *
 * Not a `*.spec.ts`, so Playwright does not collect it as a test file.
 */

const MENU_NAME = 'Ana menü';
const SETUP_LABEL = 'Kurulum';

/**
 * Clicks a destination in the main menu, revealing it first if it is inside a
 * collapsed module.
 *
 * Since UX-01 the menu shows the modules (Satın Alma, Stok & Depo, Finans,
 * Satış) as collapsible rows with one open at a time, and setup-only entries
 * sit behind a further "Kurulum" disclosure. Rather than duplicate that
 * structure here — where it would need updating every time the grouping
 * changes — this opens each module in turn until the destination appears, the
 * way a reader who did not know where it lived would.
 */
export async function clickNavLink(page: Page, label: string): Promise<void> {
  const menu = page.getByRole('navigation', { name: MENU_NAME });
  const link = menu.getByRole('link', { name: label });

  if (!(await link.isVisible())) {
    // Captured before anything opens: every module's disclosure, whether it is
    // the whole row (a module with no workspace of its own) or just the chevron
    // beside the module's link (one that has one, UX-02). `aria-expanded` is
    // what they have in common, and the accessible name is what identifies
    // them — a chevron-only control has no text to read.
    const toggles = menu.locator('button[aria-expanded]');
    const moduleNames: string[] = [];

    for (let index = 0; index < (await toggles.count()); index += 1) {
      const toggle = toggles.nth(index);
      const name = (await toggle.getAttribute('aria-label')) ?? (await toggle.innerText()).trim();

      if (name.length > 0 && name !== SETUP_LABEL) {
        moduleNames.push(name);
      }
    }

    for (const moduleName of moduleNames) {
      await menu.getByRole('button', { name: moduleName, exact: true }).click();

      if (await link.isVisible()) {
        break;
      }

      // "Kurulum" only exists in the DOM once its own module is open.
      const setup = menu.getByRole('button', { name: SETUP_LABEL, exact: true });

      if ((await setup.count()) > 0) {
        await setup.first().click();

        if (await link.isVisible()) {
          break;
        }
      }
    }
  }

  await expect(link).toBeVisible();
  await link.click();
}
