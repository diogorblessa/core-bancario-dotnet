import { useState, type ReactNode } from "react"
import { useLocation, useNavigate, useSearchParams } from "react-router"
import { ApiError } from "@/api/apiError"
import { Page } from "@/app/Page"
import { DateNavigator } from "@/components/DateNavigator"
import { ErrorState } from "@/components/ErrorState"
import { Button } from "@/components/ui/button"
import { Empty, EmptyHeader, EmptyTitle } from "@/components/ui/empty"
import { useMediaQuery } from "@/hooks/useMediaQuery"
import { formatDate, formatDateTime } from "@/lib/format"
import { DetailScreen } from "./DetailScreen"
import { DivergenceDetail, DivergenceDetailSkeleton } from "./DivergenceDetail"
import {
  ReconciliationTable,
  ReconciliationTableSkeleton,
} from "./ReconciliationTable"
import {
  parseReconciliationUrl,
  toSearchParams,
  type ReconciliationUrlState,
} from "./reconciliationUrl"
import {
  countInTab,
  formatCount,
  itemsInTab,
  tabLabel,
  tabOf,
  type Tab,
} from "./statusLabels"
import { StatusTabs } from "./StatusTabs"
import {
  usePeriod,
  useReconciliation,
  type ReconciliationItem,
} from "./useReconciliation"

/** In the history entry of an item opened from the list: the browser's Back goes to the list. */
type FromList = { fromList: true }

const pointAt = (item: ReconciliationItem) => ({
  ref: item.externalReference,
  pos: item.position,
})

export function ReconciliationPage() {
  const [now] = useState(() => new Date())
  const [search, setSearch] = useSearchParams()
  const navigate = useNavigate()
  const location = useLocation()
  const isNarrow = useMediaQuery("(width < 40rem)")
  /** The last item seen on the narrow screen: its row gets the focus when the list comes back. */
  const [lastSeen, setLastSeen] = useState<ReconciliationItem | null>(null)

  const url = parseReconciliationUrl(search, now)
  const periodQuery = usePeriod(url.date)
  const period = periodQuery.data
  const list = useReconciliation(url)
  const elsewhere = useReconciliation({
    ...url,
    tab: "todos",
    enabled: list.isMissing && url.tab !== "todos",
  })
  const { view, items } = list

  const go = (
    change: Partial<ReconciliationUrlState>,
    options?: { replace?: boolean; state?: unknown }
  ) => setSearch(toSearchParams({ ...url, ...change }), options)

  function changeList(change: { date: string } | { tab: Tab }) {
    setLastSeen(null)
    go({ ...change, ref: null, pos: null })
  }

  // Going through the items does not fill the history.
  function moveTo(item: ReconciliationItem) {
    setLastSeen(item)
    go(pointAt(item), { replace: true, state: location.state })
  }

  function retry() {
    void list.refetch()
    if (periodQuery.isError) {
      void periodQuery.refetch()
    }
  }

  function openScreen(item: ReconciliationItem) {
    setLastSeen(item)
    go(pointAt(item), { state: { fromList: true } satisfies FromList })
  }

  function backToList() {
    if ((location.state as FromList | null)?.fromList) {
      void navigate(-1)
    } else {
      setLastSeen(items![list.index])
      go({ ref: null, pos: null }, { replace: true })
    }
  }

  if (isNarrow && url.ref !== null && !list.isMissing && !list.error) {
    return (
      <Page title="Conciliação">
        {view && items && list.index >= 0 ? (
          <DetailScreen
            items={items}
            index={list.index}
            total={view.totalItems}
            onMove={moveTo}
            onBack={backToList}
          />
        ) : (
          <DivergenceDetailSkeleton />
        )}
      </Page>
    )
  }

  // Side by side, the panel always shows an item: the first one, until another is chosen.
  const selectedIndex =
    url.ref === null && !isNarrow && items?.length ? 0 : list.index
  const selected = items?.[selectedIndex]
  const hasNoStatement =
    list.error instanceof ApiError && list.error.code === "statement.not_found"

  let status = ""
  let content: ReactNode
  if (hasNoStatement) {
    status = `Nenhum extrato recebido para ${formatDate(url.date)}.`
    content = <Nothing>{status}</Nothing>
  } else if (list.error) {
    content = <ErrorState error={list.error} onRetry={retry} />
  } else if (!view || !items) {
    content = (
      <SideBySide panel={!isNarrow && <DivergenceDetailSkeleton />}>
        <ReconciliationTableSkeleton />
      </SideBySide>
    )
  } else {
    status = itemsInTab(view.totalItems, url.tab)
    content = (
      <>
        {list.isMissing && (
          <MissingItem
            reference={url.ref!}
            current={elsewhere.items?.[elsewhere.index]}
            isGone={url.tab === "todos" || elsewhere.isMissing}
            onOpen={(item) =>
              go(
                { tab: tabOf(item.status), ...pointAt(item) },
                { replace: true }
              )
            }
          />
        )}
        {items.length === 0 ? (
          <Nothing>{emptyMessage(url, view.summary)}</Nothing>
        ) : (
          <SideBySide
            panel={
              !isNarrow &&
              (selected ? (
                <DivergenceDetail
                  key={`${selected.externalReference}/${selected.position}`}
                  item={selected}
                />
              ) : (
                <p className="text-muted-foreground">
                  Escolha uma linha para ver o detalhe.
                </p>
              ))
            }
          >
            <ReconciliationTable
              items={items}
              selectedIndex={selectedIndex}
              initialFocusIndex={
                isNarrow && lastSeen
                  ? items.findIndex(
                      (item) =>
                        item.externalReference === lastSeen.externalReference &&
                        item.position === lastSeen.position
                    )
                  : -1
              }
              onMove={isNarrow ? undefined : moveTo}
              onOpen={isNarrow ? openScreen : moveTo}
            />
            <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 p-2 text-muted-foreground">
              <span className="tabular-nums">
                1–{formatCount(items.length)} de {formatCount(view.totalItems)}
              </span>
              {list.hasNextPageFailed && (
                <span role="alert" className="text-destructive">
                  Não foi possível carregar mais itens. Tente de novo.
                </span>
              )}
              {list.hasNextPage && (
                <Button
                  variant="outline"
                  disabled={list.isFetchingNextPage}
                  focusableWhenDisabled
                  onClick={() => void list.fetchNextPage()}
                >
                  Carregar mais
                </Button>
              )}
              <span className="hidden min-[900px]:inline">
                ↑ ↓ percorre as linhas · Tab entra no painel
              </span>
            </div>
          </SideBySide>
        )}
      </>
    )
  }

  return (
    <Page
      title="Conciliação"
      header={
        <>
          <DateNavigator
            date={url.date}
            onChange={(date) => changeList({ date })}
          />
          <p className="text-muted-foreground">
            {[
              view &&
                `Extrato recebido em ${formatDateTime(view.statementUploadedAt)}`,
              period &&
                `Período ${period.period} ${period.isClosed ? "fechado" : "aberto"}`,
            ]
              .filter(Boolean)
              .join(" · ")}
          </p>
        </>
      }
    >
      <p role="status" className="sr-only">
        {status}
      </p>
      {list.error ? (
        content
      ) : (
        <StatusTabs
          tab={url.tab}
          summary={view?.summary}
          isNarrow={isNarrow}
          onChange={(tab) => changeList({ tab })}
        >
          {content}
        </StatusTabs>
      )}
    </Page>
  )
}

/** The list and, from 640 px up, the panel, which stays in sight while the page scrolls. */
function SideBySide({
  panel,
  children,
}: {
  panel: ReactNode
  children: ReactNode
}) {
  return (
    <div className="flex">
      <div className="min-w-0 flex-1">{children}</div>
      {panel && (
        <div className="w-[300px] shrink-0 border-l min-[900px]:w-[360px]">
          <div className="sticky top-0 p-4">{panel}</div>
        </div>
      )}
    </div>
  )
}

function emptyMessage(
  { date, tab }: ReconciliationUrlState,
  summary: Record<string, number>
) {
  const total = countInTab(summary, "todos")
  if (tab !== "divergencias" || total === 0) {
    return `Nenhum item em ${tabLabel(tab)} nesta data.`
  }
  const conclusion =
    total === 1
      ? "O único item está conciliado."
      : `Os ${formatCount(total)} itens estão conciliados.`
  return `Nenhuma divergência em ${formatDate(date)}. ${conclusion}`
}

function Nothing({ children }: { children: ReactNode }) {
  return (
    <Empty>
      <EmptyHeader>
        <EmptyTitle>{children}</EmptyTitle>
      </EmptyHeader>
    </Empty>
  )
}

/** The address points at an item that is not in this tab. Says nothing until the whole date has been searched. */
function MissingItem({
  reference,
  current,
  isGone,
  onOpen,
}: {
  reference: string
  current: ReconciliationItem | undefined
  isGone: boolean
  onOpen: (item: ReconciliationItem) => void
}) {
  if (!current && !isGone) {
    return null
  }

  return (
    <div
      role="alert"
      className="my-4 flex flex-wrap items-center gap-x-4 gap-y-2 bg-warning-surface p-2 text-warning"
    >
      {current ? (
        <>
          <span>
            O item {reference} agora está em {tabLabel(tabOf(current.status))}.
          </span>
          <Button variant="outline" onClick={() => onOpen(current)}>
            Ver o item
          </Button>
        </>
      ) : (
        `O item ${reference} não está mais nesta data. O extrato pode ter sido reenviado.`
      )}
    </div>
  )
}
