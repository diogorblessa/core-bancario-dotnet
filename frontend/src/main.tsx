import { StrictMode } from "react"
import { createRoot } from "react-dom/client"
import { RouterProvider } from "react-router"

import "./index.css"
import { ApiProvider } from "@/api/ApiProvider"
import { createApiClients } from "@/api/clients"
import { createRouter } from "@/app/router"
import { StartupError } from "@/app/StartupError"
import { AuthProvider } from "@/auth/AuthProvider"
import { createSession, startSession } from "@/auth/session"
import { createUserManager } from "@/auth/userManager"
import { loadRuntimeConfig } from "@/config/runtimeConfig"

// The browser's Back may bring this page back from memory, frozen as it was, after the user signed out.
window.addEventListener("pageshow", (event) => {
  if (event.persisted) {
    window.location.reload()
  }
})

const root = createRoot(document.getElementById("root")!)

try {
  const config = await loadRuntimeConfig()
  const userManager = createUserManager(config)
  const user = await startSession(userManager)
  if (user) {
    const clients = createApiClients(config, createSession(userManager))
    root.render(
      <StrictMode>
        <AuthProvider userManager={userManager} user={user}>
          <ApiProvider clients={clients}>
            <RouterProvider router={createRouter()} />
          </ApiProvider>
        </AuthProvider>
      </StrictMode>
    )
  }
} catch (error) {
  console.error(error)
  root.render(<StartupError />)
}
