import { describe, expect, test } from "vitest"
import {
  parseBalancesUrl,
  toSearchParams,
  type BalancesUrlState,
} from "./balancesUrl"

// 22:30 of the 20th in São Paulo, already the 21st in UTC.
const now = new Date("2026-11-21T01:30:00Z")

const parse = (search: string) =>
  parseBalancesUrl(new URLSearchParams(search), now)

describe("the address", () => {
  test("round trip", () => {
    const state: BalancesUrlState = {
      customerId: "7c1e2f0a-0000-4000-8000-000000009a42",
      date: "2026-11-15",
      page: 3,
    }

    expect(parseBalancesUrl(toSearchParams(state), now)).toEqual(state)
  })

  test("uses the names cliente, data and pagina", () => {
    expect(
      toSearchParams({
        customerId: "c-1",
        date: "2026-11-20",
        page: 2,
      }).toString()
    ).toBe("cliente=c-1&data=2026-11-20&pagina=2")
  })

  test("without a customer, cliente stays out", () => {
    expect(
      toSearchParams({
        customerId: null,
        date: "2026-11-20",
        page: 1,
      }).toString()
    ).toBe("data=2026-11-20&pagina=1")
  })

  test.each(["", "cliente="])(
    "without a customer (%j), opens today in São Paulo on the first page",
    (search) => {
      expect(parse(search)).toEqual({
        customerId: null,
        date: "2026-11-20",
        page: 1,
      })
    }
  )

  test("a date that does not exist becomes today", () => {
    expect(parse("data=2026-02-30").date).toBe("2026-11-20")
  })

  test.each(["0", "-1", "1.5", "x", "99999999999"])(
    "a page that cannot be (%s) becomes the first one",
    (page) => {
      expect(parse(`pagina=${page}`).page).toBe(1)
    }
  )
})
