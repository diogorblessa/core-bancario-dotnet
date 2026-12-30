import { defineConfig, devices } from "@playwright/test"

/** Browser tests against the real system, in the isolated compose (docker-compose.e2e.yml at the repository root). */
export default defineConfig({
  testDir: "e2e",
  // It has its own configuration: playwright.aws-smoke.config.ts.
  testIgnore: "aws-smoke.spec.ts",
  globalSetup: "./e2e/global-setup.ts",
  // One at a time: the tests share one database.
  workers: 1,
  forbidOnly: Boolean(process.env.CI),
  reporter: process.env.CI
    ? [["github"], ["html", { open: "never" }]]
    : [["list"], ["html", { open: "never" }]],
  use: {
    ...devices["Desktop Chrome"],
    viewport: { width: 1440, height: 900 },
    baseURL: process.env.E2E_BASE_URL ?? "http://localhost:23000",
    locale: "pt-BR",
    trace: "retain-on-failure",
  },
})
