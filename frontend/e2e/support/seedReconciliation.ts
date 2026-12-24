import { expect } from "@playwright/test"
import { connect, type Api } from "./api.ts"

type Entry = {
  externalReference: string | null
  side: "Debit" | "Credit"
  amount: number
}

/**
 * Four new deposits today and a statement of the day with one divergence of each kind: without the first deposit, with
 * another amount for the second, and with a line the ledger does not have. What was already there comes out matched, so
 * the tests can run again on the same database.
 */
export async function seedReconciliation(baseURL: string) {
  const api = await connect(baseURL)
  const date = new Date().toLocaleDateString("en-CA", {
    timeZone: "America/Sao_Paulo",
  })
  const run = Date.now()
  const reference = (suffix: number | "X") => `E2E-${run}-${suffix}`

  const { accountId } = await (
    await api.ledger("/customers", { name: "Cliente E2E", document: newCpf() })
  ).json()
  for (const number of [1, 2, 3, 4]) {
    await api.ledger("/deposits", {
      accountId,
      amount: number * 100,
      bookingDate: date,
      externalReference: reference(number),
      description: "Depósito do teste de tela",
    })
  }

  const entries = await readSettlementEntries(api, date)
  const lines = entries
    .filter((entry) => entry.externalReference !== reference(1))
    .map(({ externalReference, side, amount }) => {
      const signed = side === "Debit" ? amount : -amount
      const mismatch = externalReference === reference(2) ? 1 : 0
      return `${externalReference},${date},${(signed + mismatch).toFixed(2)}`
    })
  lines.push(`${reference("X")},${date},50.00`)

  const form = new FormData()
  form.set("date", date)
  form.set(
    "file",
    new Blob([["external_reference,date,amount", ...lines, ""].join("\n")]),
    "extrato.csv"
  )
  await api.reconciliation("/statements", form)

  // The ledger's side arrives through RabbitMQ, so the counts settle a little later.
  const matched = entries.length - 2
  await expect
    .poll(
      async () => {
        const answer = await api.reconciliation(`/reconciliations?date=${date}`)
        return (await answer.json()).summary
      },
      { timeout: 30_000 }
    )
    .toEqual({
      Matched: matched,
      AmountMismatch: 1,
      MissingInStatement: 1,
      MissingInLedger: 1,
    })

  return {
    date,
    matched,
    total: entries.length + 1,
    missingInStatement: reference(1),
    amountMismatch: reference(2),
    missingInLedger: reference("X"),
  }
}

async function readSettlementEntries(api: Api, date: string) {
  const pageSize = 200
  const entries: Entry[] = []
  for (let page = 1; ; page++) {
    const answer = await api.ledger(
      `/accounts/by-code/1.1.2/entries?date=${date}&page=${page}&pageSize=${pageSize}`
    )
    const batch = (await answer.json()) as Entry[]
    entries.push(...batch)
    if (batch.length < pageSize) {
      return entries
    }
  }
}

/** Nine random digits and the two check digits. */
function newCpf() {
  const digits = Array.from({ length: 9 }, () => Math.floor(Math.random() * 10))
  for (const length of [9, 10]) {
    const sum = digits
      .slice(0, length)
      .reduce((total, digit, i) => total + digit * (length + 1 - i), 0)
    digits.push(((sum * 10) % 11) % 10)
  }
  return digits.join("")
}
