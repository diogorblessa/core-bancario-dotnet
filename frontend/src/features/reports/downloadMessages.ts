import { ApiError } from "@/api/apiError"

/** What to tell the supervisor when a download fails. */
export function downloadMessage(error: Error): string {
  switch (error instanceof ApiError ? error.code : null) {
    case "report.not_found":
      return "Este arquivo não está mais no armazenamento."
    case "auth.forbidden":
      return "Seu usuário não pode baixar relatórios."
    default:
      return "Não foi possível baixar o arquivo. Tente de novo."
  }
}
