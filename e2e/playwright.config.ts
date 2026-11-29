import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './tests',
  timeout: 240_000,
  fullyParallel: false,
  reporter: [['list']],
  use: {
    // Real installed Google Chrome (not the bundled Chromium). Playwright launches its own
    // clean-profile instance; the user's running Chrome windows/tabs are never touched.
    channel: 'chrome',
    baseURL: process.env.CRM_BASE_URL || 'http://localhost:5025',
    trace: 'on-first-retry',
    screenshot: 'only-on-failure',
  },
});
