import { useMutation } from "@tanstack/react-query"
import { ApiError } from "@/api/apiError"
import { useApi } from "@/api/ApiProvider"
import { Page } from "@/app/Page"
import { useAuth } from "@/auth/AuthProvider"
import { hasRole } from "@/auth/roles"
import { CopyButton } from "@/components/CopyButton"
import { ErrorState } from "@/components/ErrorState"
import { Button } from "@/components/ui/button"
import {
  Empty,
  EmptyDescription,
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
import { formatDateTime, formatFileSize } from "@/lib/format"
import { downloadMessage } from "./downloadMessages"
import { downloadReport, type Report } from "./downloadReport"
import { useReports } from "./useReports"

/** Below 640 px there is no room for the size and the hash: they go under the date. */
const useIsNarrow = () => useMediaQuery("(width < 40rem)")

export function ReportsPage() {
  const { user } = useAuth()
  const { data: reports, error, refetch } = useReports()

  return (
    <Page title="Relatórios">
      {!reports ? (
        error ? (
          <ErrorState error={error} onRetry={() => void refetch()} />
        ) : (
          <ReportsSkeleton />
        )
      ) : reports.length === 0 ? (
        <Empty>
          <EmptyHeader>
            <EmptyTitle>Nenhum relatório gerado.</EmptyTitle>
            <EmptyDescription>
              O relatório de um mês é gerado depois que o período é fechado.
            </EmptyDescription>
          </EmptyHeader>
        </Empty>
      ) : (
        <ReportsTable
          reports={reports}
          canDownload={hasRole(user, "supervisor")}
        />
      )}
    </Page>
  )
}

function ReportsTable({
  reports,
  canDownload,
}: {
  reports: Report[]
  canDownload: boolean
}) {
  return (
    <Table aria-label="Relatórios">
      <Header canDownload={canDownload} />
      <TableBody>
        {reports.map((report) => (
          <ReportRow
            key={`${report.referenceMonth}/${report.fileName}`}
            report={report}
            canDownload={canDownload}
          />
        ))}
      </TableBody>
    </Table>
  )
}

function Header({ canDownload = false }: { canDownload?: boolean }) {
  const isNarrow = useIsNarrow()

  return (
    <TableHeader>
      <TableRow>
        <TableHead className="w-20 sm:w-40">
          {isNarrow ? "Mês" : "Mês de referência"}
        </TableHead>
        <TableHead className="sm:w-48">Gerado em</TableHead>
        {!isNarrow && (
          <>
            <TableHead className="w-24 text-right">Tamanho</TableHead>
            {/* Fixed, so the button stays near the file on a wide screen. */}
            <TableHead className={canDownload ? "w-52 pl-6" : "pl-6"}>
              SHA-256
            </TableHead>
          </>
        )}
        {canDownload && (
          <TableHead>
            <span className="sr-only">Ação</span>
          </TableHead>
        )}
      </TableRow>
    </TableHeader>
  )
}

function ReportRow({
  report,
  canDownload,
}: {
  report: Report
  canDownload: boolean
}) {
  const isNarrow = useIsNarrow()
  const { ledgerApi } = useApi()
  const { mutate, isPending, error } = useMutation({
    // The default holds the request while the browser is offline and sends it later, by itself.
    networkMode: "always",
    mutationFn: () => downloadReport(ledgerApi, report),
  })

  const generatedAt = formatDateTime(report.generatedAt)
  const name = `relatório de ${report.referenceMonth} gerado em ${generatedAt}`
  const hash = <Hash sha256={report.sha256} reportName={name} />

  return (
    <>
      <TableRow>
        <TableCell className="tabular-nums">{report.referenceMonth}</TableCell>
        <TableCell className="tabular-nums">
          {isNarrow ? (
            <div className="flex flex-col gap-1 py-2">
              <span>{generatedAt}</span>
              <span className="text-muted-foreground">
                {formatFileSize(report.size)}
              </span>
              {hash}
            </div>
          ) : (
            generatedAt
          )}
        </TableCell>
        {!isNarrow && (
          <>
            <TableCell className="text-right tabular-nums">
              {formatFileSize(report.size)}
            </TableCell>
            <TableCell className="pl-6">{hash}</TableCell>
          </>
        )}
        {canDownload && (
          <TableCell className="py-1">
            <Button
              variant="outline"
              disabled={isPending}
              focusableWhenDisabled
              aria-label={isPending ? undefined : `Baixar o ${name}`}
              onClick={() => mutate()}
            >
              {isPending ? "Baixando…" : "Baixar"}
            </Button>
          </TableCell>
        )}
      </TableRow>
      {error && (
        <TableRow>
          <TableCell
            colSpan={isNarrow ? 3 : 5}
            className="py-2 whitespace-normal"
          >
            <DownloadError error={error} />
          </TableCell>
        </TableRow>
      )}
    </>
  )
}

/** The first characters are enough to compare by eye. Copiar takes all of them. */
function Hash({
  sha256,
  reportName,
}: {
  sha256: string | null
  reportName: string
}) {
  return sha256 ? (
    <div className="flex items-center gap-2">
      <span className="font-mono text-[13px]">{sha256.slice(0, 8)}…</span>
      <CopyButton
        value={sha256}
        label="Copiar"
        name={`Copiar o SHA-256 do ${reportName}`}
      />
    </div>
  ) : (
    <span className="text-muted-foreground">não consta</span>
  )
}

function DownloadError({ error }: { error: Error }) {
  return (
    <div role="alert" className="flex flex-col gap-1">
      <p className="text-destructive">{downloadMessage(error)}</p>
      {error instanceof ApiError && error.traceId && (
        <p className="text-muted-foreground">
          Código de rastreio:{" "}
          <span className="font-mono text-[13px] break-all text-foreground">
            {error.traceId}
          </span>
        </p>
      )}
    </div>
  )
}

function ReportsSkeleton() {
  const columns = useIsNarrow() ? 2 : 4

  return (
    <div aria-hidden="true">
      <Table>
        <Header />
        <TableBody>
          {Array.from({ length: 8 }, (_, row) => (
            <TableRow key={row}>
              {Array.from({ length: columns }, (_, column) => (
                <TableCell key={column}>
                  <Skeleton className="h-4 w-16" />
                </TableCell>
              ))}
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  )
}
