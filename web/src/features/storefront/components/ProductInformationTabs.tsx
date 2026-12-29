import { CheckCircle2 } from 'lucide-react';
import type { CatalogProductDetailsDto } from '@/api/contracts';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';

type ProductInformationTabsProps = Pick<
  CatalogProductDetailsDto,
  'description' | 'features' | 'specificationGroups'
> & {
  isAr: boolean;
};

/**
 * Product information tabs for the public Storefront.
 * Uses the existing Radix-backed shared primitive for tab semantics,
 * focus management, keyboard navigation, and RTL direction handling.
 */
export function ProductInformationTabs({
  description,
  features,
  specificationGroups,
  isAr,
}: ProductInformationTabsProps) {
  return (
    <Tabs dir={isAr ? 'rtl' : 'ltr'} defaultValue="description" className="rf-product-info-tabs">
      <TabsList aria-label={isAr ? 'تفاصيل المنتج' : 'Product details'} className="rf-product-info-tabs__list">
        <TabsTrigger value="description" className="rf-product-info-tabs__trigger">
          {isAr ? 'الوصف والميزات' : 'Description & features'}
        </TabsTrigger>
        <TabsTrigger value="specifications" className="rf-product-info-tabs__trigger">
          {isAr ? 'المواصفات' : 'Specifications'}
        </TabsTrigger>
      </TabsList>

      <TabsContent value="description" className="rf-product-info-tabs__panel">
        <h2>{isAr ? 'نظرة عامة' : 'Overview'}</h2>
        <p dir="auto">
          {description?.trim() || (isAr
            ? 'لم تتم إضافة وصف لهذا المنتج بعد.'
            : 'A description has not been added for this product yet.')}
        </p>
        {features && features.length > 0 && (
          <ul className="rf-product-feature-list">
            {features.map((feature, index) => (
              <li key={`${index}-${feature}`}>
                <CheckCircle2 className="size-4" aria-hidden="true" />
                {feature}
              </li>
            ))}
          </ul>
        )}
      </TabsContent>

      <TabsContent value="specifications" className="rf-product-info-tabs__panel">
        {specificationGroups && specificationGroups.length > 0
          ? specificationGroups.map(group => (
            <section className="rf-product-spec-group" key={group.title}>
              <h3>{group.title}</h3>
              <dl>
                {group.items.map(item => (
                  <div key={`${group.title}-${item.label}`}>
                    <dt>{item.label}</dt>
                    <dd>{item.value}</dd>
                  </div>
                ))}
              </dl>
            </section>
          ))
          : <p className="rf-product-info-empty">{isAr
            ? 'لم يضف المتجر مواصفات منظمة لهذا المنتج بعد.'
            : 'Structured specifications have not been provided for this product yet.'}</p>}
      </TabsContent>
    </Tabs>
  );
}
