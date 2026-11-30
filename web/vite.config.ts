import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      "/api": "http://localhost:5099",
      "/auth": "http://localhost:5099",
    },
  },
  test: {
    environment: "jsdom",
    pool: "forks",
    poolOptions: {
      forks: {
        // Let jsdom provide localStorage instead of Node's file-backed global.
        execArgv: ["--no-experimental-webstorage"],
      },
    },
    globals: true,
    setupFiles: ["./src/test/setup.ts"],
  },
});
