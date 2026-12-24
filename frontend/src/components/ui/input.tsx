import * as React from "react"
import { Input as InputPrimitive } from "@base-ui/react/input"
import { cn } from "cn"

function Input({ className, ...props }: React.ComponentProps<"input">) {
  return (
    <InputPrimitive
      data-slot="input"
      className={cn(
        "h-8 min-w-0 rounded-md border border-input bg-background px-2 text-sm",
        className
      )}
      {...props}
    />
  )
}

export { Input }
