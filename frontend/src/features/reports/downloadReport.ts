import type { useApi } from "@/api/ApiProvider"
import type { components } from "@/api/generated/core-banking-api"

export type Report = components["schemas"]["ReportView"]

/**
 * Saves a report on the computer. A plain link would not send the token, so the file comes through the API client and
 * the browser saves it from memory.
 */
export async function downloadReport(
  ledgerApi: ReturnType<typeof useApi>["ledgerApi"],
  { referenceMonth, fileName }: Pick<Report, "referenceMonth" | "fileName">
) {
  const { data } = await ledgerApi.GET("/reports/{referenceMonth}/{fileName}", {
    params: { path: { referenceMonth, fileName } },
    parseAs: "blob",
  })

  const url = URL.createObjectURL(data!)
  const link = document.createElement("a")
  link.href = url
  // The API sends the same name in Content-Disposition, a header that CORS hides from the page.
  link.download = `credit-position-${referenceMonth}-${fileName}`
  link.click()
  URL.revokeObjectURL(url)
}
