import { act, render, screen, within } from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { createMemoryRouter, RouterProvider } from "react-router"
import { expect, test } from "vitest"
import { ApiProvider } from "@/api/ApiProvider"
import { AuthProvider } from "@/auth/AuthProvider"
import { fakeApi } from "@/test/fakeApi"
import { FakeUserManager, makeUser } from "@/test/fakeUserManager"
import { stubWidth } from "@/test/matchMedia"
import { routes } from "./router"

const links = ["Conciliação", "Saldo e extrato", "Relatórios", "Períodos"]

async function open(path: string, manager = new FakeUserManager()) {
  stubWidth(false)
  render(
    <AuthProvider userManager={manager.asUserManager()} user={manager.user!}>
      <ApiProvider clients={fakeApi({}).clients}>
        <RouterProvider
          router={createMemoryRouter(routes, { initialEntries: [path] })}
        />
      </ApiProvider>
    </AuthProvider>
  )
  await screen.findByRole("heading", { level: 1 })
  return manager
}

test("shows the brand, the links in order, the user and the sign-out button", async () => {
  await open("/conciliacao")

  const banner = within(screen.getByRole("banner"))
  expect(banner.getByText("Core Bancário")).toBeInTheDocument()
  expect(
    within(banner.getByRole("navigation", { name: "Principal" }))
      .getAllByRole("link")
      .map((link) => link.textContent)
  ).toEqual(links)
  expect(screen.getByRole("banner")).toHaveTextContent("Ana Lima · Analista")
  expect(banner.getByRole("button", { name: "Sair" })).toBeInTheDocument()
})

test("/ goes to the reconciliation, marked as the current page", async () => {
  await open("/")

  expect(
    screen.getByRole("heading", { level: 1, name: "Conciliação" })
  ).toBeInTheDocument()
  expect(screen.getByRole("link", { current: "page" })).toHaveTextContent(
    "Conciliação"
  )
  expect(document.title).toBe("Conciliação · Core Bancário")
})

test("an unknown address says so", async () => {
  await open("/nao-existe")

  expect(
    screen.getByRole("heading", { level: 1, name: "Página não encontrada" })
  ).toBeInTheDocument()
})

test("the menu opens the links and closes after a choice", async () => {
  const user = userEvent.setup()
  await open("/conciliacao")

  await user.click(screen.getByRole("button", { name: "Menu" }))
  const menu = within(await screen.findByRole("dialog", { name: "Menu" }))
  expect(menu.getAllByRole("link").map((link) => link.textContent)).toEqual(
    links
  )
  expect(menu.getByText("Ana Lima · Analista")).toBeInTheDocument()

  await user.click(menu.getByRole("link", { name: "Períodos" }))
  expect(
    await screen.findByRole("heading", { level: 1, name: "Períodos" })
  ).toBeInTheDocument()
  expect(screen.queryByRole("dialog")).not.toBeInTheDocument()
})

test("Sair ends the session in Keycloak", async () => {
  const user = userEvent.setup()
  const manager = await open("/conciliacao")

  await user.click(screen.getByRole("button", { name: "Sair" }))

  expect(manager.signoutRedirects).toBe(1)
})

test("a renewed token updates the role on the screen", async () => {
  const manager = await open("/conciliacao")

  act(() => manager.load(makeUser(["supervisor"])))

  expect(screen.getByRole("banner")).toHaveTextContent("Ana Lima · Supervisor")
})
