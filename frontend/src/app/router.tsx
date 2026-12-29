import {
  createBrowserRouter,
  Link,
  Navigate,
  useRouteError,
  type RouteObject,
} from "react-router"
import { ErrorState } from "@/components/ErrorState"
import { BalancesPage } from "@/features/balances/BalancesPage"
import { PeriodsPage } from "@/features/periods/PeriodsPage"
import { ReconciliationPage } from "@/features/reconciliation/ReconciliationPage"
import { AppShell } from "./AppShell"
import { Page } from "./Page"

export const routes: RouteObject[] = [
  {
    element: <AppShell />,
    children: [
      {
        errorElement: <RouteError />,
        children: [
          { index: true, element: <Navigate to="/conciliacao" replace /> },
          {
            path: "conciliacao",
            element: <ReconciliationPage />,
          },
          {
            path: "saldo-e-extrato",
            element: <BalancesPage />,
          },
          { path: "relatorios", element: <PendingScreen title="Relatórios" /> },
          { path: "periodos", element: <PeriodsPage /> },
          { path: "*", element: <NotFound /> },
        ],
      },
    ],
  },
]

export const createRouter = () => createBrowserRouter(routes)

/** Holds the address of a screen that does not exist yet. */
function PendingScreen({ title }: { title: string }) {
  return (
    <Page title={title}>
      <p className="text-muted-foreground">
        Esta tela ainda não foi construída.
      </p>
    </Page>
  )
}

function NotFound() {
  return (
    <Page title="Página não encontrada">
      <p>
        Este endereço não existe.{" "}
        <Link to="/conciliacao" className="text-primary underline">
          Ir para a conciliação
        </Link>
      </p>
    </Page>
  )
}

/** A bug in a screen: the bar stays, so the user can go elsewhere. */
function RouteError() {
  return <ErrorState error={useRouteError()} />
}
