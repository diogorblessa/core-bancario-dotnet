import { QueryClient, QueryClientProvider } from "@tanstack/react-query"
import { createContext, useContext, useState, type ReactNode } from "react"
import { isRefusal } from "./apiError"
import type { createApiClients } from "./clients"

type ApiClients = ReturnType<typeof createApiClients>

const ApiContext = createContext<ApiClients | null>(null)

const shouldRetry = (failureCount: number, error: Error) =>
  !isRefusal(error) && failureCount < 2

export function ApiProvider({
  clients,
  children,
}: {
  clients: ApiClients
  children: ReactNode
}) {
  const [queryClient] = useState(
    () =>
      new QueryClient({ defaultOptions: { queries: { retry: shouldRetry } } })
  )

  return (
    <ApiContext value={clients}>
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    </ApiContext>
  )
}

export function useApi(): ApiClients {
  const clients = useContext(ApiContext)
  if (!clients) {
    throw new Error("useApi precisa de um ApiProvider acima.")
  }
  return clients
}
