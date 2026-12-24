import { expect, test } from "@playwright/test"
import {
  expectAccessible,
  expectNoSidewaysScroll,
  viewports,
} from "./support/page.ts"
import { ana, bruno, signIn } from "./support/users.ts"

const links = ["Conciliação", "Saldo e extrato", "Relatórios", "Períodos"]

test.describe("without a session", () => {
  test("the login returns to the address that was asked for", async ({
    page,
  }) => {
    await signIn(page, ana, "/periodos?mes=2026-11")

    await expect(page).toHaveURL("/periodos?mes=2026-11")
    await expect(
      page.getByRole("heading", { level: 1, name: "Períodos" })
    ).toBeVisible()
  })

  // Signs in by itself: ending the shared session would lock the other tests out.
  test("Sair goes back to Keycloak's login, and the session is really over", async ({
    page,
  }) => {
    await signIn(page, ana)

    await page.getByRole("button", { name: "Sair" }).click()
    await expect(page.locator("#kc-login")).toBeVisible()

    await page.goto("/conciliacao")
    await expect(page.locator("#kc-login")).toBeVisible()
  })

  test("no token reaches the browser's storage", async ({ page }) => {
    await signIn(page, ana)

    const stored = await page.evaluate(() =>
      JSON.stringify([{ ...localStorage }, { ...sessionStorage }])
    )
    expect(stored).toBe("[{},{}]")
  })

  test("Keycloak out of reach shows a message, not a blank page", async ({
    page,
  }) => {
    await page.route("**/.well-known/openid-configuration", (route) =>
      route.abort()
    )
    await page.goto("/conciliacao")

    await expect(page.getByRole("alert")).toContainText(
      "Não foi possível entrar no Core Bancário."
    )
    await page.unroute("**/.well-known/openid-configuration")
    await page.getByRole("button", { name: "Tentar de novo" }).click()
    await expect(page.locator("#kc-login")).toBeVisible()
  })
})

test.describe("analyst", () => {
  test.use({ storageState: ana.storageState })

  test("sees the name and the role, and keeps them after a reload", async ({
    page,
  }) => {
    await page.goto("/")
    await expect(page).toHaveURL("/conciliacao")
    await expect(page.getByRole("banner")).toContainText("Ana Lima · Analista")

    await page.reload()
    await expect(page.getByRole("banner")).toContainText("Ana Lima · Analista")
  })

  test("the token is renewed with the refresh token before it expires", async ({
    page,
  }) => {
    await page.clock.install()
    await page.goto("/")
    await expect(page.getByRole("banner")).toBeVisible()

    // The access token lasts 5 minutes and is renewed 1 minute before.
    const renewal = page.waitForResponse("**/protocol/openid-connect/token")
    await page.clock.runFor("04:30")

    const response = await renewal
    expect(response.request().postData()).toContain("grant_type=refresh_token")
    expect(response.status()).toBe(200)
  })

  test("in 375 px, the Menu button opens the links, also by keyboard", async ({
    page,
  }) => {
    await page.setViewportSize(viewports[0])
    await page.goto("/conciliacao")
    await expect(page.getByRole("link", { name: "Períodos" })).toBeHidden()

    await page.getByRole("button", { name: "Menu" }).press("Enter")
    const menu = page.getByRole("dialog", { name: "Menu" })
    await expect(menu.getByRole("link")).toHaveText(links)
    await expect(menu).toContainText("Ana Lima · Analista")
    await expectAccessible(page)

    await page.keyboard.press("Escape")
    await expect(menu).toBeHidden()
    await expect(page.getByRole("button", { name: "Menu" })).toBeFocused()

    await page.getByRole("button", { name: "Menu" }).click()
    await menu.getByRole("link", { name: "Períodos" }).click()
    await expect(page).toHaveURL("/periodos")
    await expect(menu).toBeHidden()
  })

  for (const viewport of viewports) {
    test(`accessible and without sideways scroll in ${viewport.width} px`, async ({
      page,
    }) => {
      await page.setViewportSize(viewport)
      await page.goto("/conciliacao")
      await expect(page.getByRole("heading", { level: 1 })).toBeVisible()

      await expectAccessible(page)
      await expectNoSidewaysScroll(page)
    })
  }
})

test.describe("supervisor", () => {
  test.use({ storageState: bruno.storageState })

  test("sees the role Supervisor", async ({ page }) => {
    await page.goto("/")

    await expect(page.getByRole("banner")).toContainText(
      "Bruno Costa · Supervisor"
    )
  })
})
