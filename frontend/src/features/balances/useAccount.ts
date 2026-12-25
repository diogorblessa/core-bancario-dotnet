import { queryOptions, useQuery } from "@tanstack/react-query"
import { useApi } from "@/api/ApiProvider"
import type { components } from "@/api/generated/core-banking-api"

export type AccountStatementLine = components["schemas"]["AccountStatementLine"]

const pageSize = 50

export function useBalance(accountId: string, asOf: string) {
  const { ledgerApi } = useApi()

  return useQuery({
    queryKey: ["balance", accountId, asOf],
    queryFn: async ({ signal }) => {
      const { data } = await ledgerApi.GET("/accounts/{id}/balance", {
        params: { path: { id: accountId }, query: { asOf } },
        signal,
      })
      return data!
    },
  })
}

/**
 * One page of the statement. The API does not say how many there are, so after a full page the next one is read too:
 * it tells whether there is more, and is ready when asked for.
 */
export function useStatement(accountId: string, page: number) {
  const { ledgerApi } = useApi()
  const pageOptions = (number: number) =>
    queryOptions({
      queryKey: ["statement", accountId, number],
      queryFn: async ({ signal }) => {
        const { data } = await ledgerApi.GET("/accounts/{id}/entries", {
          params: {
            path: { id: accountId },
            query: { page: number, pageSize },
          },
          signal,
        })
        return data!
      },
    })

  const current = useQuery(pageOptions(page))
  const isFull = current.data?.length === pageSize
  const next = useQuery({ ...pageOptions(page + 1), enabled: isFull })

  return {
    lines: current.data,
    error: current.data ? null : current.error,
    refetch: current.refetch,
    // If the next page fails, going there shows the error and the way to try again.
    hasNextPage: isFull && (next.isError || Boolean(next.data?.length)),
  }
}
