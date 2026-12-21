import { StrictMode, Suspense, lazy } from 'react'
import { createRoot } from 'react-dom/client'
import { installVitePreloadRecovery } from './lib/vite-preload-recovery'
import { setNonce } from 'get-nonce'
import App from './app/App.tsx'
import './styles/index.css'

installVitePreloadRecovery()

const cspNonce = document.querySelector<HTMLMetaElement>('meta[name="csp-nonce"]')?.content
if (cspNonce) {
  setNonce(cspNonce)
} else if (import.meta.env.PROD) {
  throw new Error('Missing required CSP nonce meta tag (meta[name="csp-nonce"]) in production.')
}

const previewKind = import.meta.env.DEV
  ? new URLSearchParams(window.location.search).get('preview')
  : null

const DevPreview =
  previewKind === 'design-system'
    ? lazy(() => import('./app/DesignSystemPreview.tsx'))
    : previewKind === 'magic-bento'
      ? lazy(() => import('./app/MagicBentoPreview.tsx'))
      : null

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    {DevPreview ? (
      <Suspense fallback={null}>
        <DevPreview />
      </Suspense>
    ) : (
      <App />
    )}
  </StrictMode>,
)
