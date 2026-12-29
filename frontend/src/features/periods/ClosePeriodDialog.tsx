import { ApiError, isRefusal } from "@/api/apiError"
import {
  AlertDialog,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog"
import { Button } from "@/components/ui/button"
import { formatMonth } from "@/lib/format"
import { closePeriodMessage } from "./closePeriodMessages"
import { useClosePeriod } from "./useClosePeriod"

/** Rendered only while it is open, so each opening is a new attempt, with a new idempotency key. */
export function ClosePeriodDialog({
  period,
  nextToClose,
  onCancel,
  onClosed,
}: {
  period: string
  nextToClose: string
  onCancel: () => void
  onClosed: () => void
}) {
  const { close, isPending, error } = useClosePeriod(period)
  // Of the refusals, only a conflict may have another answer the next time.
  const isFinal =
    isRefusal(error) && !(error instanceof ApiError && error.status === 409)

  return (
    <AlertDialog
      open
      onOpenChange={(open) => {
        // The request cannot be taken back, so leaving waits for the answer.
        if (!open && !isPending) {
          onCancel()
        }
      }}
    >
      <AlertDialogContent>
        <AlertDialogTitle>Fechar o período {period}?</AlertDialogTitle>
        <AlertDialogDescription>
          Depois de fechado, nenhum lançamento pode ter data em{" "}
          {formatMonth(period)}, e o relatório regulatório do mês pode ser
          gerado. O fechamento não tem volta.
        </AlertDialogDescription>
        {error && !isPending && (
          <div role="alert" className="flex flex-col gap-1">
            <p className="text-destructive">
              {closePeriodMessage(error, nextToClose)}
            </p>
            {error instanceof ApiError && error.traceId && (
              <p className="text-muted-foreground">
                Código de rastreio:{" "}
                <span className="font-mono text-[13px] break-all text-foreground">
                  {error.traceId}
                </span>
              </p>
            )}
          </div>
        )}
        <AlertDialogFooter>
          <Button
            variant="outline"
            disabled={isPending}
            focusableWhenDisabled
            onClick={onCancel}
          >
            Cancelar
          </Button>
          <Button
            disabled={isPending || isFinal}
            focusableWhenDisabled
            onClick={() => close(onClosed)}
          >
            Fechar período
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
