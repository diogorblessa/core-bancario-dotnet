import { expect, test, type Page } from "@playwright/test"
import {
  expectAccessible,
  expectNoSidewaysScroll,
  viewports,
} from "./support/page.ts"
import { seedReconciliation } from "./support/seedReconciliation.ts"
import { ana } from "./support/users.ts"

test.use({ storageState: ana.storageState })

let seed: Awaited<ReturnType<typeof seedReconciliation>>

test.beforeAll(async ({ baseURL }) => {
  seed = await seedReconciliation(baseURL!)
})

const panel = (page: Page) =>
  page.getByRole("region", { name: "Detalhe do item" })
const selectedRow = (page: Page) => page.getByRole("row", { selected: true })
const row = (page: Page, reference: string) =>
  page.getByRole("row", { name: reference })

const openTab = (page: Page, status = "divergencias") =>
  page.goto(`/conciliacao?data=${seed.date}&status=${status}`)

test("the tabs show the counts of the whole date", async ({ page }) => {
  await openTab(page)
  const count = (value: number) => value.toLocaleString("pt-BR")

  await expect(page.getByRole("tab")).toHaveText([
    "Divergências3",
    "Valor divergente1",
    "Falta no extrato1",
    "Falta no razão1",
    `Conciliados${count(seed.matched)}`,
    `Todos${count(seed.total)}`,
  ])
  await expect(page.getByText(/^Extrato recebido em .* aberto$/)).toBeVisible()
})

// Between the select (below 640 px) and the wide layout, where the six tabs do not fit in one line.
for (const width of [640, 710, 768]) {
  test(`in ${width} px, no tab is cut`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    await openTab(page)
    await expect(page.getByRole("tab", { name: "Todos" })).toBeVisible()

    for (const tab of await page.getByRole("tab").all()) {
      await expect(tab).toBeInViewport({ ratio: 1 })
    }
    await expectNoSidewaysScroll(page)
  })
}

test("each divergence is explained", async ({ page }) => {
  await openTab(page)

  await row(page, seed.amountMismatch).click()
  await expect(panel(page)).toContainText(
    "O extrato traz R$ 201,00 e o razão, R$ 200,00. O extrato tem R$ 1,00 a mais."
  )
  await row(page, seed.missingInLedger).click()
  await expect(panel(page)).toContainText("não consta")
  await row(page, seed.missingInStatement).click()
  await expect(panel(page)).toContainText(
    "O razão tem R$ 100,00, mas o extrato não traz essa referência na data."
  )
})

test("↓ moves the selection, the panel and the address, and the focus stays in the table", async ({
  page,
}) => {
  await openTab(page)
  // In the order of the references: -1, -2, -X.
  await row(page, seed.missingInStatement).click()

  await page.keyboard.press("ArrowDown")
  await expect(selectedRow(page)).toContainText(seed.amountMismatch)
  await expect(selectedRow(page)).toBeFocused()
  await expect(panel(page)).toContainText(seed.amountMismatch)
  await expect(page).toHaveURL(new RegExp(`ref=${seed.amountMismatch}&pos=0$`))

  await page.keyboard.press("ArrowDown")
  await expect(selectedRow(page)).toContainText(seed.missingInLedger)
  await page.keyboard.press("ArrowDown")
  await expect(selectedRow(page)).toContainText(seed.missingInLedger)
  await expect(selectedRow(page)).toBeFocused()

  await page.reload()
  await expect(selectedRow(page)).toContainText(seed.missingInLedger)
  await expect(panel(page)).toContainText(seed.missingInLedger)
})

test("Tab goes from the row to the panel", async ({ page }) => {
  await openTab(page)
  await row(page, seed.amountMismatch).click()
  await expect(panel(page)).toContainText(seed.amountMismatch)

  await page.keyboard.press("Tab")

  await expect(
    panel(page).getByRole("button", { name: "Copiar lançamento" })
  ).toBeFocused()
})

test("changing the tab updates the status region", async ({ page }) => {
  await openTab(page)
  await expect(page.getByRole("status")).toHaveText("3 itens em Divergências")

  await page.getByRole("tab", { name: "Valor divergente" }).click()

  await expect(page.getByRole("status")).toHaveText(
    "1 item em Valor divergente"
  )
  await expect(page).toHaveURL(/status=valor$/)
})

test("a link to an item that is gone says so and still shows the list", async ({
  page,
}) => {
  await page.goto(`/conciliacao?data=${seed.date}&ref=NAO-EXISTE&pos=0`)

  await expect(page.getByRole("alert")).toHaveText(
    "O item NAO-EXISTE não está mais nesta data. O extrato pode ter sido reenviado."
  )
  await expect(row(page, seed.amountMismatch)).toBeVisible()
})

test("a date without a statement shows the empty state", async ({ page }) => {
  await page.goto("/conciliacao?data=2020-01-02")

  await expect(
    page.getByText("Nenhum extrato recebido para 02/01/2020.").last()
  ).toBeVisible()
  await expectAccessible(page)
})

test("in 375 px, the detail is a screen of its own", async ({ page }) => {
  await page.setViewportSize(viewports[0])
  await openTab(page)

  await row(page, seed.missingInStatement).click()
  await expect(panel(page)).toContainText(seed.missingInStatement)
  await expect(page.getByRole("grid")).toBeHidden()
  await expect(page.getByText("1 de 3")).toBeVisible()
  await expectAccessible(page)
  await expectNoSidewaysScroll(page)

  await page.goBack()
  await expect(row(page, seed.missingInStatement)).toBeFocused()

  await page.keyboard.press("Enter")
  await page.getByRole("button", { name: "Próxima" }).click()
  await expect(panel(page)).toContainText(seed.amountMismatch)
  await expect(page.getByText("2 de 3")).toBeVisible()

  await page.getByRole("button", { name: "Voltar à lista" }).click()
  await expect(row(page, seed.amountMismatch)).toBeFocused()
})

for (const viewport of viewports) {
  test(`accessible and without sideways scroll in ${viewport.width} px`, async ({
    page,
  }) => {
    await page.setViewportSize(viewport)
    await openTab(page, "todos")
    await expect(row(page, seed.amountMismatch)).toBeVisible()

    await expectAccessible(page)
    await expectNoSidewaysScroll(page)
  })
}
