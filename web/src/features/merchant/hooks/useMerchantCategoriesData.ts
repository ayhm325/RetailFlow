import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import type { MerchantCategoryDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import { isAbortError, isConcurrencyConflictError, toApiError } from '../components/merchant-labels';

const SLUG_REGEX = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
export const CATEGORIES_PAGE_SIZE = 24;

export interface CategoryTreeRow {
  category: MerchantCategoryDto;
  depth: number;
  parentName: string | null;
}

export function suggestAsciiSlug(name: string): string {
  return name
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 100);
}

export function useMerchantCategoriesData(slug: string) {
  const { isAr, locale } = useAppPreferences();

  const [categories, setCategories] = useState<MerchantCategoryDto[] | null>(null);
  const [searchQuery, setSearchQuery] = useState('');
  const [statusFilter, setStatusFilter] = useState<'all' | 'active' | 'inactive'>('all');
  const [page, setPage] = useState(1);
  const [settledKey, setSettledKey] = useState('');
  const [loadError, setLoadError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const queryKey = `${slug}:${reloadTick}`;
  const loading = settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  const [modalMode, setModalMode] = useState<'create' | 'edit' | null>(null);
  const [editingCategory, setEditingCategory] = useState<MerchantCategoryDto | null>(null);
  const [catName, setCatName] = useState('');
  const [catNameAr, setCatNameAr] = useState('');
  const [catIconKey, setCatIconKey] = useState('');
  const [catSlug, setCatSlug] = useState('');
  const [slugTouched, setSlugTouched] = useState(false);
  const [catSortOrder, setCatSortOrder] = useState('0');
  const [catIsActive, setCatIsActive] = useState<'true' | 'false'>('true');
  const [catParentId, setCatParentId] = useState('');
  const [catDescription, setCatDescription] = useState('');
  const [catImageUrl, setCatImageUrl] = useState('');
  const [validationError, setValidationError] = useState<string | null>(null);
  const [formApiError, setFormApiError] = useState<ApiError | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const [deleteTarget, setDeleteTarget] = useState<MerchantCategoryDto | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState<ApiError | null>(null);

  const reloadCategories = useCallback(() => {
    setReloadTick(t => t + 1);
  }, []);

  const categoryRows = useMemo((): CategoryTreeRow[] => {
    if (!categories) return [];
    const byId = new Map(categories.map(c => [c.id, c]));
    const getParentName = (cat: MerchantCategoryDto) => {
      if (!cat.parentCategoryId) return null;
      const parent = byId.get(cat.parentCategoryId);
      if (!parent) return null;
      return isAr ? parent.nameAr || parent.name : parent.name;
    };

    const q = searchQuery.trim().toLowerCase();
    const hasFilter = Boolean(q) || statusFilter !== 'all';

    if (hasFilter) {
      return categories
        .filter(cat => {
          if (statusFilter === 'active' && !cat.isActive) return false;
          if (statusFilter === 'inactive' && cat.isActive) return false;
          if (!q) return true;
          const name = cat.name.toLowerCase();
          const nameAr = (cat.nameAr ?? '').toLowerCase();
          const catSlugValue = cat.slug.toLowerCase();
          return name.includes(q) || nameAr.includes(q) || catSlugValue.includes(q);
        })
        .sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, undefined, { sensitivity: 'base' }))
        .map(cat => ({ category: cat, depth: 0, parentName: getParentName(cat) }));
    }

    const childrenByParent = new Map<string, MerchantCategoryDto[]>();
    const roots: MerchantCategoryDto[] = [];
    const sorted = [...categories].sort(
      (a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, undefined, { sensitivity: 'base' })
    );
    for (const cat of sorted) {
      if (cat.parentCategoryId && byId.has(cat.parentCategoryId)) {
        const list = childrenByParent.get(cat.parentCategoryId) ?? [];
        list.push(cat);
        childrenByParent.set(cat.parentCategoryId, list);
      } else {
        roots.push(cat);
      }
    }

    const flattened: CategoryTreeRow[] = [];
    const visited = new Set<string>();
    const walk = (node: MerchantCategoryDto, depth: number) => {
      if (visited.has(node.id)) return;
      visited.add(node.id);
      flattened.push({ category: node, depth, parentName: getParentName(node) });
      for (const child of childrenByParent.get(node.id) ?? []) {
        walk(child, Math.min(depth + 1, 5));
      }
    };
    for (const root of roots) {
      walk(root, 0);
    }
    for (const cat of sorted) {
      if (!visited.has(cat.id)) {
        walk(cat, 0);
      }
    }
    return flattened;
  }, [categories, searchQuery, statusFilter, isAr]);

  const totalPages = Math.max(1, Math.ceil(categoryRows.length / CATEGORIES_PAGE_SIZE));
  const safePage = Math.min(page, totalPages);
  const pagedCategoryRows = useMemo(() => {
    const start = (safePage - 1) * CATEGORIES_PAGE_SIZE;
    return categoryRows.slice(start, start + CATEGORIES_PAGE_SIZE);
  }, [categoryRows, safePage]);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getCategories(slug, controller.signal)
      .then(res => {
        if (ignore || controller.signal.aborted) return;
        setCategories(Array.isArray(res) ? res : []);
        setLoadError(null);
        setSettledKey(queryKey);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setLoadError(toApiError(err, 'Failed to load categories'));
        setSettledKey(queryKey);
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, queryKey]);

  const openCreateModal = () => {
    setModalMode('create');
    setEditingCategory(null);
    setCatName('');
    setCatNameAr('');
    setCatIconKey('');
    setCatSlug('');
    setSlugTouched(false);
    setCatSortOrder(String((categories?.length ?? 0) + 1));
    setCatIsActive('true');
    setCatParentId('');
    setCatDescription('');
    setCatImageUrl('');
    setValidationError(null);
    setFormApiError(null);
  };

  const openEditModal = (category: MerchantCategoryDto) => {
    setModalMode('edit');
    setEditingCategory(category);
    setCatName(category.name);
    setCatNameAr(category.nameAr ?? '');
    setCatIconKey(category.iconKey ?? '');
    setCatSlug(category.slug);
    setSlugTouched(true);
    setCatSortOrder(String(category.sortOrder));
    setCatIsActive(category.isActive ? 'true' : 'false');
    setCatParentId(category.parentCategoryId ?? '');
    setCatDescription(category.description ?? '');
    setCatImageUrl(category.imageUrl ?? '');
    setValidationError(null);
    setFormApiError(null);
  };

  const closeModal = () => {
    if (submitting) return;
    setModalMode(null);
    setEditingCategory(null);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (submitting || !modalMode) return;

    const trimmedName = catName.trim();
    const normalizedSlug = catSlug.trim().toLowerCase();
    const trimmedNameAr = catNameAr.trim();
    const trimmedIconKey = catIconKey.trim();
    const trimmedSort = catSortOrder.trim() || '0';

    if (!trimmedName || trimmedName.length > 150) {
      setValidationError(
        isAr
          ? `اسم التصنيف مطلوب وبحد أقصى ${formatNumber(150, locale)} حرف.`
          : `Category name is required and must be at most ${formatNumber(150, locale)} characters.`
      );
      return;
    }

    if (trimmedNameAr.length > 150) {
      setValidationError(isAr ? 'اسم التصنيف بالعربية يجب ألا يتجاوز 150 حرفاً.' : 'Arabic category name must be at most 150 characters.');
      return;
    }

    if (trimmedIconKey.length > 80) {
      setValidationError(isAr ? 'مفتاح الأيقونة يجب ألا يتجاوز 80 حرفاً.' : 'Icon key must be at most 80 characters.');
      return;
    }

    if (!normalizedSlug || normalizedSlug.length > 100 || !SLUG_REGEX.test(normalizedSlug)) {
      setValidationError(
        isAr
          ? 'المعرف النصي (Slug) يجب أن يتكون من أحرف إنجليزية صغيرة وأرقام وشرطات (-) فقط، مثل fine-ceramics.'
          : 'Slug must use lowercase Latin letters, digits, and single hyphens only (e.g. fine-ceramics).'
      );
      return;
    }

    if (!/^\d+$/.test(trimmedSort)) {
      setValidationError(
        isAr
          ? 'ترتيب العرض يجب أن يكون عدداً صحيحاً غير سالب.'
          : 'Sort order must be a non-negative integer.'
      );
      return;
    }

    const parsedSortOrder = Number.parseInt(trimmedSort, 10);
    const isActive = catIsActive === 'true';

    setValidationError(null);
    setFormApiError(null);
    setConflictError(null);
    setSubmitting(true);
    setNotice(null);

    try {
      if (modalMode === 'create') {
        const created = await merchantApi.createCategory(slug, {
          name: trimmedName,
          slug: normalizedSlug,
          sortOrder: parsedSortOrder,
          isActive,
          parentCategoryId: catParentId || null,
          description: catDescription.trim() || null,
          imageUrl: catImageUrl.trim() || null,
          nameAr: trimmedNameAr || null,
          iconKey: trimmedIconKey || null,
        });
        setNotice(
          isAr
            ? `تم إنشاء التصنيف «${created.name}».`
            : `Category "${created.name}" created.`
        );
        setModalMode(null);
        reloadCategories();
      } else if (editingCategory) {
        const updated = await merchantApi.updateCategory(
          slug,
          editingCategory.id,
          {
            name: trimmedName,
            slug: normalizedSlug,
            sortOrder: parsedSortOrder,
            isActive,
            parentCategoryId: catParentId || null,
            description: catDescription.trim() || null,
            imageUrl: catImageUrl.trim() || null,
            nameAr: trimmedNameAr || null,
            iconKey: trimmedIconKey || null,
          },
          editingCategory.version
        );
        setCategories(prev =>
          prev
            ? prev
                .map(c => (c.id === updated.id ? updated : c))
                .sort((a, b) => a.sortOrder - b.sortOrder)
            : [updated]
        );
        setNotice(
          isAr
            ? `تم تحديث التصنيف «${updated.name}».`
            : `Updated category "${updated.name}".`
        );
        setModalMode(null);
        setEditingCategory(null);
      }
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to save category');
      if (isConcurrencyConflictError(apiErr)) {
        setConflictError(apiErr);
        setModalMode(null);
        setEditingCategory(null);
        reloadCategories();
      } else {
        setFormApiError(apiErr);
      }
    } finally {
      setSubmitting(false);
    }
  };

  const handleConfirmDelete = async () => {
    if (!deleteTarget || deleting) return;
    setDeleting(true);
    setDeleteError(null);
    try {
      await merchantApi.deleteCategory(slug, deleteTarget.id, deleteTarget.version);
      setCategories(prev => (prev ? prev.filter(c => c.id !== deleteTarget.id) : prev));
      setNotice(
        isAr
          ? `تم حذف التصنيف «${deleteTarget.name}».`
          : `Deleted category "${deleteTarget.name}".`
      );
      setDeleteTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to delete category');
      if (isConcurrencyConflictError(apiErr)) {
        setConflictError(apiErr);
        setDeleteTarget(null);
        reloadCategories();
      } else {
        setDeleteError(apiErr);
      }
    } finally {
      setDeleting(false);
    }
  };

  return {
    isAr,
    locale,
    categories,
    searchQuery,
    setSearchQuery,
    statusFilter,
    setStatusFilter,
    safePage,
    totalPages,
    setPage,
    categoryRows,
    pagedCategoryRows,
    loading,
    activeLoadError,
    conflictError,
    setConflictError,
    notice,
    setNotice,
    reloadCategories,
    modalMode,
    editingCategory,
    catName,
    setCatName,
    catNameAr,
    setCatNameAr,
    catIconKey,
    setCatIconKey,
    catSlug,
    setCatSlug,
    slugTouched,
    setSlugTouched,
    catSortOrder,
    setCatSortOrder,
    catIsActive,
    setCatIsActive,
    catParentId,
    setCatParentId,
    catDescription,
    setCatDescription,
    catImageUrl,
    setCatImageUrl,
    validationError,
    setValidationError,
    formApiError,
    submitting,
    openCreateModal,
    openEditModal,
    closeModal,
    handleSubmit,
    deleteTarget,
    setDeleteTarget,
    deleting,
    deleteError,
    setDeleteError,
    handleConfirmDelete,
  };
}
