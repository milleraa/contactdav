import { defineConfig } from "@playwright/test";

export default defineConfig({
  testDir: ".",
  testMatch: "**/*.spec.ts",
  timeout: 60_000,
  fullyParallel: false,
  workers: 1,
  use: {
    baseURL: "http://localhost:5199",
    httpCredentials: { username: "e2e", password: "e2e-pass" },
    screenshot: "only-on-failure",
    trace: "retain-on-failure",
  },
  webServer: {
    command: "bash run-server.sh",
    url: "http://localhost:5199/healthz",
    reuseExistingServer: !process.env.CI,
    timeout: 240_000,
  },
  reporter: [["list"]],
});
