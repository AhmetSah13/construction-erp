import { test } from '@playwright/test';

/**
 * Keeping automated runs out of the employer-demo dataset.
 *
 * The default target is the local demo stack, which is also where the dataset
 * the employer demo is given on lives. The authenticated specs create parties,
 * projects, receipts and sales through the real API and — correctly, since a
 * posted financial record must never be hard-deleted — clean nothing up. So
 * every unguarded run permanently adds rows to the demo.
 *
 * Mutating specs call {@link skipIfDemoStack} and are skipped rather than run
 * when that is where they are pointed. Point `E2E_BASE_URL` at an isolated
 * stack to run them, or set `E2E_ALLOW_DEMO_STACK=1` when adding records to the
 * demo really is intended.
 *
 * Read-only specs (navigation, smoke) need no guard: they create nothing.
 */
// Kept in step with `playwright.config.ts` by hand: `.dockerignore` keeps this
// directory out of the web image, and the config is covered by `tsc -b`, so the
// config cannot import from here without breaking the production build.
export const DEMO_STACK_URL = 'http://localhost:8080';

export function targetsDemoStack(): boolean {
  const baseUrl = process.env.E2E_BASE_URL ?? DEMO_STACK_URL;

  return baseUrl === DEMO_STACK_URL && process.env.E2E_ALLOW_DEMO_STACK !== '1';
}

/**
 * Skips the calling suite when it would write into the demo dataset.
 *
 * Call at the top of a `test.describe` in every spec that creates or posts
 * anything.
 */
export function skipIfDemoStack(): void {
  test.skip(
    targetsDemoStack(),
    `This spec writes business records. It is pointed at the demo stack (${DEMO_STACK_URL}), ` +
      'whose data the employer demo depends on. Set E2E_BASE_URL to an isolated stack, or ' +
      'E2E_ALLOW_DEMO_STACK=1 to write to the demo on purpose.',
  );
}
