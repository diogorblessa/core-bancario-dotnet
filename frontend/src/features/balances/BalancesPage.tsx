import { useEffect, useRef, useState } from "react"
import { useLocation, useNavigationType, useSearchParams } from "react-router"
import { Page } from "@/app/Page"
import { ErrorState } from "@/components/ErrorState"
import {
  Empty,
  EmptyDescription,
  EmptyHeader,
  EmptyTitle,
} from "@/components/ui/empty"
import { Skeleton } from "@/components/ui/skeleton"
import { todayInSaoPaulo } from "@/lib/dates"
import { AccountBalance } from "./AccountBalance"
import { AccountStatement } from "./AccountStatement"
import {
  parseBalancesUrl,
  toSearchParams,
  type BalancesUrlState,
} from "./balancesUrl"
import { ClosedBadge, CustomerSearch, isSearch } from "./CustomerSearch"
import { useCustomer } from "./useCustomers"

export function BalancesPage() {
  const [now] = useState(() => new Date())
  const [search, setSearch] = useSearchParams()
  const location = useLocation()
  const navigationType = useNavigationType()
  const accountRef = useRef<HTMLElement>(null)
  // The text belongs to the history entry where it was typed: choosing a customer clears it, and Back brings it back.
  const [typed, setTyped] = useState({ text: "", at: location.key })
  const text = typed.at === location.key ? typed.text : ""

  const url = parseBalancesUrl(search, now)
  const go = (change: Partial<BalancesUrlState>) =>
    setSearch(toSearchParams({ ...url, ...change }))

  // The chosen link leaves the screen, so the focus goes on to what it opened. Not on a reload, which is not a choice.
  useEffect(() => {
    const isChoice = (location.state as { chosen?: true } | null)?.chosen
    if (navigationType === "PUSH" && isChoice) {
      accountRef.current?.focus()
    }
  }, [location, navigationType])

  return (
    <Page title="Saldo e extrato">
      <CustomerSearch
        text={text}
        onTextChange={(newText) =>
          setTyped({ text: newText, at: location.key })
        }
        linkTo={(customerId) =>
          `?${toSearchParams({ ...url, customerId, page: 1 })}`
        }
      />
      <section
        ref={accountRef}
        tabIndex={-1}
        aria-label="Conta do cliente"
        hidden={isSearch(text)}
        className="flex flex-col gap-6 outline-none"
      >
        {url.customerId === null ? (
          <Empty>
            <EmptyHeader>
              <EmptyTitle>Nenhum cliente escolhido.</EmptyTitle>
              <EmptyDescription>
                Procure pelo nome para ver o saldo e o extrato.
              </EmptyDescription>
            </EmptyHeader>
          </Empty>
        ) : (
          <Account
            customerId={url.customerId}
            url={url}
            today={todayInSaoPaulo(now)}
            go={go}
          />
        )}
      </section>
    </Page>
  )
}

function Account({
  customerId,
  url,
  today,
  go,
}: {
  customerId: string
  url: BalancesUrlState
  today: string
  go: (change: Partial<BalancesUrlState>) => void
}) {
  const { data: customer, error, refetch } = useCustomer(customerId)

  if (error && !customer) {
    return (
      <ErrorState
        error={error}
        messages={{
          "customer.not_found": "Cliente não encontrado.",
          // The id in the address is not even an id.
          "request.route_not_found": "Cliente não encontrado.",
        }}
        onRetry={() => void refetch()}
      />
    )
  }

  if (!customer) {
    return (
      <div aria-hidden="true" className="flex flex-col gap-2">
        <Skeleton className="h-5 w-48" />
        <Skeleton className="h-5 w-64" />
      </div>
    )
  }

  return (
    <>
      <div className="flex flex-col gap-1">
        <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
          <h2 className="min-w-0 text-base font-semibold break-words">
            {customer.name}
          </h2>
          <ClosedBadge status={customer.accountStatus} />
        </div>
        <p className="text-muted-foreground">
          CPF <span className="tabular-nums">{customer.document}</span> · Conta{" "}
          <span className="font-mono text-[13px]">{customer.accountCode}</span>
        </p>
      </div>
      <AccountBalance
        accountId={customer.accountId}
        date={url.date}
        today={today}
        onDateChange={(date) => go({ date, page: 1 })}
      />
      <AccountStatement
        accountId={customer.accountId}
        date={url.date}
        page={url.page}
        onPageChange={(page) => go({ page })}
      />
    </>
  )
}
