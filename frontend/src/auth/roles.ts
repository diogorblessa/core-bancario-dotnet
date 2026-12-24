import type { User } from "oidc-client-ts"

const knownRoles = ["analyst", "supervisor", "operator", "reporting"] as const

export type Role = (typeof knownRoles)[number]

export type AppUser = { name: string; roles: Role[] }

/**
 * Reads the ID token, the one issued for this application. The access token is for the APIs, which check the roles
 * again: what the screen hides is a convenience, not a permission.
 */
export function toAppUser(user: User): AppUser {
  const roles = (user.profile.roles ?? []) as string[]
  return {
    name: user.profile.name ?? "",
    roles: knownRoles.filter((role) => roles.includes(role)),
  }
}

export function hasRole(user: AppUser | null, role: Role): boolean {
  return user?.roles.includes(role) ?? false
}

export function roleLabel(roles: Role[]): "Supervisor" | "Analista" {
  return roles.includes("supervisor") ? "Supervisor" : "Analista"
}
