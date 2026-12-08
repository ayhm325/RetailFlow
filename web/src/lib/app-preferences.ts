import { createContext, useContext } from 'react';

export type AppLang = 'ar' | 'en';
export type AppDensity = 'sculpted' | 'editorial';

export const LANG_STORAGE_KEY = 'retailflow.lang';

export function readPersistedLang(): AppLang {
  try {
    if (typeof window === 'undefined' || typeof window.localStorage === 'undefined') {
      return 'ar';
    }
    const stored = window.localStorage.getItem(LANG_STORAGE_KEY);
    return stored === 'en' || stored === 'ar' ? stored : 'ar';
  } catch {
    return 'ar';
  }
}

export interface AppPreferencesContextValue {
  lang: AppLang;
  isAr: boolean;
  locale: 'ar-JO' | 'en-US';
  density: AppDensity;
  toggleLang: () => void;
  toggleDensity: () => void;
}

export const AppPreferencesContext = createContext<AppPreferencesContextValue | null>(null);

export function useAppPreferences(): AppPreferencesContextValue {
  const ctx = useContext(AppPreferencesContext);
  if (!ctx) {
    throw new Error('useAppPreferences must be used within AppPreferencesProvider');
  }
  return ctx;
}
