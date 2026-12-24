import { Badge } from "@/components/ui/badge"
import { statusLabels, type ReconciliationStatus } from "./statusLabels"

const variants = {
  Matched: "success",
  MissingInLedger: "warning",
  MissingInStatement: "warning",
  AmountMismatch: "destructive",
} as const

export const StatusBadge = ({ status }: { status: ReconciliationStatus }) => (
  <Badge variant={variants[status]}>{statusLabels[status]}</Badge>
)
