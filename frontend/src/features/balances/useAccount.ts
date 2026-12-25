import { useQuery } from "@tanstack/react-query"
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

/** One page of the statement up to the date, with the number of the last page. */
export function useStatement(accountId: string, asOf: string, page: number) {
  const { ledgerApi } = useApi()
  const query = useQuery({
    queryKey: ["statement", accountId, asOf, page],
    queryFn: async ({ signal }) => {
      const { data } = await ledgerApi.GET("/accounts/{id}/entries", {
        params: {
          path: { id: accountId },
          query: { asOf, page, pageSize },
        },
        signal,
      })
      return data!
    },
    // Another page of the same statement keeps the total, and so the buttons, on the screen while it loads.
    placeholderData: (previous, previousQuery) =>
      previousQuery?.queryKey[1] === accountId &&
      previousQuery.queryKey[2] === asOf
        ? previous
        : undefined,
  })
  const { data, isPlaceholderData } = query

  return {
    lines: isPlaceholderData ? undefined : data?.items,
    totalItems: data?.totalItems,
    lastPage: data && Math.max(1, Math.ceil(data.totalItems / pageSize)),
    error: data ? null : query.error,
    refetch: query.refetch,
  }
}
