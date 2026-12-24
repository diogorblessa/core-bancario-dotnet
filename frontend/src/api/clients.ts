import createClient, { type Middleware } from "openapi-fetch"
import type { Session } from "@/auth/session"
import type { RuntimeConfig } from "@/config/runtimeConfig"
import { ApiError } from "./apiError"
import type { paths as LedgerPaths } from "./generated/core-banking-api"
import type { paths as ReconciliationPaths } from "./generated/reconciliation-service"

const throwApiError: Middleware = {
  async onResponse({ response }) {
    if (!response.ok) {
      throw await ApiError.from(response)
    }
  },
}

function send(request: Request, accessToken: string) {
  request.headers.set("Authorization", `Bearer ${accessToken}`)
  return fetch(request)
}

/** The two APIs, typed by their OpenAPI documents. A call that fails rejects with ApiError. */
export function createApiClients(config: RuntimeConfig, session: Session) {
  // A 401 means the API did not process the call, so repeating it is safe, writes included.
  async function authorizedFetch(request: Request) {
    const retry = request.clone()
    const response = await send(request, await session.getAccessToken())
    if (response.status !== 401) {
      return response
    }

    const secondResponse = await send(retry, await session.renewAccessToken())
    if (secondResponse.status === 401) {
      await session.signInAgain()
    }
    return secondResponse
  }

  const ledgerApi = createClient<LedgerPaths>({
    baseUrl: config.ledgerApiUrl,
    fetch: authorizedFetch,
  })
  const reconciliationApi = createClient<ReconciliationPaths>({
    baseUrl: config.reconciliationApiUrl,
    fetch: authorizedFetch,
  })
  ledgerApi.use(throwApiError)
  reconciliationApi.use(throwApiError)

  return { ledgerApi, reconciliationApi }
}
