// node --test infra/aws/cloudfront-functions/functions.test.mjs
import assert from "node:assert/strict"
import { readFileSync } from "node:fs"
import { test } from "node:test"

const load = (name) =>
  new Function(`${readFileSync(new URL(`${name}.js`, import.meta.url), "utf8")}; return handler`)()

const request = (name, uri) => load(name)({ request: { uri } })

test("the login's paths pass", () => {
  for (const uri of [
    "/auth/realms/core-banking/.well-known/openid-configuration",
    "/auth/realms/core-banking/protocol/openid-connect/token",
    "/auth/realms/core-banking/login-actions/authenticate",
    "/auth/resources/a1b2c/login/keycloak.v2/css/styles.css",
    "/auth/resources/a1b2c/common/keycloak/vendor/@patternfly/patternfly.min.css",
  ]) {
    assert.equal(request("login-paths-only", uri).uri, uri)
  }
})

test("everything else of Keycloak is refused, also when disguised", () => {
  for (const uri of [
    "/auth/",
    "/auth/admin/",
    "/auth/admin/master/console/",
    "/auth/metrics",
    "/auth/realms/master",
    "/auth/realms/master/protocol/openid-connect/token",
    "/auth/realms/core-banking-other/account",
    "/auth/realms/core-banking/../master",
    "/auth/realms/core-banking/%2e%2e/master",
    "/auth/realms/core-banking/..%2fmaster",
    "/auth/realms/core-banking/..;/master",
    "/auth/resources//../admin/",
    "/auth//realms/master",
    "/AUTH/realms/core-banking/account",
    "/api/../auth/admin/",
  ]) {
    assert.equal(request("login-paths-only", uri).statusCode, 403, uri)
  }
})

test("a route gets index.html and a file stays", () => {
  assert.equal(request("page-routes", "/").uri, "/index.html")
  assert.equal(request("page-routes", "/saldo-e-extrato").uri, "/index.html")
  assert.equal(request("page-routes", "/config.json").uri, "/config.json")
  assert.equal(request("page-routes", "/assets/index-a1b2.js").uri, "/assets/index-a1b2.js")
})

test("the page carries the security headers and keeps the others", () => {
  const response = { headers: { "content-type": { value: "text/html" } } }
  const { headers } = load("page-headers")({ response })

  assert.match(headers["content-security-policy"].value, /^default-src 'self';/)
  assert.equal(headers["x-content-type-options"].value, "nosniff")
  assert.equal(headers["referrer-policy"].value, "same-origin")
  assert.match(headers["strict-transport-security"].value, /^max-age=\d+$/)
  assert.equal(headers["content-type"].value, "text/html")
})
