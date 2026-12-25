import { render, screen, waitFor, within } from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { createMemoryRouter, RouterProvider } from "react-router"
import { beforeEach, describe, expect, test } from "vitest"
import { ApiProvider } from "@/api/ApiProvider"
import {
  customersAnswer,
  linesAnswer,
  makeCustomer,
  makeLines,
} from "@/test/balances"
import { fakeApi, problem } from "@/test/fakeApi"
import { stubWidth } from "@/test/matchMedia"
import { BalancesPage } from "./BalancesPage"
import type { AccountStatementLine } from "./useAccount"

beforeEach(() => stubWidth(false))

const ana = makeCustomer()
const bruno = makeCustomer({
  customerId: "c-2",
  name: "Bruno Lima",
  accountId: "a-2",
  accountStatus: "Closed",
})

const balance = (accountId: string, amount: number) => (s: URLSearchParams) =>
  Response.json({
    accountId,
    accountCode: "4.1.1.000001",
    asOf: s.get("asOf"),
    balance: amount,
  })

function open(
  search: string,
  {
    lines = makeLines(2),
    ...answers
  }: { lines?: AccountStatementLine[] } & Record<string, unknown> = {}
) {
  const { clients, calls } = fakeApi({
    "/customers": (s) => Response.json(customersAnswer([ana, bruno], s)),
    "/customers/c-1": () => Response.json(ana),
    "/customers/c-2": () => Response.json(bruno),
    "/accounts/a-1/balance": balance("a-1", 1234.5),
    "/accounts/a-2/balance": balance("a-2", 0),
    "/accounts/a-1/entries": (s) => Response.json(linesAnswer(lines, s)),
    "/accounts/a-2/entries": () => Response.json([]),
    ...(answers as Parameters<typeof fakeApi>[0]),
  })
  const router = createMemoryRouter(
    [{ path: "/saldo-e-extrato", element: <BalancesPage /> }],
    { initialEntries: ["/", `/saldo-e-extrato${search}`] }
  )
  render(
    <ApiProvider clients={clients}>
      <RouterProvider router={router} />
    </ApiProvider>
  )
  return {
    router,
    search: () => router.state.location.search,
    asked: (path: string, name: string) =>
      calls
        .filter((url) => url.pathname === path)
        .map((url) => url.searchParams.get(name)),
  }
}

const plain = (element: HTMLElement) =>
  element.textContent.replaceAll("\u00a0", " ")
const account = () => screen.getByRole("region", { name: "Conta do cliente" })
const rows = async () => {
  const table = await screen.findByRole("table", { name: "Extrato" })
  return within(table).getAllByRole("row").slice(1)
}

describe("opened by the address", () => {
  test("without a customer, asks for one", () => {
    open("")

    expect(screen.getByText("Nenhum cliente escolhido.")).toBeInTheDocument()
  })

  test("shows who it is, the balance on the date and the statement", async () => {
    const { asked } = open("?cliente=c-1&data=2026-11-20&pagina=1", {
      lines: [
        { ...makeLines(1)[0], description: "Depósito", amount: 1500 },
        {
          ...makeLines(1)[0],
          journalEntryId: "e-2",
          bookingDate: "2026-11-12",
          description: "Saque",
          side: "Debit",
          amount: 265.5,
        },
      ],
    })

    expect(
      await screen.findByRole("heading", { name: "Ana Souza" })
    ).toBeInTheDocument()
    expect(account()).toHaveTextContent("***.982.247-**")
    expect(account()).toHaveTextContent("4.1.1.000001")
    await waitFor(() =>
      expect(plain(account())).toContain("Saldo em 20/11/2026R$ 1.234,50")
    )
    expect(asked("/accounts/a-1/balance", "asOf")).toEqual(["2026-11-20"])
    expect((await rows()).map(plain)).toEqual([
      "10/11/2026DepósitoCréditoR$ 1.500,00",
      "12/11/2026SaqueDébitoR$ 265,50",
    ])
  })

  test("a customer that does not exist", async () => {
    open("?cliente=c-9", {
      "/customers/c-9": () => problem(404, "customer.not_found"),
    })

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Cliente não encontrado."
    )
  })

  test("a closed account says so, and an account without entries too", async () => {
    open("?cliente=c-2")

    expect(await screen.findByText("Conta encerrada")).toBeInTheDocument()
    expect(
      await screen.findByText("Nenhum lançamento nesta conta.")
    ).toBeInTheDocument()
  })
})

describe("choosing a customer", () => {
  test("opens the first page, keeps the date, clears the search and moves the focus", async () => {
    const user = userEvent.setup()
    const { search } = open("?cliente=c-1&data=2026-11-10&pagina=3")
    const field = screen.getByRole("searchbox", { name: "Cliente" })

    await user.type(field, "bru")
    const link = await screen.findByRole("link", { name: "Bruno Lima" })
    expect(
      screen.queryByRole("region", { name: "Conta do cliente" })
    ).not.toBeInTheDocument()
    await user.click(link)

    expect(search()).toBe("?cliente=c-2&data=2026-11-10&pagina=1")
    expect(field).toHaveValue("")
    expect(account()).toHaveFocus()
    expect(
      await screen.findByRole("heading", { name: "Bruno Lima" })
    ).toBeInTheDocument()
  })

  test("Back returns to the results", async () => {
    const user = userEvent.setup()
    const { router } = open("")
    const field = screen.getByRole("searchbox", { name: "Cliente" })
    await user.type(field, "bru")
    await user.click(await screen.findByRole("link", { name: "Bruno Lima" }))

    await router.navigate(-1)

    expect(
      await screen.findByRole("link", { name: "Bruno Lima" })
    ).toBeInTheDocument()
    expect(field).toHaveValue("bru")
  })

  test("deleting the text returns to the account without taking the focus", async () => {
    const user = userEvent.setup()
    open("")
    const field = screen.getByRole("searchbox", { name: "Cliente" })
    await user.type(field, "bru")
    await user.click(await screen.findByRole("link", { name: "Bruno Lima" }))

    await user.type(field, "an")
    await user.clear(field)

    expect(account()).toBeInTheDocument()
    expect(field).toHaveFocus()
  })
})

describe("the balance date", () => {
  test("the previous day asks for that balance and keeps the page of the statement", async () => {
    const user = userEvent.setup()
    const { search, asked } = open("?cliente=c-1&data=2026-11-20&pagina=2", {
      lines: makeLines(60),
    })
    await rows()

    await user.click(screen.getByRole("button", { name: "Dia anterior" }))

    expect(search()).toBe("?cliente=c-1&data=2026-11-19&pagina=2")
    await waitFor(() =>
      expect(asked("/accounts/a-1/balance", "asOf")).toEqual([
        "2026-11-20",
        "2026-11-19",
      ])
    )
  })

  test("does not go past today", async () => {
    open("?cliente=c-1")

    expect(
      await screen.findByRole("button", { name: "Próximo dia" })
    ).toHaveAttribute("aria-disabled", "true")
  })

  test("a future date in the address is explained", async () => {
    open("?cliente=c-1&data=2999-01-01", {
      "/accounts/a-1/balance": () => problem(422, "balance.as_of_in_future"),
    })

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "A data do saldo não pode ser futura."
    )
    expect(await rows()).toHaveLength(2)
  })
})

test("on a narrow screen, Crédito or Débito goes under the description", async () => {
  stubWidth(true)
  open("?cliente=c-1", { lines: makeLines(1) })

  expect((await rows()).map(plain)).toEqual([
    "10/11/2026Lançamento 1CréditoR$ 1,00",
  ])
  expect(
    screen.getAllByRole("columnheader").map((header) => header.textContent)
  ).toEqual(["Data", "Descrição", "Valor"])
})

describe("the pages of the statement", () => {
  test("one page has no buttons", async () => {
    open("?cliente=c-1", { lines: makeLines(3) })

    await rows()

    expect(
      screen.queryByRole("button", { name: "Próxima" })
    ).not.toBeInTheDocument()
  })

  test("exactly one full page has no buttons either", async () => {
    open("?cliente=c-1", { lines: makeLines(50) })

    expect(await rows()).toHaveLength(50)

    await waitFor(() =>
      expect(
        screen.queryByRole("button", { name: "Próxima" })
      ).not.toBeInTheDocument()
    )
  })

  test("Próxima and Anterior go through the pages and stop at the ends", async () => {
    const user = userEvent.setup()
    const { search } = open("?cliente=c-1&data=2026-11-20&pagina=1", {
      lines: makeLines(60),
    })
    await rows()
    const next = await screen.findByRole("button", { name: "Próxima" })
    const previous = screen.getByRole("button", { name: "Anterior" })
    expect(previous).toHaveAttribute("aria-disabled", "true")

    await user.click(next)

    expect(search()).toBe("?cliente=c-1&data=2026-11-20&pagina=2")
    expect(await rows()).toHaveLength(10)
    expect(next).toHaveAttribute("aria-disabled", "true")
    expect(next).toHaveFocus()

    await user.click(previous)
    expect(await rows()).toHaveLength(50)
  })

  test("a page beyond the last one offers the first", async () => {
    const user = userEvent.setup()
    const { search } = open("?cliente=c-1&data=2026-11-20&pagina=9")

    expect(
      await screen.findByText("Nenhum lançamento na página 9.")
    ).toBeInTheDocument()
    await user.click(
      screen.getByRole("button", { name: "Ir para a primeira página" })
    )

    expect(search()).toBe("?cliente=c-1&data=2026-11-20&pagina=1")
    expect(await rows()).toHaveLength(2)
  })
})
