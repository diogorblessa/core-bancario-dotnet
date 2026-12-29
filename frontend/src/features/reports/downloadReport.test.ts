import { afterEach, beforeEach, expect, test, vi } from "vitest"
import { fakeApi, problem } from "@/test/fakeApi"
import { downloadReport } from "./downloadReport"

const report = { referenceMonth: "2026-10", fileName: "20261105123015.xml" }
const path = "/reports/2026-10/20261105123015.xml"

let saved: { name: string; href: string }[]

beforeEach(() => {
  saved = []
  // jsdom has no blob addresses, and does not navigate.
  URL.createObjectURL = vi.fn(() => "blob:report")
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (
    this: HTMLAnchorElement
  ) {
    saved.push({ name: this.download, href: this.href })
  })
})

afterEach(() => {
  Reflect.deleteProperty(URL, "createObjectURL")
  Reflect.deleteProperty(URL, "revokeObjectURL")
})

test("asks with the token and saves the same bytes with the month in the name", async () => {
  let authorization: string | null = null
  const { clients } = fakeApi({
    [path]: (_, request) => {
      authorization = request.headers.get("Authorization")
      return new Response("<report>ação</report>", {
        headers: { "Content-Type": "application/xml" },
      })
    },
  })

  await downloadReport(clients.ledgerApi, report)

  expect(authorization).toBe("Bearer token")
  expect(saved).toEqual([
    { name: "credit-position-2026-10-20261105123015.xml", href: "blob:report" },
  ])
  const [blob] = vi.mocked(URL.createObjectURL).mock.calls[0] as [Blob]
  expect(await blob.text()).toBe("<report>ação</report>")
  // The file has CPFs: the page must not keep it.
  expect(URL.revokeObjectURL).toHaveBeenCalledWith("blob:report")
})

test("a refusal saves nothing", async () => {
  const { clients } = fakeApi({ [path]: () => problem(403, "auth.forbidden") })

  await expect(downloadReport(clients.ledgerApi, report)).rejects.toMatchObject(
    { code: "auth.forbidden" }
  )

  expect(saved).toEqual([])
})
