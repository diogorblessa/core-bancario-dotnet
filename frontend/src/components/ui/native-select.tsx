import * as React from "react"
import { cn } from "cn"
import { ChevronDownIcon } from "lucide-react"

function NativeSelect({ className, ...props }: React.ComponentProps<"select">) {
  return (
    <div
      className={cn("relative w-fit", className)}
      data-slot="native-select-wrapper"
    >
      <select
        data-slot="native-select"
        className="h-8 w-full min-w-0 appearance-none rounded-md border border-input bg-background pr-8 pl-2 text-sm"
        {...props}
      />
      <ChevronDownIcon
        className="pointer-events-none absolute top-1/2 right-2 size-4 -translate-y-1/2 text-muted-foreground"
        aria-hidden="true"
        data-slot="native-select-icon"
      />
    </div>
  )
}

export { NativeSelect }
