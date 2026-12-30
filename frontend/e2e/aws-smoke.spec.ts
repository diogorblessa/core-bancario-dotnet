import { expect, test } from "@playwright/test"
import { viewports } from "./support/page.ts"
import { bruno, signIn } from "./support/users.ts"

/** The day of the statement sent before this test: the seeder's customers all deposit on the ledger's first day. */
const statementDate = process.env.AWS_SMOKE_STATEMENT_DATE ?? "2026-01-01"

/** One of the seeder's customers, with a loan and its payments. */
const customer = "Carla Santos"

test("the four screens show the data that went through the whole system", async ({
  page,
}) => {
  test.setTimeout(120_000)
  const blocked: string[] = []
  page.on("console", (message) => {
    if (message.text().includes("Content Security Policy")) {
      blocked.push(message.text())
    }
  })

  await signIn(page, bruno)

  const screens = [
    {
      name: "conciliacao",
      path: `/conciliacao?data=${statementDate}`,
      // The line the statement generator adds: it went through the ledger, the broker and the statement.
      ready: () => page.getByText("Falta no razão").first(),
    },
    {
      name: "saldo-e-extrato",
      path: "/saldo-e-extrato",
      ready: () => page.getByRole("table", { name: "Extrato" }),
    },
    {
      name: "relatorios",
      path: "/relatorios",
      ready: () => page.getByRole("button", { name: /^Baixar/ }).first(),
    },
    {
      name: "periodos",
      path: "/periodos",
      ready: () => page.getByRole("table", { name: "Períodos" }),
    },
  ]

  for (const screen of screens) {
    await page.goto(screen.path)
    if (screen.name === "saldo-e-extrato") {
      await page.getByRole("searchbox", { name: "Cliente" }).fill(customer)
      await page.getByRole("link", { name: customer }).click()
    }
    await expect(screen.ready()).toBeVisible()

    for (const viewport of viewports) {
      await page.setViewportSize(viewport)
      await page.screenshot({
        path: `test-results/aws-smoke-screens/${screen.name}-${viewport.width}.png`,
        fullPage: true,
      })
    }
  }

  expect(blocked).toEqual([])
})

test("only the login's part of Keycloak is public", async ({ request }) => {
  const status = async (path: string) => (await request.get(path)).status()

  expect(
    await status("/auth/realms/core-banking/.well-known/openid-configuration")
  ).toBe(200)
  for (const path of [
    "/auth/",
    "/auth/admin/",
    "/auth/realms/master",
    "/auth/metrics",
    "/auth/health",
  ]) {
    expect(await status(path), path).toBe(403)
  }
})

test("the APIs answer under their prefixes and only with a token", async ({
  request,
}) => {
  expect((await request.get("/api/ledger/health")).status()).toBe(200)
  expect((await request.get("/api/ledger/periods")).status()).toBe(401)
  expect((await request.get("/api/reconciliation/health")).status()).toBe(200)
  expect(
    (await request.get("/api/reconciliation/reconciliations")).status()
  ).toBe(401)
})

test("the page comes with the security headers", async ({ request }) => {
  const headers = (await request.get("/conciliacao")).headers()

  expect(headers["content-security-policy"]).toContain("default-src 'self'")
  expect(headers["x-content-type-options"]).toBe("nosniff")
  expect(headers["referrer-policy"]).toBe("same-origin")
})
