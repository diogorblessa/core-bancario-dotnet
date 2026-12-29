import { render, screen, waitFor, within } from "@testing-library/react"
import userEvent from "@testing-library/user-event"
import { beforeEach, expect, test, vi } from "vitest"
import { ApiProvider } from "@/api/ApiProvider"
import { AuthProvider } from "@/auth/AuthProvider"
import { fakeApi, problem } from "@/test/fakeApi"
import { FakeUserManager, makeUser } from "@/test/fakeUserManager"
import { stubWidth } from "@/test/matchMedia"
import { downloadReport } from "./downloadReport"
import { ReportsPage } from "./ReportsPage"

vi.mock("./downloadReport")

const sha256 =
  "23eb94befbe23d63e104aea0854548e41f458f7bee8a072081d35359fdc7f231"
const october = {
  referenceMonth: "2026-10",
  fileName: "20261105123015.xml",
  generatedAt: "2026-11-05T12:30:15+00:00",
  size: 2412,
  sha256,
}
const september = {
  referenceMonth: "2026-09",
  fileName: "20261002080000.xml",
  generatedAt: "2026-10-02T08:00:00+00:00",
  size: 812,
  sha256: null,
}

function open({
  role = "supervisor",
  answer = () => Response.json([october, september]),
}: { role?: string; answer?: () => Response } = {}) {
  const { clients, calls } = fakeApi({ "/reports": answer })
  const user = makeUser([role])
  render(
    <AuthProvider
      userManager={new FakeUserManager(user).asUserManager()}
      user={user}
    >
      <ApiProvider clients={clients}>
        <ReportsPage />
      </ApiProvider>
    </AuthProvider>
  )
  requests = () => calls.length
}

let requests: () => number

const cells = async () => {
  const table = await screen.findByRole("table", { name: "Relatórios" })
  return within(table)
    .getAllByRole("row")
    .slice(1)
    .map((row) =>
      within(row)
        .getAllByRole("cell")
        .map((cell) => cell.textContent)
    )
}
const downloadButton = () =>
  screen.findByRole("button", {
    name: "Baixar o relatório de 2026-10 gerado em 05/11/2026 às 09:30",
  })

beforeEach(() => stubWidth(false))

test("the analyst sees each file, with the time in São Paulo, and no download", async () => {
  open({ role: "analyst" })

  expect(await cells()).toEqual([
    ["2026-10", "05/11/2026 às 09:30", "2,4 kB", "23eb94be…Copiar"],
    ["2026-09", "02/10/2026 às 05:00", "812 bytes", "não consta"],
  ])
  expect(
    screen.queryByRole("button", { name: /Baixar/ })
  ).not.toBeInTheDocument()
})

test("in a narrow window, the size and the hash go under the date", async () => {
  stubWidth(true)
  open({ role: "analyst" })

  expect(await cells()).toEqual([
    ["2026-10", "05/11/2026 às 09:302,4 kB23eb94be…Copiar"],
    ["2026-09", "02/10/2026 às 05:00812 bytesnão consta"],
  ])
})

test("Copiar copies the whole hash", async () => {
  const user = userEvent.setup()
  open()

  await user.click(
    await screen.findByRole("button", {
      name: "Copiar o SHA-256 do relatório de 2026-10 gerado em 05/11/2026 às 09:30",
    })
  )

  expect(await navigator.clipboard.readText()).toBe(sha256)
})

test("the supervisor downloads the file of the row, once at a time", async () => {
  let finish: () => void
  vi.mocked(downloadReport).mockImplementation(
    () => new Promise<void>((resolve) => (finish = resolve))
  )
  open()

  const button = await downloadButton()
  await userEvent.dblClick(button)

  expect(downloadReport).toHaveBeenCalledTimes(1)
  expect(vi.mocked(downloadReport).mock.calls[0][1]).toEqual(october)
  expect(button).toHaveAttribute("aria-disabled", "true")
  expect(button).toHaveTextContent("Baixando…")

  finish!()
  await waitFor(() => expect(button).toHaveTextContent("Baixar"))
  expect(button).not.toHaveAttribute("aria-disabled", "true")
  expect(button).toHaveFocus()
})

test("a download that fails says so by the file, and goes away on the next try", async () => {
  const { ApiError } = await import("@/api/apiError")
  vi.mocked(downloadReport).mockRejectedValueOnce(
    new ApiError(404, "report.not_found", "00-abc-01")
  )
  open()

  await userEvent.click(await downloadButton())

  const alert = await screen.findByRole("alert")
  expect(alert).toHaveTextContent(
    "Este arquivo não está mais no armazenamento."
  )
  expect(alert).toHaveTextContent("Código de rastreio: 00-abc-01")

  vi.mocked(downloadReport).mockResolvedValueOnce()
  await userEvent.click(await downloadButton())
  await waitFor(() =>
    expect(screen.queryByRole("alert")).not.toBeInTheDocument()
  )
})

test("without reports, says when one appears", async () => {
  open({ answer: () => Response.json([]) })

  expect(
    await screen.findByText("Nenhum relatório gerado.")
  ).toBeInTheDocument()
  expect(
    screen.getByText(
      "O relatório de um mês é gerado depois que o período é fechado."
    )
  ).toBeInTheDocument()
})

test("a refresh that fails keeps the list on the screen", async () => {
  let isDown = false
  open({
    answer: () =>
      isDown ? problem(403, "auth.forbidden") : Response.json([october]),
  })
  await cells()

  isDown = true
  // What the browser sends when the user comes back to the tab.
  window.dispatchEvent(new Event("visibilitychange"))

  await waitFor(() => expect(requests()).toBe(2))
  expect(await cells()).toHaveLength(1)
  expect(screen.queryByRole("alert")).not.toBeInTheDocument()
})

test("a list that does not load shows the error", async () => {
  open({ answer: () => problem(403, "auth.forbidden") })

  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Não foi possível carregar os dados."
  )
})
