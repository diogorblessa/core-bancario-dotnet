import { useEffect, useRef, type KeyboardEvent } from "react"
import { Skeleton } from "@/components/ui/skeleton"
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table"
import { formatAmount, formatBRL } from "@/lib/format"
import { StatusBadge } from "./StatusBadge"
import type { ReconciliationItem } from "./useReconciliation"

// Below 900 px the two amounts are only in the panel.
const wideOnly = "hidden min-[900px]:table-cell"
const amount = "text-right tabular-nums"

function Header() {
  return (
    <TableHeader>
      <TableRow>
        <TableHead>Status</TableHead>
        <TableHead>Referência</TableHead>
        <TableHead className={`${wideOnly} text-right`}>Razão</TableHead>
        <TableHead className={`${wideOnly} text-right`}>Extrato</TableHead>
        <TableHead className="text-right">Diferença</TableHead>
      </TableRow>
    </TableHeader>
  )
}

/**
 * One row at a time is in the Tab order; ↑ and ↓ go through the others. `onMove` is the arrows, `onOpen` a click or
 * Enter: side by side both select the item, and below 640 px only the second one leaves the list.
 */
export function ReconciliationTable({
  items,
  selectedIndex,
  initialFocusIndex,
  onMove,
  onOpen,
}: {
  items: ReconciliationItem[]
  selectedIndex: number
  /** The row that gets the focus when the list comes back to the screen, or -1. */
  initialFocusIndex: number
  onMove?: (item: ReconciliationItem) => void
  onOpen: (item: ReconciliationItem) => void
}) {
  const bodyRef = useRef<HTMLTableSectionElement>(null)
  const firstFocus = useRef(initialFocusIndex)

  useEffect(() => {
    bodyRef.current!.rows[firstFocus.current]?.focus()
  }, [])

  function onKeyDown(event: KeyboardEvent, index: number) {
    if (event.key === "Enter") {
      onOpen(items[index])
      return
    }
    if (event.key !== "ArrowDown" && event.key !== "ArrowUp") {
      return
    }

    event.preventDefault()
    const target = event.key === "ArrowDown" ? index + 1 : index - 1
    if (items[target]) {
      bodyRef.current!.rows[target].focus()
      onMove?.(items[target])
    }
  }

  const tabStop = Math.max(selectedIndex, initialFocusIndex, 0)

  return (
    <Table role="grid" aria-label="Itens da conciliação">
      <Header />
      <TableBody ref={bodyRef}>
        {items.map((item, index) => (
          <TableRow
            key={`${item.externalReference}/${item.position}`}
            aria-selected={index === selectedIndex}
            tabIndex={index === tabStop ? 0 : -1}
            className="cursor-pointer -outline-offset-2 hover:bg-muted aria-selected:bg-accent"
            onClick={() => onOpen(item)}
            onKeyDown={(event) => onKeyDown(event, index)}
          >
            <TableCell>
              <StatusBadge status={item.status} />
            </TableCell>
            <TableCell className="py-1 font-mono text-[13px] break-all whitespace-normal">
              {item.externalReference}
            </TableCell>
            <TableCell className={`${wideOnly} ${amount}`}>
              {formatAmount(item.ledgerAmount)}
            </TableCell>
            <TableCell className={`${wideOnly} ${amount}`}>
              {formatAmount(item.statementAmount)}
            </TableCell>
            <TableCell className={amount}>
              {formatBRL(item.difference, { signed: true })}
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  )
}

export function ReconciliationTableSkeleton() {
  return (
    <div aria-hidden="true">
      <Table>
        <Header />
        <TableBody>
          {Array.from({ length: 8 }, (_, index) => (
            <TableRow key={index}>
              <TableCell>
                <Skeleton className="h-4 w-24" />
              </TableCell>
              <TableCell>
                <Skeleton className="h-4 w-28" />
              </TableCell>
              <TableCell className={wideOnly}>
                <Skeleton className="ml-auto h-4 w-20" />
              </TableCell>
              <TableCell className={wideOnly}>
                <Skeleton className="ml-auto h-4 w-20" />
              </TableCell>
              <TableCell>
                <Skeleton className="ml-auto h-4 w-20" />
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  )
}
