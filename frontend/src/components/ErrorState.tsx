import { ApiError } from "@/api/apiError"
import {
  Empty,
  EmptyDescription,
  EmptyHeader,
  EmptyTitle,
} from "@/components/ui/empty"

/** The error state of every screen. `messages` maps the codes the screen expects; the others get the generic text. */
export function ErrorState({
  error,
  messages = {},
}: {
  error: unknown
  messages?: Partial<Record<string, string>>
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
    </Empty>
  )
}
