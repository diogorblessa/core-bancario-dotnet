import { useEffect, type ReactNode } from "react"

/** The title of a screen, on the page and on the browser tab. */
export function Page({
  title,
  children,
}: {
  title: string
  children: ReactNode
}) {
  useEffect(() => {
    document.title = `${title} · Core Bancário`
  }, [title])

  return (
    <>
      <h1 className="text-xl font-semibold">{title}</h1>
      {children}
    </>
  )
}
