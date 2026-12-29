import type { CatalogCategoryDto, StoreBrandDto } from '@/api/contracts';

const Storefront_NAVIGATION_ROOTS: CatalogCategoryDto[] = [
  ['featured', 'Featured', 'المميزة'],
  ['new-arrivals', 'New Arrivals', 'وصل حديثاً'],
  ['best-sellers', 'Best Sellers', 'الأكثر مبيعاً'],
  ['deals', 'Deals', 'العروض'],
  ['clothing', 'Clothing', 'الملابس'],
  ['accessories', 'Accessories', 'الإكسسوارات'],
  ['home-living', 'Home & Living', 'المنزل والمعيشة'],
  ['electronics', 'Electronics', 'الإلكترونيات'],
  ['beauty-care', 'Beauty & Care', 'الجمال والعناية'],
  ['sports', 'Sports', 'الرياضة'],
  ['gifts', 'Gifts', 'الهدايا'],
].map(([slug, name, nameAr], index) => ({
  id: slug,
  slug,
  name,
  nameAr,
  sortOrder: index,
  parentCategoryId: null,
  imageUrl: null,
  productCount: 0,
}));

const Storefront_NAVIGATION_CHILDREN: CatalogCategoryDto[] = [
  ['tops', 'Tops', 'قمصان وبلوزات', 'clothing'],
  ['outerwear', 'Outerwear', 'معاطف وجاكيتات', 'clothing'],
  ['footwear', 'Footwear', 'أحذية', 'clothing'],
  ['bags', 'Bags', 'حقائب', 'accessories'],
  ['watches', 'Watches', 'ساعات', 'accessories'],
  ['jewelry', 'Jewelry', 'مجوهرات', 'accessories'],
  ['kitchen', 'Kitchen', 'المطبخ', 'home-living'],
  ['decor', 'Decor', 'ديكور', 'home-living'],
  ['lighting', 'Lighting', 'إضاءة', 'home-living'],
  ['audio', 'Audio', 'الصوتيات', 'electronics'],
  ['gadgets', 'Gadgets', 'أجهزة ذكية', 'electronics'],
  ['gift-sets', 'Gift Sets', 'مجموعات هدايا', 'gifts'],
].map(([slug, name, nameAr, parentCategoryId], index) => ({
  id: slug,
  slug,
  name,
  nameAr,
  sortOrder: index,
  parentCategoryId: Storefront_NAVIGATION_ROOTS.find(category => category.slug === parentCategoryId)?.id ?? parentCategoryId,
  imageUrl: null,
  productCount: 0,
}));

const Storefront_POPULAR_BRANDS: StoreBrandDto[] = [];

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
