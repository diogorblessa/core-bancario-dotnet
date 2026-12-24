import { ApiError, isRefusal } from "@/api/apiError"
import { Button } from "@/components/ui/button"
import {
  Empty,
  EmptyContent,
  EmptyDescription,
  EmptyHeader,
  EmptyTitle,
} from "@/components/ui/empty"

/**
 * The error state of every screen. `messages` maps the codes the screen expects; the others get the generic text.
 * `onRetry` loads the data again, and is offered only when that can help.
 */
export function ErrorState({
  error,
  messages = {},
  onRetry,
}: {
  error: unknown
  messages?: Partial<Record<string, string>>
  onRetry?: () => void
}) {
  const { code, traceId } =
    error instanceof ApiError ? error : { code: null, traceId: null }

  return (
    <Empty role="alert">
      <EmptyHeader>
        <EmptyTitle>
          {(code && messages[code]) ?? "Não foi possível carregar os dados."}
        </EmptyTitle>
        {traceId && (
          <EmptyDescription>
            Código de rastreio:{" "}
            <span className="font-mono text-[13px] break-all text-foreground">
              {traceId}
            </span>
          </EmptyDescription>
        )}
      </EmptyHeader>
      {onRetry && !isRefusal(error) && (
        <EmptyContent>
          <Button onClick={onRetry}>Tentar de novo</Button>
        </EmptyContent>
      )}
    </Empty>
  )
}
