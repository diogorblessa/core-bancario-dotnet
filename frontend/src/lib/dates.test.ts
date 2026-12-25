import { expect, test } from "vitest"
import { addDays, todayInSaoPaulo } from "./dates"

test("today is the day in São Paulo, whatever the browser's time zone", () => {
  // 22:30 of the 20th in São Paulo, already the 21st in UTC.
  expect(todayInSaoPaulo(new Date("2026-11-21T01:30:00Z"))).toBe("2026-11-20")
})

test("addDays crosses months and years", () => {
  expect(addDays("2026-12-31", 1)).toBe("2027-01-01")
  expect(addDays("2026-03-01", -1)).toBe("2026-02-28")
})
