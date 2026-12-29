import { useMutation, useQueryClient } from "@tanstack/react-query"
import { useRef } from "react"
import { ApiError } from "@/api/apiError"
import { useApi } from "@/api/ApiProvider"
import { periodsKey } from "./usePeriods"

/**
 * Closes a period. Without an answer there is no way to know whether the API closed it, so trying again sends the same
 * idempotency key, and the API repeats the first answer instead of closing twice. Any answer ends the attempt.
 */
export function useClosePeriod(period: string) {
  const { ledgerApi } = useApi()
  const queryClient = useQueryClient()
  const key = useRef<string | null>(null)
  const isSending = useRef(false)

  const { mutate, isPending, error } = useMutation({
    // The default holds the request while the browser is offline and sends it later, by itself.
    networkMode: "always",
    mutationFn: async () => {
      key.current ??= crypto.randomUUID()
      await ledgerApi.POST("/periods/{period}/close", {
        params: {
          path: { period },
          header: { "Idempotency-Key": key.current },
        },
      })
    },
    onSettled: async (_, error) => {
      if (!error || error instanceof ApiError) {
        key.current = null
      }
      isSending.current = false

      // Also after a failure: the period may be closed already.
      const reload = Promise.all([
        queryClient.invalidateQueries({ queryKey: periodsKey }),
        queryClient.invalidateQueries({ queryKey: ["period", period] }),
      ])
      if (!error) {
        // Still pending until the list shows the period closed.
        await reload
      }
    },
  })

  return {
    /** The second click of a double click comes before the button is drawn as disabled. */
    close: (onClosed?: () => void) => {
      if (!isSending.current) {
        isSending.current = true
        mutate(undefined, { onSuccess: onClosed })
      }
    },
    isPending,
    error,
  }
}
