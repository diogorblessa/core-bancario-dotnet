import { randomUUID } from "node:crypto"

/** The system under test, by the addresses its own frontend uses. */
export type Api = {
  ledger(path: string, body?: object): Promise<Response>
  reconciliation(path: string, form?: FormData): Promise<Response>
}

/** Signs in as core-banking-operations, the client that writes: people have no screen for deposits and statements. */
export async function connect(baseURL: string): Promise<Api> {
  const config = await (await fetch(`${baseURL}/config.json`)).json()
  const answer = await fetch(
    `${config.authority}/protocol/openid-connect/token`,
    {
      method: "POST",
      body: new URLSearchParams({
        grant_type: "client_credentials",
        client_id: "core-banking-operations",
        client_secret:
          process.env.CORE_BANKING_OPERATIONS_CLIENT_SECRET ??
          "operations-dev-secret-2026",
      }),
    }
  )
  const { access_token: token } = await (await ok(answer)).json()
  const headers = { Authorization: `Bearer ${token}` }

  return {
    ledger: async (path, body) =>
      ok(
        await fetch(
          config.ledgerApiUrl + path,
          body
            ? {
                method: "POST",
                headers: {
                  ...headers,
                  "Content-Type": "application/json",
                  "Idempotency-Key": randomUUID(),
                },
                body: JSON.stringify(body),
              }
            : { headers }
        )
      ),
    reconciliation: async (path, form) =>
      ok(
        await fetch(config.reconciliationApiUrl + path, {
          method: form ? "POST" : "GET",
          headers,
          body: form,
        })
      ),
  }
}

async function ok(response: Response) {
  if (!response.ok) {
    throw new Error(
      `${response.url}: HTTP ${response.status} ${await response.text()}`
    )
  }
  return response
}
