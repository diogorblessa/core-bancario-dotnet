import { vi } from "vitest"

/** jsdom has no matchMedia. Every query answers the same: whether the window is narrow. */
export function stubWidth(isNarrow: boolean) {
  vi.stubGlobal("matchMedia", () => ({
    matches: isNarrow,
    addEventListener: () => {},
    removeEventListener: () => {},
  }))
}
