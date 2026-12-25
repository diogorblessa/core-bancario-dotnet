import type { AccountStatementLine } from "@/features/balances/useAccount"
import type { Customer } from "@/features/balances/useCustomers"

export const makeCustomer = (change: Partial<Customer> = {}): Customer => ({
  customerId: "c-1",
  name: "Ana Souza",
  document: "***.982.247-**",
  accountId: "a-1",
  accountCode: "4.1.1.000001",
  accountStatus: "Active",
  ...change,
})

export const makeLines = (count: number): AccountStatementLine[] =>
  Array.from({ length: count }, (_, i) => ({
    journalEntryId: `e-${i + 1}`,
    bookingDate: "2026-11-10",
    description: `Lançamento ${i + 1}`,
    side: "Credit",
    amount: i + 1,
  }))

/** Answers GET /customers like the API: a part of the name, in any case, one page. */
export function customersAnswer(
  customers: Customer[],
  search: URLSearchParams
) {
  const part = search.get("search")!.toLowerCase()
  const found = customers.filter(({ name }) =>
    name.toLowerCase().includes(part)
  )
  return {
    totalItems: found.length,
    items: found.slice(0, Number(search.get("pageSize"))),
  }
}

/** Answers GET /accounts/{id}/entries like the API: up to the date, one page, with the total. */
export function linesAnswer(
  lines: AccountStatementLine[],
  search: URLSearchParams
) {
  const page = Number(search.get("page"))
  const pageSize = Number(search.get("pageSize"))
  const upToDate = lines.filter(
    ({ bookingDate }) => bookingDate <= search.get("asOf")!
  )
  return {
    totalItems: upToDate.length,
    items: upToDate.slice((page - 1) * pageSize, page * pageSize),
  }
}
