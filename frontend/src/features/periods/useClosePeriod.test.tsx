import { onlineManager } from "@tanstack/react-query"
import { act, renderHook, waitFor } from "@testing-library/react"
import { afterEach, expect, test } from "vitest"
import { ApiProvider } from "@/api/ApiProvider"
import { fakeApi, problem } from "@/test/fakeApi"
import { useClosePeriod } from "./useClosePeriod"

const closed = () => Response.json({ period: "2026-01", isClosed: true })
const networkError = () => Promise.reject(new TypeError("Failed to fetch"))

afterEach(() => onlineManager.setOnline(true))

/** Answers each request with the next function of the list, and keeps the keys they brought. */
function setUp(...answers: (() => Response | Promise<Response>)[]) {
  const keys: (string | null)[] = []
  const { clients } = fakeApi({
    "/periods/2026-01/close": (_, request) => {
      keys.push(request.headers.get("Idempotency-Key"))
      return answers[keys.length - 1]()
    },
  })
  const { result } = renderHook(() => useClosePeriod("2026-01"), {
    wrapper: ({ children }) => (
      <ApiProvider clients={clients}>{children}</ApiProvider>
    ),
  })
  const send = async () => {
    act(() => result.current.close())
    await waitFor(() => expect(result.current.isPending).toBe(false))
  }
  return { result, keys, send }
}

test("retryAfterNetworkError_ReusesKey", async () => {
  const { result, keys, send } = setUp(networkError, networkError, closed)

  await send()
  expect(result.current.error).toBeInstanceOf(TypeError)
  await send()
  await send()

  expect(result.current.error).toBeNull()
  expect(keys[0]).toMatch(/^[0-9a-f-]{36}$/)
  expect(keys).toEqual([keys[0], keys[0], keys[0]])
})

test.each([
  ["a success", closed],
  ["a refusal", () => problem(409, "concurrency.conflict")],
  ["a failure of the server", () => problem(500, "other")],
])("newAttemptAfterResponse_UsesNewKey: %s", async (_, answer) => {
  const { keys, send } = setUp(answer, closed)

  await send()
  await send()

  expect(keys).toHaveLength(2)
  expect(keys[1]).not.toBe(keys[0])
})

test("two clicks before the screen is drawn again send one request", async () => {
  const { result, keys } = setUp(closed, closed)

  act(() => {
    result.current.close()
    result.current.close()
  })
  await waitFor(() => expect(keys).toHaveLength(1))
  await waitFor(() => expect(result.current.isPending).toBe(false))

  expect(keys).toHaveLength(1)
})

// The default is to wait for the network and send by itself later, when the user may no longer want it.
test("without network, it fails at once instead of waiting to send", async () => {
  onlineManager.setOnline(false)
  const { result, send } = setUp(networkError)

  await send()

  expect(result.current.error).toBeInstanceOf(TypeError)
})
