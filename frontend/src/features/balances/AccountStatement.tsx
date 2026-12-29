import { ErrorState } from "@/components/ErrorState"
import { Button } from "@/components/ui/button"
import {
  Empty,
  EmptyContent,
  EmptyHeader,
  EmptyTitle,
} from "@/components/ui/empty"
import { Skeleton } from "@/components/ui/skeleton"
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table"
import { useMediaQuery } from "@/hooks/useMediaQuery"
import { formatBRL, formatDate } from "@/lib/format"
import { useStatement, type AccountStatementLine } from "./useAccount"

const sideLabels = { Debit: "Débito", Credit: "Crédito" }

/** Below 640 px there is no room for the Lançamento column: it goes under the description. */
const useIsNarrow = () => useMediaQuery("(width < 40rem)")

export function AccountStatement({
  accountId,
  date,
  page,
  onPageChange,
}: {
  accountId: string
  date: string
  page: number
  onPageChange: (page: number) => void
}) {
  const { lines, totalItems, lastPage, error, refetch } = useStatement(
    accountId,
    date,
    page
  )

  return (
    <div className="flex flex-col gap-2">
      <div className="flex min-h-8 flex-wrap items-center justify-between gap-x-4 gap-y-2">
        <h3 className="text-base font-semibold">Extrato</h3>
        {lastPage !== undefined && lastPage > 1 && page <= lastPage && (
          <Pages page={page} lastPage={lastPage} onChange={onPageChange} />
        )}
      </div>
      {totalItems !== undefined && totalItems > 0 && (
        <p className="text-muted-foreground">
          {totalItems === 1
            ? `1 lançamento até ${formatDate(date)}.`
            : `${totalItems.toLocaleString("pt-BR")} lançamentos até ${formatDate(date)}, do mais antigo ao mais recente.`}
        </p>
      )}
      {error ? (
        <ErrorState error={error} onRetry={() => void refetch()} />
      ) : !lines ? (
        <StatementSkeleton />
      ) : lines.length === 0 ? (
        <Empty>
          <EmptyHeader>
            <EmptyTitle>
              {totalItems === 0
                ? `Nenhum lançamento até ${formatDate(date)}.`
                : `Nenhum lançamento na página ${page}.`}
            </EmptyTitle>
          </EmptyHeader>
          {totalItems !== 0 && (
            <EmptyContent>
              <Button onClick={() => onPageChange(1)}>
                Ir para a primeira página
              </Button>
            </EmptyContent>
          )}
        </Empty>
      ) : (
        <Lines lines={lines} />
      )}
    </div>
  )
}

function Pages({
  page,
  lastPage,
  onChange,
}: {
  page: number
  lastPage: number
  onChange: (page: number) => void
}) {
  const buttons = [
    { label: "Primeira", to: 1, disabled: page === 1 },
    { label: "Anterior", to: page - 1, disabled: page === 1 },
    { label: "Próxima", to: page + 1, disabled: page === lastPage },
    { label: "Última", to: lastPage, disabled: page === lastPage },
  ]

  return (
    <div className="flex flex-wrap items-center gap-2">
      <span role="status" className="text-muted-foreground tabular-nums">
        Página {page.toLocaleString("pt-BR")} de{" "}
        {lastPage.toLocaleString("pt-BR")}
      </span>
      <div className="flex flex-wrap gap-1">
        {buttons.map(({ label, to, disabled }) => (
          <Button
            key={label}
            variant="outline"
            disabled={disabled}
            focusableWhenDisabled
            onClick={() => onChange(to)}
          >
            {label}
          </Button>
        ))}
      </div>
    </div>
  )
}

function Lines({ lines }: { lines: AccountStatementLine[] }) {
  const isNarrow = useIsNarrow()

  return (
    <Table aria-label="Extrato">
      <Header />
      <TableBody>
        {lines.map((line, index) => (
          // An entry may have two lines on the same account, so its id alone does not tell them apart.
          <TableRow key={`${line.journalEntryId}/${index}`}>
            <TableCell className="tabular-nums">
              {formatDate(line.bookingDate)}
            </TableCell>
            <TableCell className="py-1 wrap-anywhere whitespace-normal">
              {line.description}
              {isNarrow && (
                <span className="block text-muted-foreground">
                  {sideLabels[line.side]}
                </span>
              )}
            </TableCell>
            {!isNarrow && <TableCell>{sideLabels[line.side]}</TableCell>}
            <TableCell className="text-right tabular-nums">
              {formatBRL(line.amount)}
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  )
}

function Header() {
  const isNarrow = useIsNarrow()

  return (
    <TableHeader>
      <TableRow>
        <TableHead>Data</TableHead>
        <TableHead>Descrição</TableHead>
        {!isNarrow && <TableHead>Lançamento</TableHead>}
        <TableHead className="text-right">Valor</TableHead>
      </TableRow>
    </TableHeader>
  )
}

function StatementSkeleton() {
  const isNarrow = useIsNarrow()

  return (
    <div aria-hidden="true">
      <Table>
        <Header />
        <TableBody>
          {Array.from({ length: 8 }, (_, index) => (
            <TableRow key={index}>
              <TableCell>
                <Skeleton className="h-4 w-20" />
              </TableCell>
              <TableCell>
                <Skeleton className="h-4 w-40 max-w-full" />
              </TableCell>
              {!isNarrow && (
                <TableCell>
                  <Skeleton className="h-4 w-14" />
                </TableCell>
              )}
              <TableCell>
                <Skeleton className="ml-auto h-4 w-20" />
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  )
}
