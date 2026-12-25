import { useEffect, useState } from "react"
import { Link } from "react-router"
import { ErrorState } from "@/components/ErrorState"
import { Badge } from "@/components/ui/badge"
import { Empty, EmptyHeader, EmptyTitle } from "@/components/ui/empty"
import { Input } from "@/components/ui/input"
import { Skeleton } from "@/components/ui/skeleton"
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table"
import { useCustomers } from "./useCustomers"

const typingPauseMs = 300
const minLength = 2

/** Whether the text is enough to search. While it is, the results take the place of the account. */
export const isSearch = (text: string) => text.trim().length >= minLength

export function CustomerSearch({
  text,
  onTextChange,
  linkTo,
}: {
  text: string
  onTextChange: (text: string) => void
  linkTo: (customerId: string) => string
}) {
  const typed = text.trim()
  const [settled, setSettled] = useState(typed)

  useEffect(() => {
    const timer = setTimeout(() => setSettled(typed), typingPauseMs)
    return () => clearTimeout(timer)
  }, [typed])

  return (
    <search className="flex flex-col gap-4">
      <div className="flex flex-col gap-1">
        <label htmlFor="cliente" className="font-semibold">
          Cliente
        </label>
        <Input
          id="cliente"
          type="search"
          autoComplete="off"
          aria-describedby="cliente-ajuda"
          className="w-full max-w-sm [&::-webkit-search-cancel-button]:grayscale"
          value={text}
          onChange={({ target }) => onTextChange(target.value)}
        />
        <p id="cliente-ajuda" className="text-muted-foreground">
          Digite ao menos {minLength} letras do nome. A busca não aceita CPF.
        </p>
      </div>
      {isSearch(typed) && isSearch(settled) && (
        <Results search={settled} linkTo={linkTo} />
      )}
    </search>
  )
}

function Results({
  search,
  linkTo,
}: {
  search: string
  linkTo: (customerId: string) => string
}) {
  const { data, error, isPlaceholderData, refetch } = useCustomers(search)

  if (error && !data) {
    return <ErrorState error={error} onRetry={() => void refetch()} />
  }

  const nobody = `Nenhum cliente com “${search}” no nome.`
  let status = ""
  if (data && !isPlaceholderData) {
    status =
      data.totalItems === 0
        ? nobody
        : data.totalItems === 1
          ? "1 cliente encontrado"
          : `${data.totalItems.toLocaleString("pt-BR")} clientes encontrados`
  }

  return (
    <>
      <p role="status" className="sr-only">
        {status}
      </p>
      {!data ? (
        <ResultsSkeleton />
      ) : data.items.length === 0 ? (
        <Empty>
          <EmptyHeader>
            <EmptyTitle className="break-all">{nobody}</EmptyTitle>
          </EmptyHeader>
        </Empty>
      ) : (
        <div>
          <Table aria-label="Clientes encontrados">
            <Header />
            <TableBody>
              {data.items.map((customer) => (
                <TableRow key={customer.customerId}>
                  <TableCell className="py-1 whitespace-normal">
                    <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
                      <Link
                        to={linkTo(customer.customerId)}
                        state={{ chosen: true }}
                        className="wrap-anywhere text-primary underline"
                      >
                        {customer.name}
                      </Link>
                      <ClosedBadge status={customer.accountStatus} />
                    </span>
                  </TableCell>
                  <TableCell className="tabular-nums">
                    {customer.document}
                  </TableCell>
                  <TableCell className="font-mono text-[13px]">
                    {customer.accountCode}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
          {data.totalItems > data.items.length && (
            <p className="p-2 text-muted-foreground">
              Mostrando {data.items.length} de{" "}
              {data.totalItems.toLocaleString("pt-BR")} clientes. Digite mais do
              nome para achar os outros.
            </p>
          )}
        </div>
      )}
    </>
  )
}

export const ClosedBadge = ({ status }: { status: "Active" | "Closed" }) =>
  status === "Closed" && <Badge variant="warning">Conta encerrada</Badge>

function Header() {
  return (
    <TableHeader>
      <TableRow>
        <TableHead>Nome</TableHead>
        <TableHead>CPF</TableHead>
        <TableHead>Conta</TableHead>
      </TableRow>
    </TableHeader>
  )
}

function ResultsSkeleton() {
  return (
    <div aria-hidden="true">
      <Table>
        <Header />
        <TableBody>
          {Array.from({ length: 4 }, (_, index) => (
            <TableRow key={index}>
              <TableCell>
                <Skeleton className="h-4 w-32" />
              </TableCell>
              <TableCell>
                <Skeleton className="h-4 w-24" />
              </TableCell>
              <TableCell>
                <Skeleton className="h-4 w-24" />
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  )
}
