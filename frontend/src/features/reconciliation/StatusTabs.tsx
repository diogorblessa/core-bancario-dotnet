import type { ReactNode } from "react"
import { NativeSelect } from "@/components/ui/native-select"
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs"
import { countInTab, formatCount, tabs, type Tab } from "./statusLabels"

/** Tabs with the counts of the whole date; below 640 px, a select with the same options. */
export function StatusTabs({
  tab,
  summary,
  isNarrow,
  onChange,
  children,
}: {
  tab: Tab
  summary: Record<string, number> | undefined
  isNarrow: boolean
  onChange: (tab: Tab) => void
  children: ReactNode
}) {
  const count = (of: Tab) =>
    summary ? formatCount(countInTab(summary, of)) : ""

  if (isNarrow) {
    return (
      <div className="flex flex-col gap-4">
        <label className="flex flex-col gap-1">
          <span className="text-muted-foreground">Mostrar</span>
          <NativeSelect
            className="w-full"
            value={tab}
            onChange={({ target }) => onChange(target.value as Tab)}
          >
            {tabs.map((option) => (
              <option key={option.tab} value={option.tab}>
                {option.label}
                {summary && ` (${count(option.tab)})`}
              </option>
            ))}
          </NativeSelect>
        </label>
        {children}
      </div>
    )
  }

  return (
    <Tabs value={tab} onValueChange={(value: Tab) => onChange(value)}>
      <TabsList aria-label="Filtrar por status" className="flex-wrap">
        {tabs.map((option) => (
          <TabsTrigger
            key={option.tab}
            value={option.tab}
            className="px-2 min-[900px]:px-3"
          >
            {option.label}
            <span className="text-xs font-medium text-muted-foreground tabular-nums">
              {count(option.tab)}
            </span>
          </TabsTrigger>
        ))}
      </TabsList>
      <TabsContent value={tab} tabIndex={-1}>
        {children}
      </TabsContent>
    </Tabs>
  )
}
