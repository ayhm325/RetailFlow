import { describe, expect, it } from 'vitest';
import {
  Baby,
  BatteryCharging,
  BookOpen,
  CarFront,
  CircuitBoard,
  Cpu,
  Dumbbell,
  Footprints,
  Gem,
  HardDrive,
  Headphones,
  House,
  Laptop,
  Monitor,
  Package,
  PawPrint,
  Shirt,
  ShoppingBasket,
  Sparkles,
  Wifi,
} from 'lucide-react';
import { getCategoryIcon } from './category-icon';

describe('getCategoryIcon', () => {
  it('recognizes common general-retail categories in English', () => {
    expect(getCategoryIcon('Clothing', 'clothing')).toBe(Shirt);
    expect(getCategoryIcon('Footwear', 'footwear')).toBe(Footprints);
    expect(getCategoryIcon('Groceries', 'groceries')).toBe(ShoppingBasket);
    expect(getCategoryIcon('Home & Living', 'home-living')).toBe(House);
    expect(getCategoryIcon('Beauty & Skincare', 'beauty-skincare')).toBe(Sparkles);
    expect(getCategoryIcon('Toys & Baby', 'toys-baby')).toBe(Baby);
    expect(getCategoryIcon('Sports & Fitness', 'sports-fitness')).toBe(Dumbbell);
    expect(getCategoryIcon('Books & Stationery', 'books-stationery')).toBe(BookOpen);
    expect(getCategoryIcon('Jewelry', 'jewelry')).toBe(Gem);
    expect(getCategoryIcon('Automotive', 'automotive')).toBe(CarFront);
    expect(getCategoryIcon('Pet Supplies', 'pet-supplies')).toBe(PawPrint);
  });

  it('continues to recognize common English PC and laptop categories', () => {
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
    expect(getCategoryIcon('ملابس رجالية', 'mens-clothing')).toBe(Shirt);
    expect(getCategoryIcon('أحذية', 'shoes')).toBe(Footprints);
    expect(getCategoryIcon('مواد غذائية', 'groceries')).toBe(ShoppingBasket);
  });

  it('falls back to a neutral icon for unknown categories', () => {
    expect(getCategoryIcon('Special Offers', 'special-offers')).toBe(Package);
  });
});
