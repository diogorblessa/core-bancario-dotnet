import { expect, test, type Page } from "@playwright/test"
import {
  expectAccessible,
  expectNoSidewaysScroll,
  viewports,
} from "./support/page.ts"
import { ana, bruno } from "./support/users.ts"

const table = (page: Page) => page.getByRole("table", { name: "Períodos" })
const row = (page: Page, period: string) =>
  table(page).getByRole("row", { name: period })
const closeButton = (page: Page) =>
  page.getByRole("button", { name: /^Fechar \d{4}-\d{2}$/ })
const dialog = (page: Page) => page.getByRole("alertdialog")

/** The next period to close depends on the runs before this one, so it is read from the screen. */
async function nextToClose(page: Page) {
  const line = table(page).getByRole("row", { name: "Próximo a fechar" })
  return (await line.getByRole("cell").first().textContent())!
}

test.describe("analyst", () => {
  test.use({ storageState: ana.storageState })

  test("sees the periods without the button", async ({ page }) => {
    await page.goto("/periodos")

    await expect(row(page, await nextToClose(page))).toContainText("Aberto")
    await expect(table(page).getByRole("row").last()).toContainText("2026-01")
    await expect(closeButton(page)).toHaveCount(0)
    await expectAccessible(page)
  })
})

test.describe("supervisor", () => {
  test.use({ storageState: bruno.storageState })

  test("with the keyboard: opens the dialog, and Escape gives the focus back", async ({
    page,
  }) => {
    await page.goto("/periodos")
    await closeButton(page).focus()
    await page.keyboard.press("Enter")

    // Enter pressed twice by mistake must not close a period.
    await expect(
      dialog(page).getByRole("button", { name: "Cancelar" })
    ).toBeFocused()
    await page.keyboard.press("Escape")

    await expect(dialog(page)).toHaveCount(0)
    await expect(closeButton(page)).toBeFocused()
  })

  test("a double click closes the period with a single request", async ({
    page,
  }) => {
    let requests = 0
    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().endsWith("/close")) {
        requests++
      }
    })
    await page.goto("/periodos")
    const period = await nextToClose(page)

    await page.getByRole("button", { name: `Fechar ${period}` }).click()
    await expect(dialog(page)).toContainText(`Fechar o período ${period}?`)
    await dialog(page)
      .getByRole("button", { name: "Fechar período" })
      .dblclick()

    const message = page.getByRole("status")
    await expect(message).toHaveText(`Período ${period} fechado.`)
    await expect(message).toBeFocused()
    await expect(row(page, period)).toContainText("Fechado")
    expect(await nextToClose(page)).not.toBe(period)
    expect(requests).toBe(1)

    await page.reload()
    await expect(row(page, period)).toContainText("Fechado")
  })

  for (const viewport of [...viewports, { width: 640, height: 900 }]) {
    test(`accessible and without sideways scroll in ${viewport.width} px`, async ({
      page,
    }) => {
      await page.setViewportSize(viewport)
      await page.goto("/periodos")
      await expect(closeButton(page)).toBeInViewport({ ratio: 1 })
      await expectAccessible(page)
      await expectNoSidewaysScroll(page)

      await closeButton(page).click()
      for (const button of await dialog(page).getByRole("button").all()) {
        await expect(button).toBeInViewport({ ratio: 1 })
      }
      await expectAccessible(page)
      await expectNoSidewaysScroll(page)
    })
  }
})
