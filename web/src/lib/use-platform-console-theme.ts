import { useEffect } from 'react';
import '@fontsource/ibm-plex-sans-arabic/400.css';
import '@fontsource/ibm-plex-sans-arabic/500.css';
import '@fontsource/ibm-plex-sans-arabic/600.css';
import '@fontsource/ibm-plex-sans-arabic/700.css';

/**
 * Applies the Platform Console theme (html[data-console="platform"]) while the
 * calling page is mounted. Scoping on <html> also themes Radix portals.
 */
export function usePlatformConsoleTheme() {
  useEffect(() => {
    const root = document.documentElement;
    root.dataset.console = 'platform';
    return () => {
      delete root.dataset.console;
    };
  }, []);
}
