import { ChevronLeftIcon, ChevronRightIcon } from "lucide-react"
import { useEffect, useRef, useState } from "react"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { addDays, isDate } from "@/lib/dates"

/** While a date is typed, every key makes another complete date. This is how long to wait for the next key. */
const typingPauseMs = 400

/** `max` is the last day that can be asked for, when there is one. */
export function DateNavigator({
  date,
  max,
  onChange,
}: {
  date: string
  max?: string
  onChange: (date: string) => void
}) {
  const inputRef = useRef<HTMLInputElement>(null)
  const [typed, setTyped] = useState<string | null>(null)

  // Not a controlled field: while the date is being typed it holds dates that do not count, and React would undo them.
  useEffect(() => {
    if (inputRef.current!.value !== date) {
      inputRef.current!.value = date
    }
  }, [date])

  useEffect(() => {
    if (typed !== null) {
      const timer = setTimeout(() => goTo(typed), typingPauseMs)
      return () => clearTimeout(timer)
    }
  })

  function goTo(newDate: string) {
    setTyped(null)
    onChange(newDate)
  }

  return (
    <div className="flex items-center gap-1">
      <Button
        variant="outline"
        size="icon"
        aria-label="Dia anterior"
        onClick={() => goTo(addDays(date, -1))}
      >
        <ChevronLeftIcon />
      </Button>
      <Input
        ref={inputRef}
        type="date"
        max={max}
        aria-label="Data"
        className="tabular-nums"
        defaultValue={date}
        onChange={({ target }) =>
          setTyped(isDate(target.value) ? target.value : null)
        }
      />
      <Button
        variant="outline"
        size="icon"
        aria-label="Próximo dia"
        disabled={max !== undefined && date >= max}
        focusableWhenDisabled
        onClick={() => goTo(addDays(date, 1))}
      >
        <ChevronRightIcon />
      </Button>
    </div>
  )
}
