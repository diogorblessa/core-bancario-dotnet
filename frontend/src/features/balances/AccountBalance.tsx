import { DateNavigator } from "@/components/DateNavigator"
import { ErrorState } from "@/components/ErrorState"
import { Skeleton } from "@/components/ui/skeleton"
import { formatBRL, formatDate } from "@/lib/format"
import { useBalance } from "./useAccount"

export function AccountBalance({
  accountId,
  date,
  today,
  onDateChange,
}: {
  accountId: string
  date: string
  today: string
  onDateChange: (date: string) => void
}) {
  const { data, error: lastError, refetch } = useBalance(accountId, date)
  // A failure to refresh does not hide the balance already on the screen.
  const error = data ? null : lastError

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
        <DateNavigator date={date} max={today} onChange={onDateChange} />
        {!error && (
          <p
            role="status"
            className="flex flex-wrap items-center gap-x-2 text-muted-foreground"
          >
            {data ? (
              <>
                <span>Saldo em {formatDate(date)}</span>
                <span className="text-base font-semibold text-foreground tabular-nums">
                  {formatBRL(data.balance)}
                </span>
              </>
            ) : (
              <Skeleton className="h-5 w-56" />
            )}
          </p>
        )}
      </div>
      {error && (
        <ErrorState
          error={error}
          messages={{
            "balance.as_of_in_future": "A data do saldo não pode ser futura.",
          }}
          onRetry={() => void refetch()}
        />
      )}
    </div>
  )
}
