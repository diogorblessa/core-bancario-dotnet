import { ErrorResponse, type User, type UserManager } from "oidc-client-ts"
import { callbackPath } from "./userManager"

export type Session = {
  getAccessToken(): Promise<string>
  renewAccessToken(): Promise<string>
  signInAgain(): Promise<void>
}

type LoginState = { returnTo: string }

/** A login asked for sooner than this after the previous one would not fix anything, only loop. */
const minimumSessionMs = 60_000

function redirectToLogin(userManager: UserManager): Promise<void> {
  const state: LoginState = { returnTo: window.location.href }
  return userManager.signinRedirect({ state })
}

/**
 * Runs once, before the first render. Without a session, leaves for Keycloak and returns null; Keycloak only asks for
 * the password if its own session has ended. Back from there, trades the code for the tokens and restores the address.
 */
export async function startSession(
  userManager: UserManager
): Promise<User | null> {
  if (window.location.pathname !== callbackPath) {
    await redirectToLogin(userManager)
    return null
  }

  const user = (await userManager.signinCallback())!
  window.history.replaceState(null, "", (user.state as LoginState).returnTo)
  return user
}

export function createSession(
  userManager: UserManager,
  now: () => number = Date.now
): Session {
  const startedAt = now()
  let renewal: Promise<string> | null = null

  async function signInAgain() {
    if (now() - startedAt >= minimumSessionMs) {
      await redirectToLogin(userManager)
    }
  }

  async function renew() {
    try {
      const user = await userManager.signinSilent()
      return user!.access_token
    } catch (error) {
      // Keycloak answered and refused: its session is over. Any other failure (network) keeps the user on the screen.
      if (error instanceof ErrorResponse) {
        await signInAgain()
      }
      throw error
    }
  }

  return {
    async getAccessToken() {
      const user = await userManager.getUser()
      if (!user) {
        throw new Error("A sessão foi encerrada.")
      }
      return user.access_token
    },
    renewAccessToken() {
      renewal ??= renew().finally(() => {
        renewal = null
      })
      return renewal
    },
    signInAgain,
  }
}
