import { render, screen, waitFor, within } from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { expect, test } from "vitest"
import { ApiProvider } from "@/api/ApiProvider"
import { AuthProvider } from "@/auth/AuthProvider"
import { fakeApi, problem } from "@/test/fakeApi"
import { FakeUserManager, makeUser } from "@/test/fakeUserManager"
import { PeriodsPage } from "./PeriodsPage"

/** Closes periods like the API: the calendar has 2026-01 to 2026-03, and 2026-03 is the current month. */
function open({
  role = "supervisor",
  lastClosed = 1,
  close,
  list = (answer) => answer(),
}: {
  role?: string
  lastClosed?: number
  /** Runs instead of the close. */
  close?: (commit: () => void) => Response | Promise<Response>
  /** Runs around the answer of the list. */
  list?: (answer: () => Response) => Response | Promise<Response>
} = {}) {
  let closedMonths = lastClosed
  const commit = () => {
    closedMonths++
  }
  const answerClose = (period: string) => () => {
    if (close) {
      return close(commit)
    }
    commit()
    return Response.json({ period, isClosed: true })
  }

  const { clients, calls } = fakeApi({
    "/periods": () =>
      list(() =>
        Response.json({
          nextToClose: `2026-0${closedMonths + 1}`,
          nextToCloseHasEnded: closedMonths < 2,
          periods: [3, 2, 1].map((month) => ({
            period: `2026-0${month}`,
            isClosed: month <= closedMonths,
          })),
        })
      ),
    "/periods/2026-02/close": answerClose("2026-02"),
  })
  const user = makeUser([role])
  render(
    <AuthProvider
      userManager={new FakeUserManager(user).asUserManager()}
      user={user}
    >
      <ApiProvider clients={clients}>
        <PeriodsPage />
      </ApiProvider>
    </AuthProvider>
  )
  return {
    closeRequests: () =>
      calls.filter((url) => url.pathname.endsWith("/close")).length,
  }
}

const rows = async () => {
  const table = await screen.findByRole("table", { name: "Períodos" })
  return within(table).getAllByRole("row").slice(1)
}
const texts = async () => (await rows()).map((row) => row.textContent)
const dialog = () => screen.getByRole("alertdialog")
const openDialog = async () =>
  userEvent.click(await screen.findByRole("button", { name: "Fechar 2026-02" }))
const confirm = () =>
  userEvent.click(
    within(dialog()).getByRole("button", { name: "Fechar período" })
  )

test("the analyst sees the status of each month, and no button", async () => {
  open({ role: "analyst" })

  expect(await texts()).toEqual([
    "2026-03Aberto",
    "2026-02AbertoPróximo a fechar",
    "2026-01Fechado",
  ])
  expect(screen.queryByRole("button")).not.toBeInTheDocument()
})

test("the supervisor has the button only in the next period to close", async () => {
  open()

  await rows()

  expect(
    screen.getAllByRole("button").map((button) => button.textContent)
  ).toEqual(["Fechar 2026-02"])
})

test("a period that has not ended has the button disabled, with the reason", async () => {
  open({ lastClosed: 2 })

  const button = await screen.findByRole("button", { name: "Fechar 2026-03" })

  expect(button).toHaveAttribute("aria-disabled", "true")
  expect(button).toHaveAccessibleDescription("O período ainda não terminou.")
  await userEvent.click(button)
  expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument()
})

test("the dialog says what changes, and Cancelar sends nothing", async () => {
  const { closeRequests } = open()

  await openDialog()

  expect(dialog()).toHaveAccessibleName("Fechar o período 2026-02?")
  expect(dialog()).toHaveAccessibleDescription(
    "Depois de fechado, nenhum lançamento pode ter data em fevereiro de 2026, e o relatório regulatório do mês pode ser gerado. O fechamento não tem volta."
  )
  await userEvent.click(
    within(dialog()).getByRole("button", { name: "Cancelar" })
  )
  expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument()
  expect(closeRequests()).toBe(0)
})

test("closing shows the period as closed and says so", async () => {
  open()

  await openDialog()
  await confirm()

  const message = await screen.findByRole("status")
  expect(message).toHaveTextContent("Período 2026-02 fechado.")
  expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument()
  expect((await texts())[1]).toBe("2026-02Fechado")
  await waitFor(() => expect(message).toHaveFocus())
})

test("while the answer does not come, the dialog stays and nothing can be pressed", async () => {
  let answer: (response: Response) => void
  open({ close: () => new Promise((resolve) => (answer = resolve)) })

  await openDialog()
  await confirm()

  for (const button of within(dialog()).getAllByRole("button")) {
    expect(button).toHaveAttribute("aria-disabled", "true")
  }
  await userEvent.keyboard("{Escape}")
  expect(dialog()).toBeInTheDocument()

  answer!(problem(409, "concurrency.conflict"))
  expect(await within(dialog()).findByRole("alert")).toBeInTheDocument()
})

test("someone else closed it first: the message stays in the dialog, and the list is loaded again", async () => {
  open({
    close: (commit) => {
      commit()
      return problem(422, "period.already_closed")
    },
  })

  await openDialog()
  await confirm()

  const alert = await within(dialog()).findByRole("alert")
  expect(alert).toHaveTextContent("Este período já está fechado.")
  expect(alert).toHaveTextContent("Código de rastreio: 00-abc-01")
  await userEvent.click(
    within(dialog()).getByRole("button", { name: "Cancelar" })
  )
  await waitFor(async () => expect((await texts())[1]).toBe("2026-02Fechado"))
})

test.each([
  ["a refusal cannot be sent again", 422, "period.already_closed", true],
  ["a conflict can be sent again", 409, "concurrency.conflict", false],
  ["a failure of the server can be sent again", 500, "other", false],
])("%s", async (_, status, code, isDisabled) => {
  open({ close: () => problem(status, code) })

  await openDialog()
  await confirm()
  await within(dialog()).findByRole("alert")

  const [cancel, send] = within(dialog()).getAllByRole("button")
  expect(send.hasAttribute("data-disabled")).toBe(isDisabled)
  expect(cancel).not.toHaveAttribute("data-disabled")
})

test("closed on the server but without an answer: giving up shows it as closed", async () => {
  open({
    close: (commit) => {
      commit()
      throw new TypeError("Failed to fetch")
    },
  })

  await openDialog()
  await confirm()
  expect(await within(dialog()).findByRole("alert")).toHaveTextContent(
    "A resposta não chegou"
  )
  await userEvent.click(
    within(dialog()).getByRole("button", { name: "Cancelar" })
  )

  await waitFor(async () => expect((await texts())[1]).toBe("2026-02Fechado"))
})

test("a failure is shown at once, without waiting for the list to load again", async () => {
  let isDown = false
  open({
    close: () => {
      isDown = true
      return problem(500, "other")
    },
    list: (answer) => (isDown ? new Promise(() => {}) : answer()),
  })

  await openDialog()
  await confirm()

  expect(await within(dialog()).findByRole("alert")).toHaveTextContent(
    "Não foi possível fechar o período. Tente de novo."
  )
})

test("a list that does not load shows the error", async () => {
  const { clients } = fakeApi({
    "/periods": () => problem(403, "auth.forbidden"),
  })
  render(
    <AuthProvider
      userManager={new FakeUserManager().asUserManager()}
      user={makeUser()}
    >
      <ApiProvider clients={clients}>
        <PeriodsPage />
      </ApiProvider>
    </AuthProvider>
  )

  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Não foi possível carregar os dados."
  )
})
