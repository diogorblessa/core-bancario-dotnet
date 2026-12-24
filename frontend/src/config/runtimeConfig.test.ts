import { expect, test, vi } from "vitest"
import { loadRuntimeConfig } from "./runtimeConfig"

const valid = {
  authority: "http://localhost:8180/realms/core-banking",
  clientId: "core-banking-web",
  ledgerApiUrl: "http://localhost:8080",
  reconciliationApiUrl: "http://localhost:8082",
}

function serve(body: string, status = 200) {
  vi.stubGlobal("fetch", async () => new Response(body, { status }))
}

test("returns the four fields", async () => {
  serve(JSON.stringify(valid))

  expect(await loadRuntimeConfig()).toEqual(valid)
})

test.each(["authority", "clientId", "ledgerApiUrl", "reconciliationApiUrl"])(
  "names the missing field: %s",
  async (field) => {
    serve(JSON.stringify({ ...valid, [field]: undefined }))

    await expect(loadRuntimeConfig()).rejects.toThrow(
      `config.json inválido: falta ${field}`
    )
  }
)

test("an empty field counts as missing", async () => {
  serve(JSON.stringify({ ...valid, authority: "" }))

  await expect(loadRuntimeConfig()).rejects.toThrow(
    "config.json inválido: falta authority"
  )
})

test("a file that was not found is reported with the status", async () => {
  serve("Not Found", 404)

  await expect(loadRuntimeConfig()).rejects.toThrow(
    "config.json não foi lido: HTTP 404"
  )
})
