import { render, screen } from "@testing-library/react"
import { expect, test } from "vitest"
import { ApiError } from "@/api/apiError"
import { ErrorState } from "./ErrorState"

const messages = { "period.not_ended": "O período ainda não terminou." }

test("a known code shows its message", () => {
  render(
    <ErrorState
      error={new ApiError(422, "period.not_ended", null)}
      messages={messages}
    />
  )

  expect(screen.getByRole("alert")).toHaveTextContent(
    "O período ainda não terminou."
  )
})

test("an unknown code shows the generic message", () => {
  render(
    <ErrorState error={new ApiError(500, "other", null)} messages={messages} />
  )

  expect(screen.getByRole("alert")).toHaveTextContent(
    "Não foi possível carregar os dados."
  )
})

test("an error that did not come from the API shows the generic message, without a trace id", () => {
  render(<ErrorState error={new TypeError("Failed to fetch")} />)

  expect(screen.getByRole("alert")).toHaveTextContent(
    "Não foi possível carregar os dados."
  )
  expect(screen.queryByText(/Código de rastreio/)).not.toBeInTheDocument()
})

test("the trace id is shown when there is one", () => {
  render(<ErrorState error={new ApiError(500, null, "00-abc-01")} />)

  expect(screen.getByRole("alert")).toHaveTextContent(
    "Código de rastreio: 00-abc-01"
  )
})
