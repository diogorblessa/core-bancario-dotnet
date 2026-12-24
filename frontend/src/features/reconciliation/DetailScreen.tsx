import { ChevronLeftIcon, ChevronRightIcon } from "lucide-react"
import { useEffect, useRef } from "react"
import { Button } from "@/components/ui/button"
import { DivergenceDetail } from "./DivergenceDetail"
import { formatCount } from "./statusLabels"
import type { ReconciliationItem } from "./useReconciliation"

/** Below 640 px the detail takes the place of the list, with the item's own address. */
export function DetailScreen({
  items,
  index,
  total,
  onMove,
  onBack,
}: {
  items: ReconciliationItem[]
  index: number
  total: number
  onMove: (item: ReconciliationItem) => void
  onBack: () => void
}) {
  const headingRef = useRef<HTMLHeadingElement>(null)

  // The list that had the focus is gone. It stays on the buttons when they change the item.
  useEffect(() => headingRef.current!.focus(), [])

  const step = (offset: number) => {
    const target = items[index + offset]
    return {
      // Stays focusable at the ends, or the focus would be lost on the last press.
      disabled: !target,
      focusableWhenDisabled: true,
      className: "aria-disabled:opacity-50",
      onClick: () => target && onMove(target),
    }
  }

  return (
    <div className="flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <Button variant="link" className="px-0" onClick={onBack}>
          <ChevronLeftIcon />
          Voltar à lista
        </Button>
        <span role="status" className="text-muted-foreground tabular-nums">
          {index + 1} de {formatCount(total)}
        </span>
      </div>

      <DivergenceDetail
        key={`${items[index].externalReference}/${items[index].position}`}
        item={items[index]}
        headingRef={headingRef}
      />

      <div className="flex justify-between">
        <Button variant="outline" {...step(-1)}>
          <ChevronLeftIcon />
          Anterior
        </Button>
        <Button variant="outline" {...step(1)}>
          Próxima
          <ChevronRightIcon />
        </Button>
      </div>
    </div>
  )
}
