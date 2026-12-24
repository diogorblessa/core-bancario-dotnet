import { useEffect, useState } from "react"
import { Button } from "@/components/ui/button"

/** `name` completes the label for the screen reader when the text alone does not say what is copied. */
export function CopyButton({
  value,
  label,
  name,
}: {
  value: string
  label: string
  name?: string
}) {
  const [feedback, setFeedback] = useState<string | null>(null)

  useEffect(() => {
    if (feedback) {
      const timer = setTimeout(() => setFeedback(null), 2000)
      return () => clearTimeout(timer)
    }
  }, [feedback])

  async function copy() {
    try {
      await navigator.clipboard.writeText(value)
      setFeedback("Copiado")
    } catch {
      // The browser may refuse the clipboard, for example outside https.
      setFeedback("Não foi possível copiar")
    }
  }

  return (
    <Button
      variant="outline"
      size="xs"
      aria-label={feedback ? undefined : name}
      onClick={() => void copy()}
    >
      <span aria-live="polite">{feedback ?? label}</span>
    </Button>
  )
}
