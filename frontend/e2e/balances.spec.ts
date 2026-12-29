import { expect, test, type Page } from "@playwright/test"
import {
  expectAccessible,
  expectNoSidewaysScroll,
  viewports,
} from "./support/page.ts"
import { longDescription, seedCustomer } from "./support/seedCustomer.ts"
import { ana } from "./support/users.ts"

test.use({ storageState: ana.storageState })

let seed: Awaited<ReturnType<typeof seedCustomer>>

test.beforeAll(async ({ baseURL }) => {
  seed = await seedCustomer(baseURL!)
})

const account = (page: Page) =>
  page.getByRole("region", { name: "Conta do cliente" })
const lines = (page: Page) =>
  page.getByRole("table", { name: "Extrato" }).locator("tbody tr")
const formatDate = (iso: string) => iso.split("-").reverse().join("/")

const openAccount = (page: Page) =>
  page.goto(`/saldo-e-extrato?cliente=${seed.customerId}&data=${seed.today}`)

async function expectAccount(page: Page) {
  await expect(page.getByRole("heading", { name: seed.name })).toBeVisible()
  await expect(account(page)).toContainText(seed.maskedDocument)
  await expect(account(page)).toContainText(seed.accountCode)
  await expect(account(page).getByRole("status")).toHaveText(
    `Saldo em ${formatDate(seed.today)}R$ 1.234,56`
  )
  const date = formatDate(seed.today)
  await expect(lines(page)).toHaveText([
    `${date}Depósito em dinheiroCréditoR$ 1.000,00`,
    `${date}${longDescription}CréditoR$ 234,56`,
  ])
}

test("with the keyboard: finds the customer by name, sees the account, and a reload keeps it", async ({
  page,
}) => {
  await page.goto("/saldo-e-extrato")
  await page.getByRole("searchbox", { name: "Cliente" }).focus()

  // Another case and only a part, as someone types it.
  await page.keyboard.type(seed.name.toUpperCase().slice(8))
  const result = page.getByRole("row", { name: seed.name })
  await expect(result).toContainText(seed.maskedDocument)
  await page.keyboard.press("Tab")
  await expect(page.getByRole("link", { name: seed.name })).toBeFocused()
  await page.keyboard.press("Enter")

  await expectAccount(page)
  await expect(page).toHaveURL(
    `/saldo-e-extrato?cliente=${seed.customerId}&data=${seed.today}&pagina=1`
  )
  await page.keyboard.press("Tab")
  await expect(page.getByRole("button", { name: "Dia anterior" })).toBeFocused()

  await page.reload()
  await expectAccount(page)
})

test("the day before the deposits has no balance and no entries", async ({
  page,
}) => {
  await openAccount(page)
  await expectAccount(page)

  await page.getByRole("button", { name: "Dia anterior" }).click()

  await expect(account(page).getByRole("status")).toContainText("R$ 0,00")
  await expect(account(page)).toContainText("Nenhum lançamento até ")
  await expect(lines(page)).toHaveCount(0)
})

test("the button that would go past today looks disabled", async ({ page }) => {
  await openAccount(page)

  const next = page.getByRole("button", { name: "Próximo dia" })
  await expect(next).toBeDisabled()
  await expect(next).toHaveCSS("opacity", "0.5")
})

// The width of a 1280 px window with the zoom at 400% (WCAG 1.4.10).
test("in 320 px, the buttons of a long statement do not push the page sideways", async ({
  page,
}) => {
  await page.setViewportSize({ width: 320, height: 800 })
  await page.route("**/entries?*", async (route) => {
    const response = await route.fetch()
    const body = await response.json()
    await route.fulfill({ response, json: { ...body, totalItems: 1_284_000 } })
  })
  await openAccount(page)

  await expect(page.getByText("Página 1 de 25.680")).toBeVisible()
  await expect(page.getByRole("button", { name: "Última" })).toBeInViewport({
    ratio: 1,
  })
  await expectNoSidewaysScroll(page)
})

test("a customer that does not exist", async ({ page }) => {
  await page.goto(
    "/saldo-e-extrato?cliente=00000000-0000-4000-8000-000000000000"
  )

  await expect(page.getByRole("alert")).toContainText("Cliente não encontrado.")
  await expectAccessible(page)
})

for (const viewport of [...viewports, { width: 640, height: 900 }]) {
  test(`accessible and without sideways scroll in ${viewport.width} px`, async ({
    page,
  }) => {
    await page.setViewportSize(viewport)
    await openAccount(page)
    await expectAccount(page)
    for (const line of await lines(page).all()) {
      await expect(line.getByRole("cell").last()).toBeInViewport({ ratio: 1 })
    }
    await expectAccessible(page)
    await expectNoSidewaysScroll(page)

    await page.getByRole("searchbox", { name: "Cliente" }).fill("cliente e2e")
    await expect(
      page.getByRole("table", { name: "Clientes encontrados" })
    ).toBeVisible()
    await expectAccessible(page)
    await expectNoSidewaysScroll(page)
  })
}
