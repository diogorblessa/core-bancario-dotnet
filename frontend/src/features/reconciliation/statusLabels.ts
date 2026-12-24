import type { components } from "@/api/generated/reconciliation-service"

export type ReconciliationStatus = components["schemas"]["ReconciliationStatus"]

export type Tab =
  | "divergencias"
  | "valor"
  | "falta-extrato"
  | "falta-razao"
  | "conciliados"
  | "todos"

export const statusLabels: Record<ReconciliationStatus, string> = {
  Matched: "Conciliado",
  MissingInLedger: "Falta no razão",
  MissingInStatement: "Falta no extrato",
  AmountMismatch: "Valor divergente",
}

const divergences: ReconciliationStatus[] = [
  "AmountMismatch",
  "MissingInStatement",
  "MissingInLedger",
]

export const tabs: {
  tab: Tab
  label: string
  statuses: ReconciliationStatus[]
}[] = [
  { tab: "divergencias", label: "Divergências", statuses: divergences },
  { tab: "valor", label: "Valor divergente", statuses: ["AmountMismatch"] },
  {
    tab: "falta-extrato",
    label: "Falta no extrato",
    statuses: ["MissingInStatement"],
  },
  {
    tab: "falta-razao",
    label: "Falta no razão",
    statuses: ["MissingInLedger"],
  },
  { tab: "conciliados", label: "Conciliados", statuses: ["Matched"] },
  { tab: "todos", label: "Todos", statuses: ["Matched", ...divergences] },
]

const find = (tab: Tab) => tabs.find((entry) => entry.tab === tab)!

export const tabLabel = (tab: Tab) => find(tab).label

export const tabStatuses = (tab: Tab) => find(tab).statuses

/** The tab with only this status. */
export const tabOf = (status: ReconciliationStatus) =>
  tabs.find(({ statuses }) => statuses.length === 1 && statuses[0] === status)!
    .tab

/** How many items of the date the tab has, from the API's summary. */
export const countInTab = (summary: Record<string, number>, tab: Tab) =>
  tabStatuses(tab).reduce((total, status) => total + summary[status], 0)

export const formatCount = (count: number) => count.toLocaleString("pt-BR")

export const itemsInTab = (count: number, tab: Tab) =>
  `${formatCount(count)} ${count === 1 ? "item" : "itens"} em ${tabLabel(tab)}`
