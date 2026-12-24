import type { User, UserManager } from "oidc-client-ts"
import {
  createContext,
  useContext,
  useEffect,
  useState,
  type ReactNode,
} from "react"
import { toAppUser, type AppUser } from "./roles"

type Auth = { user: AppUser; signOut(): Promise<void> }

const AuthContext = createContext<Auth | null>(null)

/** Only rendered with a session (startSession), so every screen has a user. */
export function AuthProvider({
  userManager,
  user: initialUser,
  children,
}: {
  userManager: UserManager
  user: User
  children: ReactNode
}) {
  const [user, setUser] = useState(initialUser)

  // Each renewal brings a new ID token, where the roles may have changed.
  useEffect(() => userManager.events.addUserLoaded(setUser), [userManager])

  return (
    <AuthContext
      value={{
        user: toAppUser(user),
        signOut: () => userManager.signoutRedirect(),
      }}
    >
      {children}
    </AuthContext>
  )
}

export function useAuth(): Auth {
  const auth = useContext(AuthContext)
  if (!auth) {
    throw new Error("useAuth precisa de um AuthProvider acima.")
  }
  return auth
}
