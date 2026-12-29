import { useQuery } from "@tanstack/react-query"
import { useApi } from "@/api/ApiProvider"

export function useReports() {
  const { ledgerApi } = useApi()

  return useQuery({
    queryKey: ["reports"],
    queryFn: async ({ signal }) => {
      const { data } = await ledgerApi.GET("/reports", { signal })
      return data!
    },
  })
}
