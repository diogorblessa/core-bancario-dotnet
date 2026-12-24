import { useState } from "react"
import { NavLink, Outlet } from "react-router"
import { roleLabel } from "@/auth/roles"
import { useAuth } from "@/auth/AuthProvider"
import { Button } from "@/components/ui/button"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"

const links = [
  { to: "/conciliacao", label: "Conciliação" },
  { to: "/saldo-e-extrato", label: "Saldo e extrato" },
  { to: "/relatorios", label: "Relatórios" },
  { to: "/periodos", label: "Períodos" },
]

export function AppShell() {
  const { user, signOut } = useAuth()
  const role = roleLabel(user.roles)

  return (
    <div className="flex min-h-svh flex-col">
      <a
        href="#conteudo"
        className="absolute top-2 left-2 -translate-y-16 bg-background px-3 py-1 text-primary underline focus:translate-y-0"
      >
        Ir para o conteúdo
      </a>

      <header className="flex h-12 shrink-0 items-center gap-4 border-b bg-muted px-4 sm:px-6 lg:gap-6">
        <span className="font-semibold whitespace-nowrap">Core Bancário</span>

        <nav aria-label="Principal" className="hidden h-full sm:flex">
          {links.map(({ to, label }) => (
            <NavLink
              key={to}
              to={to}
              className="flex items-center border-y-2 border-transparent px-2 whitespace-nowrap -outline-offset-2 hover:text-primary aria-[current=page]:border-b-primary aria-[current=page]:font-semibold aria-[current=page]:text-primary lg:px-3"
            >
              {label}
            </NavLink>
          ))}
        </nav>

        <div className="ml-auto hidden min-w-0 items-center gap-3 sm:flex">
          <span className="truncate">
            {user.name}
            <span className="hidden text-muted-foreground min-[900px]:inline">
              {" "}
              · {role}
            </span>
          </span>
          <Button variant="outline" onClick={() => void signOut()}>
            Sair
          </Button>
        </div>

        <MobileMenu userLabel={`${user.name} · ${role}`} signOut={signOut} />
      </header>

      <main
        id="conteudo"
        tabIndex={-1}
        className="flex min-w-0 flex-1 flex-col gap-6 p-4 outline-none sm:p-6"
      >
        <Outlet />
      </main>
    </div>
  )
}

/** Below 640 px, everything the bar has no room for. */
function MobileMenu({
  userLabel,
  signOut,
}: {
  userLabel: string
  signOut: () => Promise<void>
}) {
  const [open, setOpen] = useState(false)

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger
        render={<Button variant="outline" className="ml-auto sm:hidden" />}
      >
        Menu
      </PopoverTrigger>
      <PopoverContent align="end" aria-label="Menu" className="gap-0 p-0">
        <nav aria-label="Principal" className="flex flex-col py-2">
          {links.map(({ to, label }) => (
            <NavLink
              key={to}
              to={to}
              onClick={() => setOpen(false)}
              className="px-4 py-3 -outline-offset-2 aria-[current=page]:bg-accent aria-[current=page]:font-semibold aria-[current=page]:text-primary"
            >
              {label}
            </NavLink>
          ))}
        </nav>
        <div className="flex items-center justify-between gap-3 border-t p-4">
          <span className="min-w-0 break-words">{userLabel}</span>
          <Button variant="outline" onClick={() => void signOut()}>
            Sair
          </Button>
        </div>
      </PopoverContent>
    </Popover>
  )
}
