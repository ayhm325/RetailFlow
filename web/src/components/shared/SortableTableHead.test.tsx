import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { Table, TableHeader, TableRow } from '@/components/ui/table';
import { SortableTableHead } from './SortableTableHead';

describe('SortableTableHead', () => {
  it('sets aria-sort on th for ascending, descending, and unsorted states and invokes onSort', () => {
    const onSort = vi.fn();

    render(
      <div dir="rtl">
        <Table>
          <TableHeader>
            <TableRow>
              <SortableTableHead sortDirection="asc" onSort={onSort}>
                Date
              </SortableTableHead>
              <SortableTableHead sortDirection="desc" onSort={onSort}>
                Total
              </SortableTableHead>
              <SortableTableHead sortDirection={null} onSort={onSort}>
                Order #
              </SortableTableHead>
              <SortableTableHead>Actions</SortableTableHead>
            </TableRow>
          </TableHeader>
        </Table>
      </div>
    );

    const headers = screen.getAllByRole('columnheader');
    expect(headers[0]).toHaveAttribute('aria-sort', 'ascending');
    expect(headers[1]).toHaveAttribute('aria-sort', 'descending');
    expect(headers[2]).toHaveAttribute('aria-sort', 'none');
    expect(headers[3]).not.toHaveAttribute('aria-sort');

    fireEvent.click(screen.getByRole('button', { name: 'Date' }));
    expect(onSort).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole('button', { name: 'Actions' })).toBeNull();
  });
});
