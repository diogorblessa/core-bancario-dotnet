/** An answer outside 2xx, read from the APIs' ProblemDetails. The screens choose the message by the code. */
export class ApiError extends Error {
  readonly status: number
  readonly code: string | null
  readonly traceId: string | null

  constructor(status: number, code: string | null, traceId: string | null) {
    super(`HTTP ${status}${code ? ` (${code})` : ""}`)
    this.name = "ApiError"
    this.status = status
    this.code = code
    this.traceId = traceId
  }

  static async from(response: Response): Promise<ApiError> {
    // A proxy in between may answer with something that is not JSON.
    const problem = (await response.json().catch(() => null)) as {
      code?: string
      traceId?: string
    } | null
    return new ApiError(
      response.status,
      problem?.code ?? null,
      problem?.traceId ?? null
    )
  }
}

/** A refusal (4xx) would be the same the next time. Only a failure of the server or of the network is worth trying again. */
export const isRefusal = (error: unknown) =>
  error instanceof ApiError && error.status < 500
