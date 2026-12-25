import { isDate, todayInSaoPaulo } from "@/lib/dates"

/** What the address says. The balance and the statement go up to the end of the date; the page is the statement's. */
export type BalancesUrlState = {
  customerId: string | null
  date: string
  page: number
}

export function parseBalancesUrl(
  search: URLSearchParams,
  now: Date
): BalancesUrlState {
  const date = search.get("data")
  const page = search.get("pagina")

  return {
    customerId: search.get("cliente") || null,
    date: date && isDate(date) ? date : todayInSaoPaulo(now),
    // Seven digits always fit in the API's int.
    page: page && /^[1-9]\d{0,6}$/.test(page) ? Number(page) : 1,
  }
}

export function toSearchParams({
  customerId,
  date,
  page,
}: BalancesUrlState): URLSearchParams {
  const search = new URLSearchParams()
  if (customerId !== null) {
    search.set("cliente", customerId)
  }
  search.set("data", date)
  search.set("pagina", String(page))
  return search
}
