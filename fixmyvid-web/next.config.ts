import type { NextConfig } from "next";

const localDashboard = process.env.FIXMYVID_LOCAL_DASHBOARD === "1";

const nextConfig: NextConfig = {
  // The same React UI has two build targets: a normal web build for the
  // future public site and a static, loopback-only dashboard bundled with
  // Fix My Vid Local. The local build never needs a Node server at runtime.
  output: "export",
  trailingSlash: true,
  ...(localDashboard
    ? {
        basePath: "/app",
        assetPrefix: "/app",
      }
    : {}),
};

export default nextConfig;
