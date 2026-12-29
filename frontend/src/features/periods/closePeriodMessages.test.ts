import { expect, test } from "vitest"
import { ApiError } from "@/api/apiError"
import { closePeriodMessage } from "./closePeriodMessages"

test.each([
  [422, "period.already_closed", "Este período já está fechado."],
  [
    422,
    "period.out_of_order",
    "Os períodos fecham em ordem. Feche antes o 2026-03.",
  ],
  [422, "period.not_ended", "O período ainda não terminou."],
  [403, "auth.forbidden", "Seu usuário não pode fechar períodos."],
  [
    409,
    "concurrency.conflict",
    "Outra operação está em andamento. Tente de novo.",
  ],
  [500, "other", "Não foi possível fechar o período. Tente de novo."],
])("%i %s", (status, code, message) => {
  expect(closePeriodMessage(new ApiError(status, code, null), "2026-03")).toBe(
    message
  )
})

test("without an answer, it does not say whether the period was closed", () => {
  expect(closePeriodMessage(new TypeError("Failed to fetch"), "2026-03")).toBe(
    "A resposta não chegou, e o período pode ter sido fechado. Tente de novo: ele não fecha duas vezes."
  )
})
