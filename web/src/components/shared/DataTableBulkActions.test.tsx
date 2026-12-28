import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { Button } from '@/components/ui/button';
import { DataTableBulkActions } from './DataTableBulkActions';

describe('DataTableBulkActions', () => {
  it('renders nothing when selectedCount is 0', () => {
    render(
      <DataTableBulkActions
        selectedCount={0}
        ariaLabel="Selected items"
        selectedLabel="0 selected"
        clearLabel="Clear selection"
        onClearSelection={vi.fn()}
      />
    );
    expect(screen.queryByRole('region', { name: 'Selected items' })).toBeNull();
  });

  it('renders count, page-scope hint, live announcement, actions, and clear button in RTL', () => {
    const onClear = vi.fn();
    render(
      <div dir="rtl">
        <DataTableBulkActions
          selectedCount={3}
          ariaLabel="الطلبات المحددة"
          selectedLabel="3 محدد"
          scopeHint="في هذه الصفحة"
          clearLabel="إلغاء التحديد"
          onClearSelection={onClear}
        >
          <Button size="sm" variant="outline">
            طباعة
          </Button>
        </DataTableBulkActions>
      </div>
    );

    const region = screen.getByRole('region', { name: 'الطلبات المحددة' });
    expect(region).toHaveAttribute('data-slot', 'data-table-bulk-actions');
    expect(region).toHaveTextContent('3 محدد');
    expect(region).toHaveTextContent('في هذه الصفحة');
    expect(region.querySelector('[aria-live="polite"]')).not.toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'إلغاء التحديد' }));
    expect(onClear).toHaveBeenCalledTimes(1);
  });

  it('disables Clear button while busy', () => {
    render(
      <DataTableBulkActions
        selectedCount={2}
        ariaLabel="Bulk actions"
        selectedLabel="2 selected"
        clearLabel="Clear"
        busy
        onClearSelection={vi.fn()}
      />
    );

    expect(screen.getByRole('button', { name: 'Clear' })).toBeDisabled();
  });
});
