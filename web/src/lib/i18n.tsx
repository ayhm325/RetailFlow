import { useEffect, useState, type ReactNode } from 'react';
import {
  AppPreferencesContext,
  LANG_STORAGE_KEY,
  readPersistedLang,
  type AppDensity,
  type AppLang,
} from './app-preferences';

export function AppPreferencesProvider({ children }: { children: ReactNode }) {
  const [lang, setLang] = useState<AppLang>(() => readPersistedLang());
  const [density, setDensity] = useState<AppDensity>('sculpted');

  useEffect(() => {
    document.documentElement.lang = lang;
    document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr';
    try {
      window.localStorage.setItem(LANG_STORAGE_KEY, lang);
    } catch {
      // Ignore storage access errors in restricted/private browsing modes.
    }
  }, [lang]);

  useEffect(() => {
    if (density === 'editorial') {
      document.documentElement.dataset.density = 'editorial';
    } else {
      delete document.documentElement.dataset.density;
    }
  }, [density]);

  return (
    <AppPreferencesContext.Provider
      value={{
        lang,
        isAr: lang === 'ar',
        locale: lang === 'ar' ? 'ar-JO' : 'en-US',
        density,
        toggleLang: () => setLang(l => (l === 'ar' ? 'en' : 'ar')),
        toggleDensity: () => setDensity(d => (d === 'sculpted' ? 'editorial' : 'sculpted')),
      }}
    >
      {children}
    </AppPreferencesContext.Provider>
  );
}
