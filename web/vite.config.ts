import path from "node:path";
import { readFileSync } from "node:fs";
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig, type Plugin } from "vite";

const localAppData = process.env.LOCALAPPDATA;

if (!localAppData) {
  throw new Error(
    "LOCALAPPDATA is not defined; cannot load RetailFlow development certificate.",
  );
}

const certificateDirectory = path.join(localAppData, "RetailFlow", "certs");

const localHttpsOptions = {
  cert: readFileSync(path.join(certificateDirectory, "localhost.pem")),
  key: readFileSync(path.join(certificateDirectory, "localhost.key")),
};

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

export default defineConfig({
  plugins: [react(), tailwindcss(), recoveryReferrerPolicyPlugin()],

  resolve: {
    alias: {
      "@": path.resolve(import.meta.dirname, "./src"),
    },
  },

  server: {
    host: "127.0.0.1",
    port: 5173,
    strictPort: true,

    // Local HTTPS: use the trusted ASP.NET Core development certificate.
    https: localHttpsOptions,

    proxy: {
      "/api": {
        target: process.env.RETAILFLOW_API_ORIGIN ?? "https://localhost:56062",

        // Preserve the browser's Host and Origin information.
        changeOrigin: false,
      },
    },
  },
});
