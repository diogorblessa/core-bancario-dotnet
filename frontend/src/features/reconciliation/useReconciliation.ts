import { useInfiniteQuery, useQuery } from "@tanstack/react-query"
import { useEffect } from "react"
import { useApi } from "@/api/ApiProvider"
import type { components } from "@/api/generated/reconciliation-service"
import { tabStatuses, type Tab } from "./statusLabels"

export type ReconciliationItem = components["schemas"]["ReconciliationItemView"]

/** The most the API gives per page. */
const pageSize = 200

/** How many rows before the last one loaded the next page is asked for: enough to hold ↓ without stopping. */
const loadAhead = 20

/**
 * The items of a tab, with the one the address points at. Pages load as they are needed: while that item has not
 * appeared, and when it gets near the last one loaded, so ↓ has a next row until the end of the list.
 */
export function useReconciliation({
  date,
  tab,
  ref,
  pos,
  enabled = true,
}: {
  date: string
  tab: Tab
  ref: string | null
  pos: number | null
  enabled?: boolean
}) {
  const { reconciliationApi } = useApi()
  const query = useInfiniteQuery({
    queryKey: ["reconciliation", date, tab],
    queryFn: async ({ pageParam, signal }) => {
      const { data } = await reconciliationApi.GET("/reconciliations", {
        params: {
          query: { date, status: tabStatuses(tab), page: pageParam, pageSize },
        },
        signal,
      })
      return data!
    },
    initialPageParam: 1,
    getNextPageParam: ({ page, totalItems }) =>
      page * pageSize < totalItems ? page + 1 : undefined,
    // Another tab of the same date keeps the header and the counts on the screen while its items load.
    placeholderData: (previous, previousQuery) =>
      previousQuery?.queryKey[1] === date ? previous : undefined,
    enabled,
  })

  const items = query.isPlaceholderData
    ? undefined
    : query.data?.pages.flatMap((page) => page.items)
  const index =
    items?.findIndex(
      (item) =>
        item.externalReference === ref &&
        (pos === null || item.position === pos)
    ) ?? -1

  const { hasNextPage, isFetching, isFetchNextPageError, fetchNextPage } = query
  const needsNextPage =
    enabled &&
    items !== undefined &&
    ref !== null &&
    (index === -1 || index >= items.length - loadAhead) &&
    hasNextPage &&
    !isFetchNextPageError

  useEffect(() => {
    if (needsNextPage && !isFetching) {
      void fetchNextPage()
    }
  }, [needsNextPage, isFetching, fetchNextPage])

  return {
    /** The last page is the most recent answer. */
    view: query.data?.pages.at(-1),
    items,
    index,
    /** Every page was read, and the item is not there. */
    isMissing:
      ref !== null && items !== undefined && index === -1 && !hasNextPage,
    error: query.data ? null : query.error,
    refetch: query.refetch,
    hasNextPage,
    isFetchingNextPage: query.isFetchingNextPage,
    /** The last try to load one more page failed. The items already loaded stay. */
    hasNextPageFailed: isFetchNextPageError && !query.isFetchingNextPage,
    fetchNextPage,
  }
}

export function usePeriod(date: string) {
  const { ledgerApi } = useApi()
  const period = date.slice(0, 7)

  return useQuery({
    queryKey: ["period", period],
    queryFn: async ({ signal }) => {
      const { data } = await ledgerApi.GET("/periods/{period}", {
        params: { path: { period } },
        signal,
      })
      return data!
    },
  })
}
