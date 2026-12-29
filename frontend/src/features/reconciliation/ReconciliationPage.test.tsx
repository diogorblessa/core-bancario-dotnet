import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { createMemoryRouter, RouterProvider } from "react-router"
import { beforeEach, describe, expect, test } from "vitest"
import { ApiProvider } from "@/api/ApiProvider"
import { fakeApi, problem } from "@/test/fakeApi"
import { stubWidth } from "@/test/matchMedia"
import { makeItem, reconciliationAnswer } from "@/test/reconciliation"
import { ReconciliationPage } from "./ReconciliationPage"
import type { ReconciliationItem } from "./useReconciliation"

const matched = makeItem({
  externalReference: "A-1",
  status: "Matched",
  statementAmount: 200,
  difference: 0,
})
const missingInLedger = makeItem({
  externalReference: "B-1",
  status: "MissingInLedger",
  journalEntryId: null,
  ledgerAmount: null,
  statementAmount: 1250,
  difference: 1250,
})
const mismatch = makeItem({ externalReference: "C-1" })
const oneOfEach = [matched, missingInLedger, mismatch]

function open(
  search: string,
  items: ReconciliationItem[] | Response,
  period: () => Response = () =>
    Response.json({ period: "2026-11", isClosed: false })
) {
  const { clients, calls } = fakeApi({
    "/reconciliations": (query) =>
      items instanceof Response
        ? items.clone()
        : Response.json(reconciliationAnswer(items, query)),
    "/periods/2026-11": period,
  })
  return { calls, ...show(search, clients) }
}

function show(search: string, clients: ReturnType<typeof fakeApi>["clients"]) {
  const router = createMemoryRouter(
    [{ path: "/conciliacao", element: <ReconciliationPage /> }],
    { initialEntries: ["/", `/conciliacao${search}`] }
  )
  render(
    <ApiProvider clients={clients}>
      <RouterProvider router={router} />
    </ApiProvider>
  )
  return { search: () => router.state.location.search, router }
}

// The time is for the hundreds of rows of one test: jsdom is slow to find roles.
const panel = () =>
  screen.findByRole("region", { name: "Detalhe do item" }, { timeout: 5000 })
const selectedRow = () => screen.getByRole("row", { selected: true })

beforeEach(() => stubWidth(false))

describe("the header", () => {
  test("shows when the statement arrived and the status of the period", async () => {
    open("?data=2026-11-20", oneOfEach)

    expect(
      await screen.findByText(
        "Extrato recebido em 21/11/2026 às 07:12 · Período 2026-11 aberto"
      )
    ).toBeInTheDocument()
    expect(screen.getByLabelText("Data")).toHaveValue("2026-11-20")
  })

  test("the screen works without the status of the period", async () => {
    open("?data=2026-11-20", oneOfEach, () => problem(403, "auth.forbidden"))

    expect(
      await screen.findByText("Extrato recebido em 21/11/2026 às 07:12")
    ).toBeInTheDocument()
  })

  // The field already holds a complete date at every key: 0002, 0020, 0202 and 2025 for a year, 01 and 12 for a month.
  test("typing a date asks only for the last one, and Back skips the others", async () => {
    const { calls, search, router } = open("?data=2026-11-20", oneOfEach)
    await panel()
    const field = screen.getByLabelText("Data")

    fireEvent.change(field, { target: { value: "2026-01-20" } })
    fireEvent.change(field, { target: { value: "2026-12-20" } })
    fireEvent.change(field, { target: { value: "0002-12-20" } })
    fireEvent.change(field, { target: { value: "2025-12-20" } })

    await waitFor(() =>
      expect(
        calls
          .filter((url) => url.pathname === "/reconciliations")
          .map((url) => url.searchParams.get("date"))
      ).toEqual(["2026-11-20", "2025-12-20"])
    )
    expect(search()).toBe("?data=2025-12-20&status=divergencias")
    await router.navigate(-1)
    expect(search()).toBe("?data=2026-11-20")
  })

  test("the next day keeps the tab and drops the item", async () => {
    const user = userEvent.setup()
    const { search } = open(
      "?data=2026-11-20&status=todos&ref=C-1&pos=0",
      oneOfEach
    )

    await user.click(screen.getByRole("button", { name: "Próximo dia" }))

    expect(search()).toBe("?data=2026-11-21&status=todos")
  })
})

describe("the list", () => {
  test("opens on the divergences, with the first one in the panel", async () => {
    const { calls } = open("?data=2026-11-20", oneOfEach)

    expect(await panel()).toHaveTextContent("B-1")
    expect(selectedRow()).toHaveTextContent("Falta no razão")
    expect(screen.queryByText("A-1")).not.toBeInTheDocument()
    expect(
      calls
        .find((url) => url.pathname === "/reconciliations")!
        .searchParams.getAll("status")
        .toSorted()
    ).toEqual(["AmountMismatch", "MissingInLedger", "MissingInStatement"])
  })

  test("↓ and ↑ move the focus, the panel and the address, and stop at the ends", async () => {
    const user = userEvent.setup()
    const { search } = open("?data=2026-11-20", oneOfEach)
    await panel()

    await user.click(selectedRow())
    await user.keyboard("{ArrowDown}")
    await waitFor(() => expect(selectedRow()).toHaveTextContent("C-1"))
    expect(selectedRow()).toHaveFocus()
    expect(await panel()).toHaveTextContent("C-1")
    expect(search()).toBe("?data=2026-11-20&status=divergencias&ref=C-1&pos=0")

    await user.keyboard("{ArrowDown}")
    expect(selectedRow()).toHaveTextContent("C-1")
    expect(selectedRow()).toHaveFocus()

    await user.keyboard("{ArrowUp}")
    await waitFor(() => expect(selectedRow()).toHaveTextContent("B-1"))
  })

  test("a repeated reference is told apart by its position", async () => {
    open("?data=2026-11-20&ref=C-1&pos=1", [
      mismatch,
      { ...mismatch, position: 1, statementAmount: 999 },
    ])

    expect(await panel()).toHaveTextContent("999,00")
  })

  test("an item beyond the first page is found", async () => {
    const many = Array.from({ length: 210 }, (_, i) =>
      makeItem({ externalReference: `R-${String(i).padStart(3, "0")}` })
    )
    const { calls } = open("?data=2026-11-20&ref=R-205&pos=0", many)

    expect(await panel()).toHaveTextContent("R-205")
    expect(
      calls
        .filter((url) => url.pathname === "/reconciliations")
        .map((url) => url.searchParams.get("page"))
    ).toEqual(["1", "2"])
  })

  test("the next page that does not load says so, and Carregar mais tries again", async () => {
    const user = userEvent.setup()
    const many = Array.from({ length: 201 }, (_, i) =>
      makeItem({ externalReference: `R-${i}` })
    )
    let isDown = true
    const { clients } = fakeApi({
      "/reconciliations": (query) =>
        isDown && query.get("page") === "2"
          ? problem(403, "auth.forbidden")
          : Response.json(reconciliationAnswer(many, query)),
      "/periods/2026-11": () => problem(403, "auth.forbidden"),
    })
    show("?data=2026-11-20", clients)
    await panel()
    const message = "Não foi possível carregar mais itens. Tente de novo."
    expect(screen.queryByText(message)).not.toBeInTheDocument()

    await user.click(screen.getByText("Carregar mais"))

    expect(await screen.findByText(message)).toHaveAttribute("role", "alert")
    expect(screen.getByText("1–200 de 201")).toBeInTheDocument()

    isDown = false
    await user.click(screen.getByText("Carregar mais"))

    expect(await screen.findByText("1–201 de 201")).toBeInTheDocument()
    expect(screen.queryByText(message)).not.toBeInTheDocument()
  })

  test("says to the screen reader how many items the tab has", async () => {
    const user = userEvent.setup()
    open("?data=2026-11-20", oneOfEach)
    await panel()
    expect(screen.getByRole("status")).toHaveTextContent(
      "2 itens em Divergências"
    )

    await user.click(screen.getByRole("tab", { name: /Conciliados/ }))

    await waitFor(() =>
      expect(screen.getByRole("status")).toHaveTextContent(
        "1 item em Conciliados"
      )
    )
  })
})

describe("the panel", () => {
  test("shows a dash for the side without the item, and no journal entry", async () => {
    open("?data=2026-11-20&ref=B-1&pos=0", oneOfEach)

    const terms = within(await panel())
      .getAllByRole("definition")
      .map((definition) => definition.textContent)
    expect(terms.map((text) => text.replaceAll("\u00a0", " "))).toEqual([
      "20/11/2026",
      "—",
      "R$ 1.250,00",
      "+R$ 1.250,00",
      "não consta",
    ])
  })

  test("copies the whole journal entry id and the reference", async () => {
    const user = userEvent.setup()
    open("?data=2026-11-20&ref=C-1&pos=0", oneOfEach)
    const buttons = within(await panel())

    await user.click(buttons.getByRole("button", { name: "Copiar lançamento" }))
    expect(await navigator.clipboard.readText()).toBe(mismatch.journalEntryId)

    await user.click(buttons.getByRole("button", { name: "Copiar referência" }))
    expect(await navigator.clipboard.readText()).toBe("C-1")
    expect(buttons.getAllByText("Copiado")).toHaveLength(2)
  })
})

describe("when there is nothing to show", () => {
  test("no statement for the date", async () => {
    open("?data=2026-11-20", problem(404, "statement.not_found"))

    expect(
      await screen.findByText("Nenhum extrato recebido para 20/11/2026.", {
        ignore: "[role=status]",
      })
    ).toBeInTheDocument()
    expect(screen.queryByRole("tab")).not.toBeInTheDocument()
  })

  test("no divergence: everything is reconciled", async () => {
    open("?data=2026-11-20", [
      matched,
      { ...matched, externalReference: "A-2" },
    ])

    expect(
      await screen.findByText(
        "Nenhuma divergência em 20/11/2026. Os 2 itens estão conciliados."
      )
    ).toBeInTheDocument()
  })

  test("a tab without items", async () => {
    open("?data=2026-11-20&status=falta-extrato", oneOfEach)

    expect(
      await screen.findByText("Nenhum item em Falta no extrato nesta data.")
    ).toBeInTheDocument()
  })

  // The time is for the two retries the screen makes by itself: 1 s and then 2 s.
  test("after a failure, trying again brings the items and the period", async () => {
    let isDown = true
    const { clients } = fakeApi({
      "/reconciliations": (query) =>
        isDown
          ? problem(503, "down")
          : Response.json(reconciliationAnswer(oneOfEach, query)),
      "/periods/2026-11": () =>
        isDown
          ? problem(503, "down")
          : Response.json({ period: "2026-11", isClosed: false }),
    })
    show("?data=2026-11-20", clients)
    const retry = await screen.findByRole(
      "button",
      { name: "Tentar de novo" },
      { timeout: 5000 }
    )

    isDown = false
    await userEvent.click(retry)

    expect(await panel()).toBeInTheDocument()
    expect(
      await screen.findByText(/Período 2026-11 aberto/)
    ).toBeInTheDocument()
    expect(screen.queryByRole("alert")).not.toBeInTheDocument()
  }, 10_000)

  test("an error shows the trace id", async () => {
    open("?data=2026-11-20", problem(403, "auth.forbidden"))

    expect(await screen.findByRole("alert")).toHaveTextContent("00-abc-01")
  })
})

describe("an address whose item is not in the tab", () => {
  test("gone from the date: says so and keeps the list", async () => {
    open("?data=2026-11-20&ref=X-9&pos=0", oneOfEach)

    expect(
      await screen.findByText(
        "O item X-9 não está mais nesta data. O extrato pode ter sido reenviado."
      )
    ).toBeInTheDocument()
    expect(screen.getAllByRole("row")).toHaveLength(3)
  })

  test("in another tab now: says which one and goes there", async () => {
    const user = userEvent.setup()
    const { search } = open("?data=2026-11-20&ref=A-1&pos=0", oneOfEach)

    expect(
      await screen.findByText("O item A-1 agora está em Conciliados.")
    ).toBeInTheDocument()
    await user.click(screen.getByRole("button", { name: "Ver o item" }))

    expect(search()).toBe("?data=2026-11-20&status=conciliados&ref=A-1&pos=0")
    expect(await panel()).toHaveTextContent("A-1")
  })
})

describe("below 640 px", () => {
  beforeEach(() => stubWidth(true))

  test("the detail is a screen of its own, and Back returns the focus to the row", async () => {
    const user = userEvent.setup()
    const { search, router } = open("?data=2026-11-20", oneOfEach)
    const row = await screen.findByRole("row", { name: /B-1/ })
    expect(screen.queryByRole("region")).not.toBeInTheDocument()

    await user.click(row)
    expect(await panel()).toHaveTextContent("B-1")
    expect(screen.getByText("1 de 2")).toBeInTheDocument()
    expect(screen.queryByRole("grid")).not.toBeInTheDocument()

    await user.click(screen.getByRole("button", { name: "Próxima" }))
    await waitFor(() => expect(search()).toContain("ref=C-1"))

    await user.click(screen.getByRole("button", { name: "Voltar à lista" }))
    await waitFor(() =>
      expect(screen.getByRole("row", { name: /C-1/ })).toHaveFocus()
    )
    expect(search()).toBe("?data=2026-11-20")
    expect(router.state.historyAction).toBe("POP")
  })

  test("opened by a link, Back to the list stays on the screen", async () => {
    const user = userEvent.setup()
    const { search } = open("?data=2026-11-20&ref=C-1&pos=0", oneOfEach)
    await panel()

    await user.click(screen.getByRole("button", { name: "Voltar à lista" }))

    expect(search()).toBe("?data=2026-11-20&status=divergencias")
    expect(await screen.findByRole("grid")).toBeInTheDocument()
  })

  test("arrows move the focus in the list, and Enter opens the item", async () => {
    const user = userEvent.setup()
    const { search } = open("?data=2026-11-20", oneOfEach)
    await screen.findByRole("grid")

    await user.tab()
    while (!document.activeElement!.matches("tbody tr")) {
      await user.tab()
    }
    await user.keyboard("{ArrowDown}")
    expect(search()).toBe("?data=2026-11-20")

    await user.keyboard("{Enter}")
    expect(await panel()).toHaveTextContent("C-1")
  })
})
