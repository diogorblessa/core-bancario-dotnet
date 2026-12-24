import { useEffect, type ReactNode } from "react"

/** The title of a screen, on the page and on the browser tab. `header` goes beside it. */
export function Page({
  title,
  header,
  children,
}: {
  title: string
  header?: ReactNode
  children: ReactNode
}) {
  useEffect(() => {
    document.title = `${title} · Core Bancário`
  }, [title])

  return (
    <>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
        <h1 className="text-xl font-semibold">{title}</h1>
        {header}
      </div>
      {children}
    </>
  )
}
