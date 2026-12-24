/**
 * The tests will close periods and replace statements, so they must never reach the everyday compose (port 3000).
 * Two independent signs are required: the variable, set on purpose, and the port of docker-compose.e2e.yml.
 */
export function assertIsolated(
  baseURL: string | undefined,
  isolated: string | undefined
) {
  if (isolated !== "1") {
    throw new Error(
      "Os testes de tela só rodam no compose isolado (docker-compose.e2e.yml). Suba-o e defina E2E_ISOLATED=1."
    )
  }
  if (!baseURL || new URL(baseURL).port !== "23000") {
    throw new Error(
      `Os testes de tela só rodam na porta 23000, a do compose isolado. E2E_BASE_URL aponta para ${baseURL}.`
    )
  }
}
