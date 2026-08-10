import { test } from '@playwright/test';

/**
 * Keeping automated runs out of the employer-demo dataset.
 *
 * The demo stack (`http://localhost:8080`, volume `construction-erp-pgdata`) holds
 * the employer-demo records. Mutating specs create parties, projects, receipts and
 * sales through the real API and — correctly, since a posted financial record must
 * never be hard-deleted — clean nothing up. An unguarded run against the demo
 * permanently pollutes it.
 *
 * Mutating specs call {@link skipIfDemoStack}. They require an explicit
 * `E2E_BASE_URL` pointed at the isolated stack from `compose.e2e.yaml`
 * (`http://localhost:8090`). There is no silent fallback onto the demo, and no
 * environment variable may authorize mutation of `:8080`.
 *
 * Read-only specs (navigation, shell visual) need no guard: they create nothing
 * and may continue to inspect the demo when that is useful.
 */
// Kept in step with `playwright.config.ts` by hand: `.dockerignore` keeps this
// directory out of the web image, and the config is covered by `tsc -b`, so the
// config cannot import from here without breaking the production build.
export const DEMO_STACK_URL = 'http://localhost:8080';

/** Default URL of the isolated E2E compose project (`compose.e2e.yaml`). */
export const E2E_STACK_URL = 'http://localhost:8090';

/**
 * True when a mutating suite must not run: missing `E2E_BASE_URL`, or an explicit
 * target of the employer-demo frontend.
 */
export function targetsDemoStack(): boolean {
  const baseUrl = process.env.E2E_BASE_URL;

  // Unset must not silently become the demo URL for a mutating run.
  return baseUrl === undefined || baseUrl === '' || baseUrl === DEMO_STACK_URL;
}

/**
 * Skips the calling suite when it would write into the demo dataset.
 *
 * Call at the top of a `test.describe` in every spec that creates or posts
 * anything. There is no override that permits mutation of the demo stack.
 */
export function skipIfDemoStack(): void {
  test.skip(
    targetsDemoStack(),
    `This spec writes business records and must not touch the employer-demo stack ` +
      `(${DEMO_STACK_URL}). Start the isolated stack and set E2E_BASE_URL=${E2E_STACK_URL} ` +
      `(docker compose -f compose.yaml -f compose.e2e.yaml up -d --build). ` +
      `No environment override may authorize mutation of the demo.`,
  );
}
