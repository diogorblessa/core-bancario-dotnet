const timeZone = "America/Sao_Paulo"

const brl = { style: "currency", currency: "BRL" } as const

// "negative" and "exceptZero" also drop the sign of a zero.
const unsignedBRL = new Intl.NumberFormat("pt-BR", {
  ...brl,
  signDisplay: "negative",
})
const signedBRL = new Intl.NumberFormat("pt-BR", {
  ...brl,
  signDisplay: "exceptZero",
})

const dateInSaoPaulo = new Intl.DateTimeFormat("pt-BR", {
  timeZone,
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
})
const timeInSaoPaulo = new Intl.DateTimeFormat("pt-BR", {
  timeZone,
  hour: "2-digit",
  minute: "2-digit",
})

/** Formats an amount the API has already computed. The minus is U+2212, as wide as the plus in tabular figures. */
export function formatBRL(
  value: number,
  { signed = false }: { signed?: boolean } = {}
): string {
  return (signed ? signedBRL : unsignedBRL).format(value).replace("-", "\u2212")
}

/** An amount that one of the sides may not have. */
export const formatAmount = (value: number | null) =>
  value === null ? "—" : formatBRL(value)

/** A date without a time ("2026-11-20") has no time zone, so it never goes through Date. */
export function formatDate(isoDate: string): string {
  const [year, month, day] = isoDate.split("-")
  return `${day}/${month}/${year}`
}

export function formatDateTime(iso: string): string {
  const date = new Date(iso)
  return `${dateInSaoPaulo.format(date)} às ${timeInSaoPaulo.format(date)}`
}

const monthInWords = new Intl.DateTimeFormat("pt-BR", {
  timeZone: "UTC",
  month: "long",
  year: "numeric",
})

/** "2026-01" as "janeiro de 2026". */
export const formatMonth = (period: string) =>
  monthInWords.format(new Date(`${period}-01T00:00:00Z`))

const sizeIn = (
  unit: "byte" | "kilobyte" | "megabyte",
  unitDisplay: "long" | "short"
) =>
  new Intl.NumberFormat("pt-BR", {
    style: "unit",
    unit,
    unitDisplay,
    maximumFractionDigits: 1,
  })
const sizeInBytes = sizeIn("byte", "long")
const sizeInKilobytes = sizeIn("kilobyte", "short")
const sizeInMegabytes = sizeIn("megabyte", "short")

/** The size of a file, as a file manager shows it. */
export function formatFileSize(bytes: number): string {
  if (bytes < 1000) {
    return sizeInBytes.format(bytes)
  }
  // From here on, kilobytes would round up to "1.000 kB".
  return bytes < 999_950
    ? sizeInKilobytes.format(bytes / 1000)
    : sizeInMegabytes.format(bytes / 1_000_000)
}
