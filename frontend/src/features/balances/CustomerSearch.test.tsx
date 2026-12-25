import { render, screen, waitFor, within } from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { useState } from "react"
import { MemoryRouter } from "react-router"
import { expect, test } from "vitest"
import { ApiProvider } from "@/api/ApiProvider"
import { customersAnswer, makeCustomer } from "@/test/balances"
import { fakeApi, problem } from "@/test/fakeApi"
import { CustomerSearch } from "./CustomerSearch"
import type { Customer } from "./useCustomers"

function Search() {
  const [text, setText] = useState("")
  return (
    <CustomerSearch
      text={text}
      onTextChange={setText}
      linkTo={(customerId) => `?cliente=${customerId}`}
    />
  )
}

function open(answer: Customer[] | Response) {
  const { clients, calls } = fakeApi({
    "/customers": (search) =>
      answer instanceof Response
        ? answer.clone()
        : Response.json(customersAnswer(answer, search)),
  })
  render(
    <ApiProvider clients={clients}>
      <MemoryRouter>
        <Search />
      </MemoryRouter>
    </ApiProvider>
  )
  return {
    field: screen.getByRole("searchbox", { name: "Cliente" }),
    searches: () => calls.map((url) => url.searchParams.get("search")),
  }
}

const ana = makeCustomer()
const mariana = makeCustomer({
  customerId: "c-2",
  name: "Mariana Lima",
  accountCode: "4.1.1.000002",
  accountStatus: "Closed",
})

test("typing asks the API once, after the pause, and shows the masked CPF and the account", async () => {
  const user = userEvent.setup()
  const { field, searches } = open([ana, mariana])

  await user.type(field, "ana")

  const link = await screen.findByRole("link", { name: "Ana Souza" })
  expect(searches()).toEqual(["ana"])
  expect(link).toHaveAttribute("href", "/?cliente=c-1")
  const row = within(link.closest("tr")!)
  expect(row.getByText("***.982.247-**")).toBeInTheDocument()
  expect(row.getByText("4.1.1.000001")).toBeInTheDocument()
  expect(row.queryByText("Conta encerrada")).not.toBeInTheDocument()
  expect(screen.getByRole("status")).toHaveTextContent("2 clientes encontrados")
})

test("two letters are enough, one is not, and spaces around do not count", async () => {
  const user = userEvent.setup()
  const { field, searches } = open([ana])

  await user.type(field, " a ")
  await new Promise((resolve) => setTimeout(resolve, 400))
  expect(searches()).toEqual([])

  await user.clear(field)
  await user.type(field, " an ")
  await screen.findByRole("link", { name: "Ana Souza" })
  expect(searches()).toEqual(["an"])
})

test("a closed account says so", async () => {
  const user = userEvent.setup()
  const { field } = open([mariana])

  await user.type(field, "mari")

  expect(await screen.findByText("Conta encerrada")).toBeInTheDocument()
})

test("nobody with that name", async () => {
  const user = userEvent.setup()
  const { field } = open([ana])

  await user.type(field, "zz")

  expect(
    await screen.findByText("Nenhum cliente com “zz” no nome.", {
      ignore: "[role=status]",
    })
  ).toBeInTheDocument()
})

test("more matches than fit: says how many and how to narrow", async () => {
  const user = userEvent.setup()
  const { field } = open(
    Array.from({ length: 25 }, (_, i) =>
      makeCustomer({ customerId: `c-${i}`, name: `Ana ${i}` })
    )
  )

  await user.type(field, "ana")

  expect(
    await screen.findByText(
      "Mostrando 20 de 25 clientes. Digite mais do nome para achar os outros."
    )
  ).toBeInTheDocument()
  expect(screen.getAllByRole("link")).toHaveLength(20)
})

test("a refusal shows the error state", async () => {
  const user = userEvent.setup()
  const { field, searches } = open(problem(422, "query.invalid_page"))

  await user.type(field, "ana")

  await waitFor(() => expect(screen.getByRole("alert")).toBeInTheDocument())
  expect(searches()).toEqual(["ana"])
})
