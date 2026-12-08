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
              // React is a dependency of @uiw/react-codemirror. Without its own group,
              // the editor group below pulls it in recursively, and the shell (which
              // needs React) then has to download the whole editor even to read a page.
              name: "react-runtime",
              test: /node_modules[\\/](?:react|react-dom|scheduler)[\\/]/,
              priority: 4
            },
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
