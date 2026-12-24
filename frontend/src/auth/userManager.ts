import {
  InMemoryWebStorage,
  UserManager,
  WebStorageStateStore,
} from "oidc-client-ts"
import type { RuntimeConfig } from "@/config/runtimeConfig"

/** Where Keycloak sends the browser back with the code. */
export const callbackPath = "/entrar"

/** Authorization Code + PKCE (the library always sends S256). */
export function createUserManager(config: RuntimeConfig): UserManager {
  const { origin } = window.location

  return new UserManager({
    authority: config.authority,
    client_id: config.clientId,
    redirect_uri: `${origin}${callbackPath}`,
    post_logout_redirect_uri: `${origin}/`,
    response_type: "code",
    scope: "openid profile",
    // The tokens live only in this page's memory: a script injected later finds nothing in the browser's storage.
    userStore: new WebStorageStateStore({ store: new InMemoryWebStorage() }),
    // What has to survive the trip to Keycloak (state and PKCE verifier, no token) stays in this tab.
    stateStore: new WebStorageStateStore({ store: window.sessionStorage }),
    // One minute before the access token expires, asks for another with the refresh token.
    automaticSilentRenew: true,
    // The login takes the place of the page that asked for it, so the browser's Back does not return to it.
    redirectMethod: "replace",
  })
}
