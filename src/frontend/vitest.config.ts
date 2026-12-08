import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: "./src/test/setup.ts",
    restoreMocks: true,
    // Each worker creates a jsdom runtime. Bound parallelism so large-core
    // workstations and shared runners do not starve lazy route imports.
    maxWorkers: 4,
    // Vitest's 5s default is a per-test budget, but on a full parallel run most of
    // that budget is spent before the test body starts: creating a jsdom environment
    // and running setup costs seconds per file when several workers compete for the
    // same machine. That produced exactly one intermittent failure -- App.test.tsx's
    // session-error case timing out at 5000ms in a full run while passing in
    // isolation and in repeated full runs. The assertions are unchanged; only the
    // headroom for a contended environment is. A test that genuinely hangs still
    // fails, just 15 seconds later.
    testTimeout: 15_000
  }
});
