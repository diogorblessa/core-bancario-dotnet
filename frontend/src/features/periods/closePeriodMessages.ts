import { ApiError } from "@/api/apiError"

/** What to tell the supervisor when the close fails. `nextToClose` comes from the list, already loaded again. */
export function closePeriodMessage(error: Error, nextToClose: string): string {
  if (!(error instanceof ApiError)) {
    return "A resposta não chegou, e o período pode ter sido fechado. Tente de novo: ele não fecha duas vezes."
  }
  if (error.status === 409) {
    return "Outra operação está em andamento. Tente de novo."
  }

  switch (error.code) {
    case "period.already_closed":
      return "Este período já está fechado."
    case "period.out_of_order":
      return `Os períodos fecham em ordem. Feche antes o ${nextToClose}.`
    case "period.not_ended":
      return "O período ainda não terminou."
    case "auth.forbidden":
      return "Seu usuário não pode fechar períodos."
    default:
      return "Não foi possível fechar o período. Tente de novo."
  }
}
