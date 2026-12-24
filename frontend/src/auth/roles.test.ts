import { expect, test } from "vitest"
import { makeUser } from "@/test/fakeUserManager"
import { hasRole, roleLabel, toAppUser } from "./roles"

test("an analyst is shown as Analista", () => {
  expect(roleLabel(["analyst"])).toBe("Analista")
})

test("supervisor wins over analyst", () => {
  expect(roleLabel(["analyst", "supervisor"])).toBe("Supervisor")
})

test("hasRole is false without a user", () => {
  expect(hasRole(null, "supervisor")).toBe(false)
})

test("hasRole looks for the exact role", () => {
  const user = toAppUser(makeUser(["analyst"]))

  expect(hasRole(user, "analyst")).toBe(true)
  expect(hasRole(user, "supervisor")).toBe(false)
})

test("toAppUser reads the name and keeps only the known roles", () => {
  expect(toAppUser(makeUser(["analyst", "offline_access"]))).toEqual({
    name: "Ana Lima",
    roles: ["analyst"],
  })
})
