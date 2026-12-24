import type { ReconciliationItem } from "@/features/reconciliation/useReconciliation"

export function makeItem(
  change: Partial<ReconciliationItem> = {}
): ReconciliationItem {
  return {
    date: "2026-11-20",
    externalReference: "DEP-000417",
    position: 0,
    status: "AmountMismatch",
    journalEntryId: "7c1e2f0a-0000-4000-8000-000000009a42",
    ledgerAmount: 200,
    statementAmount: 201,
    difference: 1,
    ...change,
  }
}

/** Answers GET /reconciliations like the service: filters by status, pages, and counts the whole date. */
export function reconciliationAnswer(
  items: ReconciliationItem[],
  search: URLSearchParams
) {
  const statuses = search.getAll("status")
  const page = Number(search.get("page"))
  const pageSize = Number(search.get("pageSize"))
  const filtered = items.filter((item) => statuses.includes(item.status))
  const count = (status: string) =>
    items.filter((item) => item.status === status).length

  return {
    date: search.get("date"),
    statementUploadedAt: "2026-11-21T10:12:00Z",
    summary: {
      Matched: count("Matched"),
      MissingInLedger: count("MissingInLedger"),
      MissingInStatement: count("MissingInStatement"),
      AmountMismatch: count("AmountMismatch"),
    },
    totalItems: filtered.length,
    page,
    pageSize,
    items: filtered.slice((page - 1) * pageSize, page * pageSize),
  }
}
