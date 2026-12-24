export type RuntimeConfig = {
  authority: string
  clientId: string
  ledgerApiUrl: string
  reconciliationApiUrl: string
}

const fields = [
  "authority",
  "clientId",
  "ledgerApiUrl",
  "reconciliationApiUrl",
] as const

/** Addresses come from a file the server delivers, not from the build: the same build runs in every environment. */
export async function loadRuntimeConfig(): Promise<RuntimeConfig> {
  const response = await fetch("/config.json", { cache: "no-store" })
  if (!response.ok) {
    throw new Error(`config.json não foi lido: HTTP ${response.status}`)
  }

  const config = (await response.json()) as Partial<RuntimeConfig>
  for (const field of fields) {
    if (!config[field]) {
      throw new Error(`config.json inválido: falta ${field}`)
    }
  }

  return config as RuntimeConfig
}
