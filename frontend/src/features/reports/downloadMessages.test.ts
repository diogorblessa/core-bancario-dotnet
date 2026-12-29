import { expect, test } from "vitest"
import { ApiError } from "@/api/apiError"
import { downloadMessage } from "./downloadMessages"

test.each([
  [
    new ApiError(404, "report.not_found", null),
    "Este arquivo não está mais no armazenamento.",
  ],
  [
    new ApiError(403, "auth.forbidden", null),
    "Seu usuário não pode baixar relatórios.",
  ],
  [
    new ApiError(500, null, null),
    "Não foi possível baixar o arquivo. Tente de novo.",
  ],
  [
    new TypeError("Failed to fetch"),
    "Não foi possível baixar o arquivo. Tente de novo.",
  ],
])("%s", (error, message) => {
  expect(downloadMessage(error)).toBe(message)
})
