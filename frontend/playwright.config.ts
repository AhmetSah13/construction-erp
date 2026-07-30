import { defineConfig, devices } from '@playwright/test';

const baseURL = 'http://localhost:5173';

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
  retries: process.env.CI ? 2 : 0,
  reporter: process.env.CI ? 'github' : 'list',
  use: {
    baseURL,
    trace: 'on-first-retry',
  },
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'], ...(channel ? { channel } : {}) },
    },
  ],
  webServer: {
    command: 'npm run dev',
    url: baseURL,
    reuseExistingServer: !process.env.CI,
    timeout: 120_000,
  },
});
