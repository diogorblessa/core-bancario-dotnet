import { tabs, type Tab } from "./statusLabels"

/** What the address says. A reference may repeat in a date, so `pos` tells which one. */
export type ReconciliationUrlState = {
  date: string
  tab: Tab
  ref: string | null
  pos: number | null
}

const dateInSaoPaulo = new Intl.DateTimeFormat("en-CA", {
  timeZone: "America/Sao_Paulo",
  year: "numeric",
  month: "2-digit",
  day: "2-digit",
})

/** Works on the calendar only. UTC has no daylight saving time, so a day there always has 24 hours. */
export function addDays(isoDate: string, days: number): string {
  const date = new Date(`${isoDate}T00:00:00Z`)
  date.setUTCDate(date.getUTCDate() + days)
  return date.toISOString().slice(0, 10)
}

/** Yesterday in São Paulo: the statement of a day arrives the next morning. */
export const defaultDate = (now: Date) =>
  addDays(dateInSaoPaulo.format(now), -1)

/** The year limit also refuses what a date field holds while the year is being typed (0002, 0020, 0202). */
export function isDate(text: string): boolean {
  return (
    /^[2-9]\d{3}-\d{2}-\d{2}$/.test(text) &&
    !Number.isNaN(Date.parse(text)) &&
    addDays(text, 0) === text
  )
}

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
