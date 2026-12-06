import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  // Builds a self-contained server into .next/standalone, so the office server needs
  // only Node.js - no pnpm, source code or node_modules (see deploy/build-release.ps1).
  output: "standalone",
};

export default nextConfig;
