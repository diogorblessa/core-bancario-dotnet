import { User, type UserManager } from "oidc-client-ts"

export function makeUser(
  roles: string[] = ["analyst"],
  accessToken = "token",
  state?: unknown
) {
  return new User({
    userState: state,
    access_token: accessToken,
    token_type: "Bearer",
    profile: {
      sub: "1",
      iss: "http://keycloak",
      aud: "core-banking-web",
      exp: 0,
      iat: 0,
      name: "Ana Lima",
      roles,
    },
  })
}

/** A hand-written UserManager: keeps one user and records the redirects instead of leaving the page. */
export class FakeUserManager {
  user: User | null
  renewals = 0
  signinRedirects: unknown[] = []
  signoutRedirects = 0
  renew: () => Promise<User | null> = async () => makeUser(["analyst"], "new")
  callback: () => Promise<User | undefined> = async () => undefined
  private readonly listeners = new Set<(user: User) => void>()

  constructor(user: User | null = makeUser()) {
    this.user = user
  }

  events = {
    addUserLoaded: (listener: (user: User) => void) => {
      this.listeners.add(listener)
      return () => {
        this.listeners.delete(listener)
      }
    },
  }

  getUser = async () => this.user
  signinCallback = () => this.callback()

  signinSilent = async () => {
    this.renewals++
    this.user = await this.renew()
    return this.user
  }

  signinRedirect = async (args: unknown) => {
    this.signinRedirects.push(args)
  }

  signoutRedirect = async () => {
    this.signoutRedirects++
  }

  load(user: User) {
    this.user = user
    this.listeners.forEach((listener) => listener(user))
  }

  asUserManager() {
    return this as unknown as UserManager
  }
}
