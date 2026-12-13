import { describe, expect, it } from 'vitest';
import {
  BatteryCharging,
  CircuitBoard,
  Cpu,
  HardDrive,
  Headphones,
  Laptop,
  Monitor,
  Package,
  Wifi,
} from 'lucide-react';
import { getCategoryIcon } from './category-icon';

describe('getCategoryIcon', () => {
  it('recognizes common English PC and laptop categories', () => {
    expect(getCategoryIcon('Laptops', 'laptops')).toBe(Laptop);
    expect(getCategoryIcon('Processors', 'processors')).toBe(Cpu);
    expect(getCategoryIcon('PC Components', 'pc-components')).toBe(CircuitBoard);
    expect(getCategoryIcon('Storage', 'storage')).toBe(HardDrive);
    expect(getCategoryIcon('Monitors', 'monitors')).toBe(Monitor);
    expect(getCategoryIcon('Audio Headsets', 'headsets')).toBe(Headphones);
    expect(getCategoryIcon('Networking', 'networking')).toBe(Wifi);
  });

  it('recognizes Arabic category names', () => {
    expect(getCategoryIcon('لابتوبات', 'laptops')).toBe(Laptop);
    expect(getCategoryIcon('مزودات الطاقة', 'power-supplies')).toBe(BatteryCharging);
  });

  it('falls back to a neutral icon for unknown categories', () => {
    expect(getCategoryIcon('Special Offers', 'special-offers')).toBe(Package);
  });
});
