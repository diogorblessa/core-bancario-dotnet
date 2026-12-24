import { describe, expect, test } from "vitest"
import {
  addDays,
  defaultDate,
  parseReconciliationUrl,
  toSearchParams,
  type ReconciliationUrlState,
} from "./reconciliationUrl"

// 22:30 of the 20th in São Paulo, already the 21st in UTC.
const now = new Date("2026-11-21T01:30:00Z")

const parse = (search: string) =>
  parseReconciliationUrl(new URLSearchParams(search), now)

test("the default date is yesterday in São Paulo, whatever the browser's time zone", () => {
  expect(defaultDate(now)).toBe("2026-11-19")
  expect(defaultDate(new Date("2026-03-01T12:00:00Z"))).toBe("2026-02-28")
})

test("addDays crosses months and years", () => {
  expect(addDays("2026-12-31", 1)).toBe("2027-01-01")
  expect(addDays("2026-03-01", -1)).toBe("2026-02-28")
})

describe("the address", () => {
  test("round trip", () => {
    const state: ReconciliationUrlState = {
      date: "2026-11-20",
      tab: "falta-razao",
      ref: "BOL 778/120&x",
      pos: 1,
    }

    expect(parseReconciliationUrl(toSearchParams(state), now)).toEqual(state)
  })

  test("uses the names data, status, ref and pos", () => {
    expect(
      toSearchParams({
        date: "2026-11-20",
        tab: "divergencias",
        ref: "DEP-000417",
        pos: 0,
      }).toString()
    ).toBe("data=2026-11-20&status=divergencias&ref=DEP-000417&pos=0")
  })

  test("without an item, ref and pos stay out", () => {
    expect(
      toSearchParams({
        date: "2026-11-20",
        tab: "todos",
        ref: null,
        pos: null,
      }).toString()
    ).toBe("data=2026-11-20&status=todos")
  })

  test("empty, opens the divergences of yesterday", () => {
    expect(parse("")).toEqual({
      date: "2026-11-19",
      tab: "divergencias",
      ref: null,
      pos: null,
    })
  })

  test("an unknown tab becomes divergencias", () => {
    expect(parse("status=outra").tab).toBe("divergencias")
  })

  test.each(["ontem", "2026-02-30", "20/11/2026", "0002-01-01"])(
    "a date that does not exist (%s) becomes the default one",
    (date) => {
      expect(parse(`data=${date}`).date).toBe("2026-11-19")
    }
  )

  test("a position that is not a number is ignored", () => {
    expect(parse("ref=A&pos=x")).toMatchObject({ ref: "A", pos: null })
  })
})
