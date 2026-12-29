import { execFileSync } from "node:child_process"
import { createHash } from "node:crypto"
import { resolve } from "node:path"

const repository = resolve(import.meta.dirname, "../../..")

/**
 * Puts a report in the bucket of the isolated compose, the way the regulatory worker does. Generating a real one would
 * need a closed month with loans. Floci has no port outside the compose, so the file goes through floci-init's image.
 */
export function putReportFixture() {
  const content = "<report>Relatório do teste de tela</report>\n"
  const sha256 = createHash("sha256").update(content).digest("hex")

  execFileSync(
    "docker",
    [
      ...["compose", "-p", "core-bancario-e2e"],
      ...["-f", "docker-compose.yml", "-f", "docker-compose.e2e.yml"],
      ...["run", "--rm", "-T", "floci-init"],
      "aws s3 cp - s3://regulatory-reports/credit-position/2026-01/20260201000000.xml" +
        ` --content-type application/xml --metadata sha256=${sha256},reference-date=2026-01-31`,
    ],
    { cwd: repository, input: content, stdio: ["pipe", "ignore", "inherit"] }
  )

  return {
    content,
    sha256,
    month: "2026-01",
    // Midnight in UTC is still the day before in São Paulo.
    generatedAt: "31/01/2026 às 21:00",
    downloadName: "credit-position-2026-01-20260201000000.xml",
  }
}
