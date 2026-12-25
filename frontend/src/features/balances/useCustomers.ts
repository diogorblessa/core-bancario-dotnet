import { keepPreviousData, useQuery } from "@tanstack/react-query"
import { useApi } from "@/api/ApiProvider"
import type { components } from "@/api/generated/core-banking-api"

export type Customer = components["schemas"]["CustomerListItem"]

const pageSize = 20

/** The first customers with this part of the name. The previous answer stays while the next one loads. */
export function useCustomers(search: string) {
  const { ledgerApi } = useApi()

  return useQuery({
    queryKey: ["customers", search],
    queryFn: async ({ signal }) => {
      const { data } = await ledgerApi.GET("/customers", {
        params: { query: { search, page: 1, pageSize } },
        signal,
      })
      return data!
    },
    placeholderData: keepPreviousData,
  })
}

export function useCustomer(id: string) {
  const { ledgerApi } = useApi()

  return useQuery({
    queryKey: ["customer", id],
    queryFn: async ({ signal }) => {
      const { data } = await ledgerApi.GET("/customers/{id}", {
        params: { path: { id } },
        signal,
      })
      return data!
    },
  })
}
