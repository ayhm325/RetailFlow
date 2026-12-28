import path from "node:path";
import { readFileSync } from "node:fs";
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig, type Plugin } from "vite";

/**
 * The local ASP.NET Core development certificate is a machine-specific
 * development asset. Resolve it only when starting Vite's dev server; config
 * consumers such as Vitest and production builds must not depend on it.
 */
function getLocalHttpsOptions() {
  const localAppData = process.env.LOCALAPPDATA;

  if (!localAppData) {
    throw new Error(
      "LOCALAPPDATA is not defined; cannot start the HTTPS development server without the RetailFlow development certificate.",
    );
  }

  const certificateDirectory = path.join(localAppData, "RetailFlow", "certs");

  return {
    cert: readFileSync(path.join(certificateDirectory, "localhost.pem")),
    key: readFileSync(path.join(certificateDirectory, "localhost.key")),
  };
}

export function isSensitiveRecoveryUrl(rawUrl: string | undefined): boolean {
  if (!rawUrl) return false;

  const pathname = rawUrl.split("?")[0].replace(/\/+$/, "").toLowerCase();

  if (
    pathname === "/platform/confirm-email" ||
    pathname === "/platform/reset-password"
  ) {
    return true;
  }

  return /^\/(?:s|stores)\/[^/]+\/(confirm-email|reset-password)$/.test(
    pathname,
  );
}

export function recoveryReferrerPolicyPlugin(): Plugin {
  const applyHeader = (
    req: { url?: string },
    res: { setHeader: (name: string, value: string) => void },
    next: () => void,
  ) => {
    if (isSensitiveRecoveryUrl(req.url)) {
      res.setHeader("Referrer-Policy", "no-referrer");
    } else {
      res.setHeader("Referrer-Policy", "strict-origin-when-cross-origin");
    }

    next();
  };

  return {
    name: "retailflow-recovery-referrer-policy",

    configureServer(server) {
      server.middlewares.use(applyHeader);
    },

    configurePreviewServer(server) {
      server.middlewares.use(applyHeader);
    },
  };
}

export default defineConfig(({ command, isPreview }) => ({
  plugins: [react(), tailwindcss(), recoveryReferrerPolicyPlugin()],

  resolve: {
    alias: {
      "@": path.resolve(import.meta.dirname, "./src"),
    },
  },

  build: {
    // Keep font assets as separate files so strict CSP (`font-src 'self'`) never
    // rejects small inlined `@fontsource` subsets as `data:` URIs.
    assetsInlineLimit(filePath) {
      if (/\.(woff2?|ttf|otf|eot)(\?.*)?$/i.test(filePath)) {
        return false;
      }
    },
  },

  server: {
    host: "127.0.0.1",
    port: 5173,
    strictPort: true,

    // Local HTTPS is a development-server concern, not a build/test dependency.
    // Only an explicit RETAILFLOW_VITE_DEV_HTTPS=false (e.g. isolated CI DEV harness)
    // bypasses the machine-specific local development certificate.
    https:
      command === "serve" &&
      !isPreview &&
      process.env.VITEST !== "true" &&
      process.env.RETAILFLOW_VITE_DEV_HTTPS !== "false"
        ? getLocalHttpsOptions()
        : undefined,

    proxy: {
      "/api": {
        target: process.env.RETAILFLOW_API_ORIGIN ?? "https://localhost:56062",

        // Preserve the browser's Host and Origin information.
        changeOrigin: false,
      },
    },
  },
}));
