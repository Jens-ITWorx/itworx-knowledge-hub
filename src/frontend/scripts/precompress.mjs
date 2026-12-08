// Writes Brotli (.br) and gzip (.gz) copies of the built, content-hashed assets, which
// the API serves to browsers that accept them (ADR-046,
// src/backend/ItWorx.KnowledgeHub.Api/Operations/StaticAssetDelivery.cs). Compressing at
// build time costs no CPU per request and allows the strongest settings.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import zlib from "node:zlib";

const compressible = new Set([".js", ".mjs", ".css", ".svg", ".json", ".map", ".txt", ".html"]);
const minimumBytes = 1024;

export function precompress(directory) {
  const written = [];
  for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
    const file = path.join(directory, entry.name);
    if (entry.isDirectory()) {
      written.push(...precompress(file));
      continue;
    }

    if (!compressible.has(path.extname(entry.name).toLowerCase())) continue;
    const source = fs.readFileSync(file);
    if (source.length < minimumBytes) continue;

    const brotli = zlib.brotliCompressSync(source, {
      params: {
        [zlib.constants.BROTLI_PARAM_QUALITY]: zlib.constants.BROTLI_MAX_QUALITY,
        [zlib.constants.BROTLI_PARAM_SIZE_HINT]: source.length,
        [zlib.constants.BROTLI_PARAM_MODE]: zlib.constants.BROTLI_MODE_TEXT
      }
    });
    const gzip = zlib.gzipSync(source, { level: zlib.constants.Z_BEST_COMPRESSION });
    // A copy that is not smaller is useless; the original is served instead.
    if (brotli.length < source.length) {
      fs.writeFileSync(`${file}.br`, brotli);
      written.push(`${file}.br`);
    }
    if (gzip.length < source.length) {
      fs.writeFileSync(`${file}.gz`, gzip);
      written.push(`${file}.gz`);
    }
  }
  return written;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const directory = path.resolve(process.argv[2] ?? "dist/assets");
  if (!fs.existsSync(directory)) {
    console.error(`precompress: ${directory} does not exist; run vite build first.`);
    process.exit(1);
  }
  const written = precompress(directory);
  console.log(`precompress: ${written.length} compressed copies written in ${path.relative(process.cwd(), directory) || "."}.`);
}
