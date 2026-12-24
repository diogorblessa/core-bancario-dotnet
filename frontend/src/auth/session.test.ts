import { ErrorResponse } from "oidc-client-ts"
import { beforeEach, expect, test } from "vitest"
import { FakeUserManager, makeUser } from "@/test/fakeUserManager"
import { createSession, startSession } from "./session"

const minute = 60_000

/** A session opened long ago: past the interval that stops a login loop. */
function oldSession(manager: FakeUserManager) {
  let now = 0
  const session = createSession(manager.asUserManager(), () => now)
  now = 10 * minute
  return session
}

beforeEach(() => {
  window.history.replaceState(null, "", "/periodos?mes=2026-11#topo")
})

test("without a session, goes to the login and remembers the address", async () => {
  const manager = new FakeUserManager(null)

  expect(await startSession(manager.asUserManager())).toBeNull()
  expect(manager.signinRedirects).toEqual([
    { state: { returnTo: "http://localhost:3000/periodos?mes=2026-11#topo" } },
  ])
})

test("back from the login, returns the user and restores the address", async () => {
  window.history.replaceState(null, "", "/entrar?code=abc&state=xyz")
  const manager = new FakeUserManager(null)
  const user = makeUser(["analyst"], "token", {
    returnTo: "http://localhost:3000/periodos?mes=2026-11#topo",
  })
  manager.callback = async () => user

  expect(await startSession(manager.asUserManager())).toBe(user)
  expect(window.location.href).toBe(
    "http://localhost:3000/periodos?mes=2026-11#topo"
  )
  expect(manager.signinRedirects).toEqual([])
})

test("simultaneous renewals ask for one token", async () => {
  const manager = new FakeUserManager()
  const session = oldSession(manager)

  const tokens = await Promise.all([
    session.renewAccessToken(),
    session.renewAccessToken(),
  ])

  expect(tokens).toEqual(["new", "new"])
  expect(manager.renewals).toBe(1)
})

test("a renewal refused by Keycloak goes back to the login, keeping the address", async () => {
  const manager = new FakeUserManager()
  manager.renew = async () => {
    throw new ErrorResponse({ error: "invalid_grant" })
  }

  await expect(oldSession(manager).renewAccessToken()).rejects.toThrow()
  expect(manager.signinRedirects).toEqual([
    { state: { returnTo: "http://localhost:3000/periodos?mes=2026-11#topo" } },
  ])
})

test("a renewal that did not reach Keycloak stays on the screen", async () => {
  const manager = new FakeUserManager()
  manager.renew = async () => {
    throw new TypeError("Failed to fetch")
  }

  await expect(oldSession(manager).renewAccessToken()).rejects.toThrow(
    "Failed to fetch"
  )
  expect(manager.signinRedirects).toEqual([])
})

test("right after a login, does not go back to it: it would loop", async () => {
  const manager = new FakeUserManager()

  await createSession(manager.asUserManager()).signInAgain()

  expect(manager.signinRedirects).toEqual([])
})
