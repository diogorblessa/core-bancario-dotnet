import { expect, type Page } from "@playwright/test"

/** The realm's demonstration users, with the passwords docker-compose.yml gives them when .env does not. */
export const ana = {
  username: "ana.lima",
  password: process.env.ANA_LIMA_PASSWORD ?? "Ana_Dev_2026",
  storageState: "e2e/.auth/ana.lima.json",
}

export const bruno = {
  username: "bruno.costa",
  password: process.env.BRUNO_COSTA_PASSWORD ?? "Bruno_Dev_2026",
  storageState: "e2e/.auth/bruno.costa.json",
}

/** Opens an address without a session and signs in through Keycloak's real form. */
export async function signIn(page: Page, user: typeof ana, path = "/") {
  await page.goto(path)
  await page.locator("#username").fill(user.username)
  await page.locator("#password").fill(user.password)
  await page.locator("#kc-login").click()
  await expect(page.getByRole("banner")).toBeVisible()
}
