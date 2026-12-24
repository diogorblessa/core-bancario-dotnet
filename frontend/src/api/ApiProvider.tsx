import { QueryClient, QueryClientProvider } from "@tanstack/react-query"
import { createContext, useContext, useState, type ReactNode } from "react"
import { ApiError } from "./apiError"
import type { createApiClients } from "./clients"

type ApiClients = ReturnType<typeof createApiClients>

const ApiContext = createContext<ApiClients | null>(null)

/** A refusal (4xx) would be the same the next time. Only a failure of the server or of the network is tried again. */
function shouldRetry(failureCount: number, error: Error) {
  const isRefusal = error instanceof ApiError && error.status < 500
  return !isRefusal && failureCount < 2
}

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
