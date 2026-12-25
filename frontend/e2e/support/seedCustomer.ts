import { connect } from "./api.ts"
import { newCpf } from "./newCpf.ts"

/** Without a space to break the line at: it must not push the amount out of the screen. */
export const longDescription = `TED ${"0123456789".repeat(12)}`

/** A new customer in every run, with two deposits today: R$ 1.000,00 and R$ 234,56. */
export async function seedCustomer(baseURL: string) {
  const api = await connect(baseURL)
  const today = new Date().toLocaleDateString("en-CA", {
    timeZone: "America/Sao_Paulo",
  })
  const run = Date.now()
  const name = `Cliente E2E Saldo ${run}`
  const document = newCpf()

  const { customerId, accountId, accountCode } = await (
    await api.ledger("/customers", { name, document })
  ).json()
  for (const [number, amount, description] of [
    [1, 1000, "Depósito em dinheiro"],
    [2, 234.56, longDescription],
  ]) {
    await api.ledger("/deposits", {
      accountId,
      amount,
      bookingDate: today,
      externalReference: `E2E-SALDO-${run}-${number}`,
      description,
    })
  }

  return {
    today,
    name,
    customerId: customerId as string,
    accountCode: accountCode as string,
    maskedDocument: `***.${document.slice(3, 6)}.${document.slice(6, 9)}-**`,
  }
}
