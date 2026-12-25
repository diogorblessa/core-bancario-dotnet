import { addDays, isDate, todayInSaoPaulo } from "@/lib/dates"
import { tabs, type Tab } from "./statusLabels"

/** What the address says. A reference may repeat in a date, so `pos` tells which one. */
export type ReconciliationUrlState = {
  date: string
  tab: Tab
  ref: string | null
  pos: number | null
}

/** Yesterday in São Paulo: the statement of a day arrives the next morning. */
export const defaultDate = (now: Date) => addDays(todayInSaoPaulo(now), -1)

export function parseReconciliationUrl(
  search: URLSearchParams,
  now: Date
): ReconciliationUrlState {
  const date = search.get("data")
  const status = search.get("status")
  const pos = search.get("pos")

  return {
    date: date && isDate(date) ? date : defaultDate(now),
    tab: tabs.find(({ tab }) => tab === status)?.tab ?? "divergencias",
    ref: search.get("ref"),
    pos: pos && /^\d+$/.test(pos) ? Number(pos) : null,
  }
}

export function toSearchParams({
  date,
  tab,
  ref,
  pos,
}: ReconciliationUrlState): URLSearchParams {
  const search = new URLSearchParams({ data: date, status: tab })
  if (ref !== null) {
    search.set("ref", ref)
    if (pos !== null) {
      search.set("pos", String(pos))
    }
  }
  return search
}
