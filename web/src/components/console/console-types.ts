import type { LucideIcon } from 'lucide-react';

export type ConsoleTone = 'neutral' | 'info' | 'success' | 'warning' | 'danger';

export interface ConsoleNavItem {
  id: string;
  label: string;
  icon: LucideIcon;
  /** Optional counter shown next to the label (e.g. pending approvals). */
  badge?: number | string;
  badgeTone?: ConsoleTone;
}

export interface ConsoleNavGroup {
  id: string;
  label?: string;
  items: ConsoleNavItem[];
}

export interface ConsoleAccountMenuItem {
  id: string;
  label: string;
  icon?: LucideIcon;
  onSelect: () => void;
  destructive?: boolean;
  disabled?: boolean;
}
