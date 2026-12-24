import { expect, test } from "vitest"
import {
  countInTab,
  itemsInTab,
  statusLabels,
  tabOf,
  tabs,
  tabStatuses,
} from "./statusLabels"

const summary = {
  Matched: 1236,
  AmountMismatch: 5,
  MissingInStatement: 4,
  MissingInLedger: 3,
}

test("each status has its label", () => {
  expect(statusLabels).toEqual({
    Matched: "Conciliado",
    MissingInLedger: "Falta no razão",
    MissingInStatement: "Falta no extrato",
    AmountMismatch: "Valor divergente",
  })
})

test("the tabs, in order, with the count of their statuses", () => {
  expect(
    tabs.map(({ tab, label }) => [label, countInTab(summary, tab)])
  ).toEqual([
    ["Divergências", 12],
    ["Valor divergente", 5],
    ["Falta no extrato", 4],
    ["Falta no razão", 3],
    ["Conciliados", 1236],
    ["Todos", 1248],
  ])
})

test("Divergências asks for the three statuses that are not a match", () => {
  expect(tabStatuses("divergencias").toSorted()).toEqual([
    "AmountMismatch",
    "MissingInLedger",
    "MissingInStatement",
  ])
})

test("each status has a tab of its own", () => {
  expect(tabOf("Matched")).toBe("conciliados")
  expect(tabOf("MissingInLedger")).toBe("falta-razao")
})

test("the count in words, for the screen reader", () => {
  expect(itemsInTab(12, "divergencias")).toBe("12 itens em Divergências")
  expect(itemsInTab(1, "valor")).toBe("1 item em Valor divergente")
  expect(itemsInTab(1236, "conciliados")).toBe("1.236 itens em Conciliados")
})
