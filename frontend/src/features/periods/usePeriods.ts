import { useQuery } from "@tanstack/react-query"
import { useApi } from "@/api/ApiProvider"

export const periodsKey = ["periods"]

export function usePeriods() {
  const { ledgerApi } = useApi()

  return useQuery({
    queryKey: periodsKey,
    queryFn: async ({ signal }) => {
      const { data } = await ledgerApi.GET("/periods", { signal })
      return data!
    },
  })
}
