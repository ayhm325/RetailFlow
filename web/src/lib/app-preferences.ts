import { createContext, useContext } from 'react';

export type AppLang = 'ar' | 'en';
export type AppDensity = 'sculpted' | 'editorial';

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
