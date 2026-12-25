const dateInSaoPaulo = new Intl.DateTimeFormat("en-CA", {
  timeZone: "America/Sao_Paulo",
  year: "numeric",
  month: "2-digit",
  day: "2-digit",
})

/** The day it is in São Paulo, whatever the browser's time zone. */
export const todayInSaoPaulo = (now: Date) => dateInSaoPaulo.format(now)

/** Works on the calendar only. UTC has no daylight saving time, so a day there always has 24 hours. */
export function addDays(isoDate: string, days: number): string {
  const date = new Date(`${isoDate}T00:00:00Z`)
  date.setUTCDate(date.getUTCDate() + days)
  return date.toISOString().slice(0, 10)
}

/** The year limit also refuses what a date field holds while the year is being typed (0002, 0020, 0202). */
export function isDate(text: string): boolean {
  return (
    /^[2-9]\d{3}-\d{2}-\d{2}$/.test(text) &&
    !Number.isNaN(Date.parse(text)) &&
    addDays(text, 0) === text
  )
}
