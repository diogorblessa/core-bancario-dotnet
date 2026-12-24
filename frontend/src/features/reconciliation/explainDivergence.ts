import { formatAmount, formatBRL } from "@/lib/format"
import type { ReconciliationItem } from "./useReconciliation"

export function explainDivergence(item: ReconciliationItem): string {
  const ledger = formatAmount(item.ledgerAmount)
  const statement = formatAmount(item.statementAmount)

  switch (item.status) {
    case "AmountMismatch": {
      const difference = formatBRL(Math.abs(item.difference))
      const direction = item.difference > 0 ? "a mais" : "a menos"
      return `O extrato traz ${statement} e o razão, ${ledger}. O extrato tem ${difference} ${direction}.`
    }
    case "MissingInLedger":
      return `O extrato traz ${statement}, mas o razão não tem lançamento com essa referência na data.`
    case "MissingInStatement":
      return `O razão tem ${ledger}, mas o extrato não traz essa referência na data.`
    case "Matched":
      return `Razão e extrato trazem ${ledger}.`
  }
}
