import { defineConfig, devices } from '@playwright/test';
import { existsSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';

// Which stack the specs drive. Kept self-contained rather than imported from
// `e2e/guard.ts`, because `.dockerignore` keeps `e2e/` out of the image and
// `tsc -b` covers this file — an import across that line breaks the build.
//
// Defaults to the demo/dev frontend (:8080) so read-only navigation specs can
// inspect it without ceremony. Mutating specs call `skipIfDemoStack()` and will
// not run until `E2E_BASE_URL` is pointed at the isolated stack (:8090) from
// `compose.e2e.yaml` — there is no silent write into the demo and no env override
// that permits mutation of `:8080`.
const baseURL = process.env.E2E_BASE_URL ?? 'http://localhost:8080';

loadDockerAdministrator();

// Playwright's bundled Chromium build is unsigned. Windows "App Control for Business" /
// Smart App Control refuses to launch it ("spawn UNKNOWN"). Setting PLAYWRIGHT_CHANNEL to
// an installed, signed browser (msedge or chrome) works around that without touching any
// machine security policy. Left unset, the bundled Chromium is used, which is what CI and
// Linux developers get.
const channel = process.env.PLAYWRIGHT_CHANNEL;

export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: Boolean(process.env.CI),
  retries: 0,
  reporter: process.env.CI ? 'github' : 'list',
  use: {
    baseURL,
    trace: 'retain-on-failure',
  },
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'], ...(channel ? { channel } : {}) },
    },
  ],
});

function loadDockerAdministrator(): void {
  if (process.env.E2E_ADMIN_EMAIL !== undefined && process.env.E2E_ADMIN_PASSWORD !== undefined) {
    return;
  }

  const envPath = resolve(import.meta.dirname, '..', '.env');
  if (!existsSync(envPath)) {
    return;
  }

  const values = Object.fromEntries(
    readFileSync(envPath, 'utf8')
      .split(/\r?\n/u)
      .map((line) => line.trim())
      .filter((line) => line.length > 0 && !line.startsWith('#'))
      .map((line) => {
        const separator = line.indexOf('=');
        return separator < 0 ? [line, ''] : [line.slice(0, separator), line.slice(separator + 1)];
      }),
  );

  if (process.env.E2E_ADMIN_EMAIL === undefined && values.BOOTSTRAP_ADMIN_EMAIL !== undefined) {
    process.env.E2E_ADMIN_EMAIL = values.BOOTSTRAP_ADMIN_EMAIL;
  }

  if (
    process.env.E2E_ADMIN_PASSWORD === undefined &&
    values.BOOTSTRAP_ADMIN_PASSWORD !== undefined
  ) {
    process.env.E2E_ADMIN_PASSWORD = values.BOOTSTRAP_ADMIN_PASSWORD;
  }
}
