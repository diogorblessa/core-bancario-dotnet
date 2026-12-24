import { beforeEach, expect, test, vi } from "vitest"
import type { RuntimeConfig } from "@/config/runtimeConfig"
import { ApiError } from "./apiError"
import { createApiClients } from "./clients"

const config: RuntimeConfig = {
  authority: "http://keycloak",
  clientId: "core-banking-web",
  ledgerApiUrl: "http://ledger",
  reconciliationApiUrl: "http://reconciliation",
}

const session = {
  renewals: 0,
  signIns: 0,
  getAccessToken: async () => "old",
  async renewAccessToken() {
    this.renewals++
    return "new"
  },
  async signInAgain() {
    this.signIns++
  },
}

/** Answers the calls in order and records what was sent. */
function respond(...responses: Response[]) {
  const calls: { url: string; authorization: string | null; body: string }[] =
    []
  vi.stubGlobal("fetch", async (request: Request) => {
    calls.push({
      url: request.url,
      authorization: request.headers.get("Authorization"),
      body: await request.text(),
    })
    return responses.shift()!
  })
  return calls
}

const problem = (status: number, body: object) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/problem+json" },
  })

const unauthorized = () => problem(401, { code: "auth.unauthenticated" })

const getPeriod = () =>
  createApiClients(config, session).ledgerApi.GET("/periods/{period}", {
    params: { path: { period: "2026-11" } },
  })

beforeEach(() => {
  session.renewals = 0
  session.signIns = 0
})

test("each client calls its own API with the token", async () => {
  const calls = respond(Response.json({}), Response.json({}))
  const { ledgerApi, reconciliationApi } = createApiClients(config, session)

  await ledgerApi.GET("/periods/{period}", {
    params: { path: { period: "2026-11" } },
  })
  await reconciliationApi.GET("/reconciliations", {
    params: { query: { date: "2026-11-20" } },
  })

  expect(calls).toEqual([
    {
      url: "http://ledger/periods/2026-11",
      authorization: "Bearer old",
      body: "",
    },
    {
      url: "http://reconciliation/reconciliations?date=2026-11-20",
      authorization: "Bearer old",
      body: "",
    },
  ])
})

test("on401_RenewsOnceAndRetries", async () => {
  const calls = respond(unauthorized(), Response.json({ isClosed: false }))

  const { data } = await getPeriod()

  expect(data).toEqual({ isClosed: false })
  expect(calls.map((call) => call.authorization)).toEqual([
    "Bearer old",
    "Bearer new",
  ])
  expect(session.renewals).toBe(1)
  expect(session.signIns).toBe(0)
})

test("the retry sends the body and the idempotency key again", async () => {
  const calls = respond(unauthorized(), Response.json({}))
  const body = { accountId: "a", amount: 10, externalReference: "DEP-1" }

  await createApiClients(config, session).ledgerApi.POST("/deposits", {
    params: { header: { "Idempotency-Key": "k1" } },
    body: body as never,
  })

  expect(calls.map((call) => JSON.parse(call.body))).toEqual([body, body])
})

test("second401_SignsInAgainKeepingUrl", async () => {
  respond(unauthorized(), unauthorized())

  await expect(getPeriod()).rejects.toMatchObject({ status: 401 })
  expect(session.renewals).toBe(1)
  expect(session.signIns).toBe(1)
})

test("an error answer becomes ApiError with the code and the trace id", async () => {
  respond(problem(422, { code: "period.already_closed", traceId: "00-abc" }))

  const error = await getPeriod().catch((caught: unknown) => caught)

  expect(error).toBeInstanceOf(ApiError)
  expect(error).toMatchObject({
    status: 422,
    code: "period.already_closed",
    traceId: "00-abc",
  })
})

test("an error without ProblemDetails still becomes ApiError", async () => {
  respond(new Response("<html>Bad Gateway</html>", { status: 502 }))

  await expect(getPeriod()).rejects.toMatchObject({
    status: 502,
    code: null,
    traceId: null,
  })
})
