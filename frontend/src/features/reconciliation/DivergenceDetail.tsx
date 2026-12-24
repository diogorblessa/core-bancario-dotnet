import type { ReactNode, Ref } from "react"
import { CopyButton } from "@/components/CopyButton"
import { Skeleton } from "@/components/ui/skeleton"
import { formatAmount, formatBRL, formatDate } from "@/lib/format"
import { explainDivergence } from "./explainDivergence"
import { StatusBadge } from "./StatusBadge"
import type { ReconciliationItem } from "./useReconciliation"

const shortId = (id: string) => `${id.slice(0, 8)}…${id.slice(-4)}`

/** What there is to know about one item, in the side panel or on its own screen. */
export function DivergenceDetail({
  item,
  headingRef,
}: {
  item: ReconciliationItem
  headingRef?: Ref<HTMLHeadingElement>
}) {
  return (
    <section
      aria-label="Detalhe do item"
      className="flex flex-col items-start gap-4"
    >
      <div className="flex flex-col items-start gap-2">
        <StatusBadge status={item.status} />
        <h2
          ref={headingRef}
          tabIndex={-1}
          className="font-mono text-base font-semibold break-all outline-none"
        >
          {item.externalReference}
        </h2>
        <p>{explainDivergence(item)}</p>
      </div>

      <dl className="grid w-full grid-cols-[auto_1fr] gap-x-4 gap-y-2">
        <Field term="Data contábil">{formatDate(item.date)}</Field>
        <Field term="Razão">{formatAmount(item.ledgerAmount)}</Field>
        <Field term="Extrato">{formatAmount(item.statementAmount)}</Field>
        <Field term="Diferença">
          {formatBRL(item.difference, { signed: true })}
        </Field>
        <Field term="Lançamento">
          {item.journalEntryId ? (
            <span className="inline-flex flex-wrap items-center justify-end gap-2">
              <span className="font-mono text-[13px]">
                {shortId(item.journalEntryId)}
              </span>
              <CopyButton
                value={item.journalEntryId}
                label="Copiar"
                name="Copiar lançamento"
              />
            </span>
          ) : (
            "não consta"
          )}
        </Field>
      </dl>

      <CopyButton value={item.externalReference} label="Copiar referência" />
    </section>
  )
}

export function DivergenceDetailSkeleton() {
  return (
    <div aria-hidden="true" className="flex flex-col gap-4">
      <Skeleton className="h-5 w-28" />
      <Skeleton className="h-5 w-40" />
      <Skeleton className="h-10 w-full" />
      <Skeleton className="h-32 w-full" />
    </div>
  )
}

function Field({ term, children }: { term: string; children: ReactNode }) {
  return (
    <>
      <dt className="text-muted-foreground">{term}</dt>
      <dd className="text-right tabular-nums">{children}</dd>
    </>
  )
}
