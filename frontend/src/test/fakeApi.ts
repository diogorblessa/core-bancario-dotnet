import { vi } from "vitest"
import { createApiClients } from "@/api/clients"

type Answer = (
  search: URLSearchParams,
  request: Request
) => Response | Promise<Response>

/** The real clients, with `fetch` answered by path. Records the addresses that were called. */
export function fakeApi(answers: Record<string, Answer>) {
  const calls: URL[] = []
  vi.stubGlobal("fetch", async (request: Request) => {
    const url = new URL(request.url)
    calls.push(url)
    const answer = answers[url.pathname]
    return answer
      ? answer(url.searchParams, request)
      : problem(404, "not_faked")
  })

  const clients = createApiClients(
    {
      authority: "http://keycloak",
      clientId: "core-banking-web",
      ledgerApiUrl: "http://ledger",
      reconciliationApiUrl: "http://reconciliation",
    },
    {
      getAccessToken: async () => "token",
      renewAccessToken: async () => "token",
      signInAgain: async () => {},
    }
  )
  return { clients, calls }
}

export const problem = (status: number, code: string) =>
  new Response(JSON.stringify({ code, traceId: "00-abc-01" }), {
    status,
    headers: { "Content-Type": "application/problem+json" },
  })
