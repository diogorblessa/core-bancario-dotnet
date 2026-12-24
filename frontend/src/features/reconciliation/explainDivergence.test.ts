import { expect, test } from "vitest"
import { makeItem } from "@/test/reconciliation"
import { explainDivergence } from "./explainDivergence"

// U+00A0 between "R$" and the number.
const plain = (text: string) => text.replaceAll("\u00a0", " ")

test("AmountMismatch, statement above the ledger", () => {
  const item = makeItem({
    status: "AmountMismatch",
    ledgerAmount: 200,
    statementAmount: 201,
    difference: 1,
  })

  expect(plain(explainDivergence(item))).toBe(
    "O extrato traz R$ 201,00 e o razão, R$ 200,00. O extrato tem R$ 1,00 a mais."
  )
})

test("AmountMismatch, statement below the ledger", () => {
  const item = makeItem({
    status: "AmountMismatch",
    ledgerAmount: 1020,
    statementAmount: 1002,
    difference: -18,
  })

  expect(plain(explainDivergence(item))).toBe(
    "O extrato traz R$ 1.002,00 e o razão, R$ 1.020,00. O extrato tem R$ 18,00 a menos."
  )
})

test("MissingInLedger", () => {
  const item = makeItem({
    status: "MissingInLedger",
    journalEntryId: null,
    ledgerAmount: null,
    statementAmount: 1250,
    difference: 1250,
  })

  expect(plain(explainDivergence(item))).toBe(
    "O extrato traz R$ 1.250,00, mas o razão não tem lançamento com essa referência na data."
  )
})

test("MissingInStatement", () => {
  const item = makeItem({
    status: "MissingInStatement",
    ledgerAmount: 3400,
    statementAmount: null,
    difference: -3400,
  })

  expect(plain(explainDivergence(item))).toBe(
    "O razão tem R$ 3.400,00, mas o extrato não traz essa referência na data."
  )
})

test("Matched", () => {
  const item = makeItem({
    status: "Matched",
    ledgerAmount: 100,
    statementAmount: 100,
    difference: 0,
  })

  expect(plain(explainDivergence(item))).toBe(
    "Razão e extrato trazem R$ 100,00."
  )
})
