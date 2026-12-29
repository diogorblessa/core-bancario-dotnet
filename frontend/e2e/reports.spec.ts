import { readFile } from "node:fs/promises"
import { expect, test, type Page } from "@playwright/test"
import {
  expectAccessible,
  expectNoSidewaysScroll,
  viewports,
} from "./support/page.ts"
import { putReportFixture } from "./support/putReportFixture.ts"
import { ana, bruno } from "./support/users.ts"

let report: ReturnType<typeof putReportFixture>

test.beforeAll(() => {
  report = putReportFixture()
})

const row = (page: Page) =>
  page
    .getByRole("table", { name: "Relatórios" })
    .getByRole("row", { name: report.generatedAt })
const downloadButton = (page: Page) =>
  row(page).getByRole("button", { name: /^Baixar/ })

test.describe("analyst", () => {
  test.use({ storageState: ana.storageState })

  test("sees the reports without the download", async ({ page }) => {
    await page.goto("/relatorios")

    await expect(row(page)).toContainText(report.month)
    await expect(row(page)).toContainText(`${report.sha256.slice(0, 8)}…`)
    await expect(page.getByRole("button", { name: /^Baixar/ })).toHaveCount(0)
    await expectAccessible(page)
  })
})

test.describe("supervisor", () => {
  test.use({ storageState: bruno.storageState })

  test("downloads the file with the keyboard, and it is the one in the bucket", async ({
    page,
  }) => {
    await page.goto("/relatorios")

    await downloadButton(page).focus()
    const download = page.waitForEvent("download")
    await page.keyboard.press("Enter")
    const file = await download

    expect(file.suggestedFilename()).toBe(report.downloadName)
    expect(await readFile(await file.path(), "utf8")).toBe(report.content)
    await expect(downloadButton(page)).toBeFocused()
  })

  test("a download that fails says so, and can be tried again", async ({
    page,
  }) => {
    await page.goto("/relatorios")
    await expect(downloadButton(page)).toBeVisible()
    await page.route("**/reports/*/*", (route) => route.abort())

    await downloadButton(page).click()

    await expect(page.getByRole("alert")).toContainText(
      "Não foi possível baixar o arquivo. Tente de novo."
    )
    await expectAccessible(page)

    await page.unroute("**/reports/*/*")
    const download = page.waitForEvent("download")
    await downloadButton(page).click()
    await download
    await expect(page.getByRole("alert")).toHaveCount(0)
  })

  for (const viewport of [...viewports, { width: 640, height: 900 }]) {
    test(`accessible and without sideways scroll in ${viewport.width} px`, async ({
      page,
    }) => {
      await page.setViewportSize(viewport)
      await page.goto("/relatorios")

      // Every button of the row on the screen, without scrolling the table.
      await expect(downloadButton(page)).toBeVisible()
      for (const button of await row(page).getByRole("button").all()) {
        await expect(button).toBeInViewport({ ratio: 1 })
      }
      await expectAccessible(page)
      await expectNoSidewaysScroll(page)
    })
  }
})
