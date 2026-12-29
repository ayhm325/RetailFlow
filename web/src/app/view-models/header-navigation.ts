import type { CatalogCategoryDto, StoreBrandDto } from '@/api/contracts';

const Storefront_NAVIGATION_ROOTS: CatalogCategoryDto[] = [
  'gaming-pcs|Gaming PCs',
  'graphics-cards|Graphics Cards',
  'processors|Processors',
  'motherboards|Motherboards',
  'monitors|Monitors',
  'memory|Memory',
  'storage|Storage',
  'cpu-coolers|CPU Coolers',
  'power-supplies|Power Supplies',
  'pc-cases|PC Cases',
  'accessories|Accessories',
  'networking|Networking',
  'power-strips|Power Strips',
  'others|Others',
  'samsung-gift|samsung gift',
  'laptops|Laptops',
  'white-friday|White Friday',
  'phone-tablet-accessories|Phone & Tablet Accessories',
  'phones-tablets|Phones & Tablets',
].map((entry, index) => {
  const [slug, name] = entry.split('|');
  return { id: slug, slug, name, sortOrder: index, parentCategoryId: null, imageUrl: null, productCount: 0 };
});

const Storefront_NAVIGATION_CHILDREN: CatalogCategoryDto[] = [
  ['intel-motherboards', 'Intel Motherboards', 'motherboards'],
  ['amd-motherboards', 'AMD Motherboards', 'motherboards'],
  ['webcams', 'Webcams', 'accessories'],
  ['speakers', 'Speakers', 'accessories'],
  ['controllers', 'Controllers', 'accessories'],
  ['office-mice', 'Office Mice', 'accessories'],
  ['microphones', 'Microphones', 'accessories'],
  ['gaming-mice', 'Gaming Mice', 'accessories'],
  ['gaming-keyboards', 'Gaming Keyboards', 'accessories'],
  ['gaming-headsets', 'Gaming Headsets', 'accessories'],
  ['clip-on-microphones', 'Clip-On Microphones', 'phone-tablet-accessories'],
  ['other-accessories', 'Other Accessories', 'phone-tablet-accessories'],
  ['headphones-earbuds', 'Headphones & Earbuds', 'phone-tablet-accessories'],
  ['cases-covers', 'Cases & Covers', 'phone-tablet-accessories'],
  ['power-banks', 'Power Banks', 'phone-tablet-accessories'],
  ['chargers-cables', 'Chargers & Cables', 'phone-tablet-accessories'],
  ['used-phones', 'Used Phones', 'phones-tablets'],
  ['tablets', 'Tablets', 'phones-tablets'],
  ['mobile-phones', 'Mobile Phones', 'phones-tablets'],
].map(([slug, name, parentCategoryId], index) => ({
  id: slug,
  slug,
  name,
  sortOrder: index,
  parentCategoryId: Storefront_NAVIGATION_ROOTS.find(category => category.slug === parentCategoryId)?.id ?? parentCategoryId,
  imageUrl: null,
  productCount: 0,
}));

const Storefront_POPULAR_BRANDS: StoreBrandDto[] = [
  ['msi', 'MSI'],
  ['redragon', 'Redragon'],
  ['asus', 'ASUS'],
].map(([slug, name], index) => ({
  id: slug,
  slug,
  name,
  sortOrder: index,
  logoUrl: null,
  productCount: 0,
}));

export function getStorefrontNavigationFallback(): {
  rootCategories: CatalogCategoryDto[];
  allCategories: CatalogCategoryDto[];
  popularBrands: StoreBrandDto[];
} {
  return {
    rootCategories: Storefront_NAVIGATION_ROOTS,
    allCategories: [...Storefront_NAVIGATION_ROOTS, ...Storefront_NAVIGATION_CHILDREN],
    popularBrands: Storefront_POPULAR_BRANDS,
  };
}

export function getHeaderCategoryName(category: CatalogCategoryDto, isArabic: boolean): string {
  return isArabic ? category.nameAr?.trim() || category.name : category.name;
}
