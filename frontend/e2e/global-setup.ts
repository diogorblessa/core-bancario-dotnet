import { chromium, type FullConfig } from "@playwright/test"
import { assertIsolated } from "./support/isolation.ts"
import { ana, bruno, signIn } from "./support/users.ts"

/** Signs each user in once and keeps Keycloak's session cookie. The tokens are not there: they live in memory. */
export default async function globalSetup(config: FullConfig) {
  const { baseURL } = config.projects[0].use
  assertIsolated(baseURL, process.env.E2E_ISOLATED)

  const browser = await chromium.launch()
  for (const user of [ana, bruno]) {
    const context = await browser.newContext({ baseURL })
    await signIn(await context.newPage(), user)
    await context.storageState({ path: user.storageState })
    await context.close()
  }
  await browser.close()
}
