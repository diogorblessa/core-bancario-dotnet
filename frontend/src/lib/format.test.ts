import { describe, expect, test } from "vitest"
import {
  formatAmount,
  formatBRL,
  formatDate,
  formatDateTime,
  formatFileSize,
  formatMonth,
} from "./format"

// U+00A0 (no-break space) after "R$" and U+2212 (minus sign), written as escapes because they look like others.
describe("formatBRL", () => {
  test("uses the pt-BR format", () => {
    expect(formatBRL(1250)).toBe("R$\u00a01.250,00")
  })

  test("signed shows the plus sign", () => {
    expect(formatBRL(1, { signed: true })).toBe("+R$\u00a01,00")
  })

  test("signed shows a true minus sign", () => {
    expect(formatBRL(-3400, { signed: true })).toBe("\u2212R$\u00a03.400,00")
  })

  test("unsigned negative also shows a true minus sign", () => {
    expect(formatBRL(-500)).toBe("\u2212R$\u00a0500,00")
  })

  test("signed zero has no sign", () => {
    expect(formatBRL(0, { signed: true })).toBe("R$\u00a00,00")
  })
})

test("formatAmount shows a dash when the side has no amount", () => {
  expect(formatAmount(1250)).toBe("R$\u00a01.250,00")
  expect(formatAmount(null)).toBe("—")
})

describe("dates", () => {
  test("formatDate turns an ISO date around without a time zone", () => {
    expect(formatDate("2026-11-20")).toBe("20/11/2026")
  })

  test("formatDateTime shows the São Paulo time", () => {
    expect(formatDateTime("2026-11-21T01:30:00Z")).toBe("20/11/2026 às 22:30")
  })
})

test("a month is written out", () => {
  expect(formatMonth("2026-01")).toBe("janeiro de 2026")
  expect(formatMonth("2026-12")).toBe("dezembro de 2026")
})

test.each([
  [0, "0 byte"],
  [999, "999 bytes"],
  [1000, "1 kB"],
  [2412, "2,4 kB"],
  [999_949, "999,9 kB"],
  [999_950, "1 MB"],
  [12_340_000, "12,3 MB"],
])("a file of %i bytes has %s", (bytes, text) => {
  expect(formatFileSize(bytes)).toBe(text)
})
