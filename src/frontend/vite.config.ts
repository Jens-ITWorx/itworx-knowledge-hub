import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

const developmentApiTarget = process.env.KNOWLEDGE_HUB_DEV_API_TARGET ?? "http://localhost:5240";

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      "/api": developmentApiTarget,
      "/health": developmentApiTarget
    }
  },
  build: {
    sourcemap: false,
    outDir: "dist",
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [
            {
              name: "editor-runtime",
              test: /node_modules[\\/](?:@codemirror|@lezer|@uiw)[\\/]/,
              priority: 3,
              // CodeMirror's state/view classes cross package boundaries. Keeping
              // this lazy runtime atomic avoids class initialization cycles after a
              // direct editor deep link while still excluding it from the shell.
              includeDependenciesRecursively: true
            },
            {
              name: "data-table-runtime",
              test: /node_modules[\\/]@tanstack[\\/]/,
              priority: 2,
              includeDependenciesRecursively: false
            }
          ]
        }
      }
    }
  }
});
