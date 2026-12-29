import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { ProductInformationTabs } from './ProductInformationTabs';

const productInformation = {
  description: 'A practical product description.',
  features: ['Durable construction', 'Easy to maintain'],
  specificationGroups: [
    {
      title: 'Dimensions',
      items: [{ label: 'Width', value: '30 cm' }],
    },
  ],
};

describe('ProductInformationTabs', () => {
  afterEach(() => cleanup());

  it('shows the description first and switches to structured specifications', () => {
    render(<ProductInformationTabs {...productInformation} isAr={false} />);
    const descriptionTab = screen.getByRole('tab', { name: 'Description & features' });
    const specificationsTab = screen.getByRole('tab', { name: 'Specifications' });

    expect(descriptionTab).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tabpanel')).toHaveTextContent('A practical product description.');
    expect(screen.getByRole('tabpanel')).toHaveTextContent('Durable construction');

    fireEvent.mouseDown(specificationsTab, { button: 0 });
    expect(specificationsTab).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tabpanel')).toHaveTextContent('Dimensions');
    expect(screen.getByRole('tabpanel')).toHaveTextContent('30 cm');
  });

  it('preserves RTL direction and localized tab labels', () => {
    const { container } = render(<ProductInformationTabs {...productInformation} isAr />);
    const descriptionTab = screen.getByRole('tab', { name: 'الوصف والميزات' });
    const specificationsTab = screen.getByRole('tab', { name: 'المواصفات' });
    expect(container.querySelector('[data-slot="tabs"]')).toHaveAttribute('dir', 'rtl');
    expect(descriptionTab).toHaveAttribute('aria-selected', 'true');
    fireEvent.mouseDown(specificationsTab, { button: 0 });
    expect(specificationsTab).toHaveAttribute('aria-selected', 'true');
  });

  it('provides a clear empty state when the store has no structured specifications', () => {
    render(<ProductInformationTabs description={null} features={[]} specificationGroups={[]} isAr={false} />);
    fireEvent.mouseDown(screen.getByRole('tab', { name: 'Specifications' }), { button: 0 });
    expect(screen.getByRole('tabpanel')).toHaveTextContent(
      'Structured specifications have not been provided for this product yet.',
    );
  });
});
