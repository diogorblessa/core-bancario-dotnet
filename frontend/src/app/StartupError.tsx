import { callbackPath } from "@/auth/userManager"
import { Button } from "@/components/ui/button"
import {
  Empty,
  EmptyContent,
  EmptyDescription,
  EmptyHeader,
  EmptyTitle,
} from "@/components/ui/empty"

/** The configuration or the login failed, so there is no application to show yet. */
export function StartupError() {
  function retry() {
    // The code in the callback address works only once: trying it again would fail the same way.
    if (window.location.pathname === callbackPath) {
      window.location.replace("/")
    } else {
      window.location.reload()
    }
  }

  return (
    <main className="flex min-h-svh">
      <Empty role="alert">
        <EmptyHeader>
          <EmptyTitle>Não foi possível entrar no Core Bancário.</EmptyTitle>
          <EmptyDescription>
            O serviço de login não respondeu como esperado. Espere um instante e
            tente de novo.
          </EmptyDescription>
        </EmptyHeader>
        <EmptyContent>
          <Button onClick={retry}>Tentar de novo</Button>
        </EmptyContent>
      </Empty>
    </main>
  )
}
