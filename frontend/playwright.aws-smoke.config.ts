import { defineConfig, devices } from "@playwright/test"

/**
 * The AWS session and its rehearsal (docker-compose.aws-rehearsal.yml): it only reads, so it may run on any address.
 * The other browser tests write, and have their own configuration.
 */
export default defineConfig({
  testDir: "e2e",
  testMatch: "aws-smoke.spec.ts",
  workers: 1,
  forbidOnly: Boolean(process.env.CI),
  // No HTML report and no trace: they would keep the passwords typed in the login, which on AWS are real.
  reporter: "list",
  outputDir: "test-results/aws-smoke",
  use: {
    ...devices["Desktop Chrome"],
    baseURL: process.env.AWS_SMOKE_BASE_URL ?? "http://localhost:24000",
    locale: "pt-BR",
    // The date fields follow the browser's own language, not the page's.
    launchOptions: {
      args: ["--lang=pt-BR"],
      env: { ...process.env, LANGUAGE: "pt_BR" },
    },
    trace: "off",
    screenshot: "off",
    video: "off",
  },
})
