import type { ProductSpecificationInput } from '@/api/contracts';

export type ProductSpecificationsParseResult =
  | { ok: true; value: ProductSpecificationInput[] }
  | { ok: false; line: number; reason: 'invalid-line' | 'too-many' };

export function formatProductSpecifications(specifications: readonly ProductSpecificationInput[] | null | undefined): string {
  return (specifications ?? [])
    .map(specification => `${specification.groupName} | ${specification.name} | ${specification.value}`)
    .join('\n');
}

export function parseProductSpecifications(value: string): ProductSpecificationsParseResult {
  const specifications: ProductSpecificationInput[] = [];

  for (const [index, line] of value.split('\n').entries()) {
    if (!line.trim()) continue;

    const parts = line.split('|').map(part => part.trim());
    if (parts.length !== 3 || parts.some(part => !part)) {
      return { ok: false, line: index + 1, reason: 'invalid-line' };
    }

    specifications.push({
      groupName: parts[0],
      name: parts[1],
      value: parts[2],
      sortOrder: specifications.length,
    });

    if (specifications.length > 100) {
      return { ok: false, line: index + 1, reason: 'too-many' };
    }
  }

  return { ok: true, value: specifications };
}

export function isValidBrandSlug(value: string): boolean {
  return /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(value);
}
