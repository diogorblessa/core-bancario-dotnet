import { useEffect, useRef, useState } from "react"
import type { components } from "@/api/generated/core-banking-api"
import { Page } from "@/app/Page"
import { useAuth } from "@/auth/AuthProvider"
import { hasRole } from "@/auth/roles"
import { ErrorState } from "@/components/ErrorState"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Skeleton } from "@/components/ui/skeleton"
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table"
import { ClosePeriodDialog } from "./ClosePeriodDialog"
import { usePeriods } from "./usePeriods"

type Calendar = components["schemas"]["AccountingCalendarView"]

export function PeriodsPage() {
  const { user } = useAuth()
  const { data: calendar, error, refetch } = usePeriods()
  const [closing, setClosing] = useState<string | null>(null)
  const [closed, setClosed] = useState<string | null>(null)
  const messageRef = useRef<HTMLParagraphElement>(null)

  // The button that opened the dialog left with the period, so the focus goes on to the result.
  useEffect(() => {
    if (closed) {
      messageRef.current!.focus()
    }
  }, [closed])

  return (
    <Page title="Períodos">
      {closed && (
        <p ref={messageRef} role="status" tabIndex={-1} className="w-fit">
          Período {closed} fechado.
        </p>
      )}
      {calendar ? (
        <PeriodsTable
          calendar={calendar}
          canClose={hasRole(user, "supervisor")}
          onClose={setClosing}
        />
      ) : error ? (
        <ErrorState error={error} onRetry={() => void refetch()} />
      ) : (
        <PeriodsSkeleton />
      )}
      {calendar && closing && (
        <ClosePeriodDialog
          period={closing}
          nextToClose={calendar.nextToClose}
          onCancel={() => setClosing(null)}
          onClosed={() => {
            setClosing(null)
            setClosed(closing)
          }}
        />
      )}
    </Page>
  )
}

function PeriodsTable({
  calendar: { periods, nextToClose, nextToCloseHasEnded },
  canClose,
  onClose,
}: {
  calendar: Calendar
  canClose: boolean
  onClose: (period: string) => void
}) {
  return (
    <Table aria-label="Períodos">
      <TableHeader>
        <TableRow>
          <TableHead className="w-28">Período</TableHead>
          {/* Fixed, so the button stays near the period on a wide screen. */}
          <TableHead className={canClose ? "sm:w-56" : undefined}>
            Situação
          </TableHead>
          {canClose && (
            <TableHead>
              <span className="sr-only">Ação</span>
            </TableHead>
          )}
        </TableRow>
      </TableHeader>
      <TableBody>
        {periods.map(({ period, isClosed }) => (
          <TableRow key={period}>
            <TableCell className="tabular-nums">{period}</TableCell>
            <TableCell>
              <div className="flex flex-wrap items-center gap-x-2 gap-y-1 py-1">
                {isClosed ? "Fechado" : "Aberto"}
                {period === nextToClose && (
                  <Badge variant="neutral">Próximo a fechar</Badge>
                )}
              </div>
            </TableCell>
            {canClose && (
              <TableCell>
                {period === nextToClose && (
                  <CloseButton
                    period={period}
                    hasEnded={nextToCloseHasEnded}
                    onClick={() => onClose(period)}
                  />
                )}
              </TableCell>
            )}
          </TableRow>
        ))}
      </TableBody>
    </Table>
  )
}

function CloseButton({
  period,
  hasEnded,
  onClick,
}: {
  period: string
  hasEnded: boolean
  onClick: () => void
}) {
  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-1 py-1">
      <Button
        disabled={!hasEnded}
        focusableWhenDisabled
        aria-describedby={hasEnded ? undefined : "motivo"}
        onClick={onClick}
      >
        Fechar {period}
      </Button>
      {!hasEnded && (
        <span id="motivo" className="whitespace-normal text-muted-foreground">
          O período ainda não terminou.
        </span>
      )}
    </div>
  )
}

function PeriodsSkeleton() {
  return (
    <div aria-hidden="true">
      <Table>
        <TableHeader>
          <TableRow>
            <TableHead className="w-28">Período</TableHead>
            <TableHead>Situação</TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>
          {Array.from({ length: 8 }, (_, index) => (
            <TableRow key={index}>
              <TableCell>
                <Skeleton className="h-4 w-14" />
              </TableCell>
              <TableCell>
                <Skeleton className="h-4 w-16" />
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  )
}
