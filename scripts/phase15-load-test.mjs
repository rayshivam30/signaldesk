import { performance } from "node:perf_hooks";

function option(name, fallback) {
  const prefix = `--${name}=`;
  const value = process.argv.find((argument) => argument.startsWith(prefix));
  return value ? value.slice(prefix.length) : fallback;
}

const target = new URL(option("url", "http://localhost:5141/"));
const durationSeconds = Number(option("duration", "15"));
const concurrency = Number(option("concurrency", "8"));
const timeoutMs = Number(option("timeout-ms", "5000"));
const isLoopback = ["localhost", "127.0.0.1", "::1"].includes(target.hostname);

if (!isLoopback && !process.argv.includes("--allow-remote")) {
  throw new Error("Remote targets require --allow-remote. Run load tests against staging only.");
}
if (!Number.isInteger(durationSeconds) || durationSeconds < 1 || durationSeconds > 120) {
  throw new Error("--duration must be an integer from 1 to 120 seconds.");
}
if (!Number.isInteger(concurrency) || concurrency < 1 || concurrency > 200) {
  throw new Error("--concurrency must be an integer from 1 to 200.");
}
if (!Number.isInteger(timeoutMs) || timeoutMs < 100 || timeoutMs > 30_000) {
  throw new Error("--timeout-ms must be an integer from 100 to 30000.");
}

const deadline = performance.now() + durationSeconds * 1000;
const latencies = [];
const statusCounts = new Map();
let requestErrors = 0;
const errorMessages = new Map();

async function worker() {
  while (performance.now() < deadline) {
    const started = performance.now();
    try {
      const response = await fetch(target, { signal: AbortSignal.timeout(timeoutMs) });
      await response.arrayBuffer();
      latencies.push(performance.now() - started);
      statusCounts.set(response.status, (statusCounts.get(response.status) ?? 0) + 1);
    } catch (error) {
      requestErrors++;
      const message = error instanceof Error ? `${error.name}: ${error.message}` : String(error);
      errorMessages.set(message, (errorMessages.get(message) ?? 0) + 1);
      latencies.push(performance.now() - started);
      statusCounts.set("error", (statusCounts.get("error") ?? 0) + 1);
    }
  }
}

const testStarted = performance.now();
await Promise.all(Array.from({ length: concurrency }, () => worker()));
const elapsedSeconds = (performance.now() - testStarted) / 1000;
latencies.sort((left, right) => left - right);
const percentile = (fraction) =>
  latencies.length ? latencies[Math.min(Math.ceil(latencies.length * fraction) - 1, latencies.length - 1)] : null;
const summary = {
  url: target.origin + target.pathname,
  elapsedSeconds: Number(elapsedSeconds.toFixed(2)),
  concurrency,
  requests: latencies.length,
  requestsPerSecond: Number((latencies.length / elapsedSeconds).toFixed(2)),
  latencyMs: {
    p50: percentile(0.5) === null ? null : Number(percentile(0.5).toFixed(2)),
    p95: percentile(0.95) === null ? null : Number(percentile(0.95).toFixed(2)),
    max: latencies.length ? Number(latencies.at(-1).toFixed(2)) : null,
  },
  statusCounts: Object.fromEntries(statusCounts),
  requestErrors,
  errors: Object.fromEntries(errorMessages),
};
console.log(JSON.stringify(summary, null, 2));

if (latencies.length === 0 || requestErrors > 0 || [...statusCounts.keys()].some((status) => status < 200 || status >= 300)) {
  process.exitCode = 1;
}
