import type { FormEvent, RefObject } from 'react';
import { ArrowLeft, ArrowRight, Search, ShoppingBag, X } from 'lucide-react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { formatMoneyAmount } from '@/lib/format';

interface AppHeaderSearchProps {
  isAr: boolean;
  isNexaCore: boolean;
  locale: string;
  basePath: string;
  searchWrapId: string;
  searchId: string;
  searchResultsId: string;
  mobileSearchOpen: boolean;
  search: string;
  suggestions: CatalogProductSummaryDto[];
  suggestionsOpen: boolean;
  activeSuggestionIndex: number;
  searchWrapRef: RefObject<HTMLDivElement | null>;
  searchInputRef: RefObject<HTMLInputElement | null>;
  onNavigate: (to: string) => void;
  onSubmit: (event: FormEvent<HTMLFormElement>) => void;
  onSearchChange: (value: string) => void;
  onSuggestionsClear: () => void;
  onSuggestionsOpenChange: (open: boolean) => void;
  onActiveSuggestionIndexChange: (value: number | ((current: number) => number)) => void;
  onCloseMobileSearch: () => void;
}

export function AppHeaderSearch({
  isAr,
  isNexaCore,
  locale,
  basePath,
  searchWrapId,
  searchId,
  searchResultsId,
  mobileSearchOpen,
  search,
  suggestions,
  suggestionsOpen,
  activeSuggestionIndex,
  searchWrapRef,
  searchInputRef,
  onNavigate,
  onSubmit,
  onSearchChange,
  onSuggestionsClear,
  onSuggestionsOpenChange,
  onActiveSuggestionIndexChange,
  onCloseMobileSearch,
}: AppHeaderSearchProps) {
  return (
    <div id={searchWrapId} className={`rf-store-search-wrap ${mobileSearchOpen ? 'is-mobile-open' : ''}`} ref={searchWrapRef}>
      <form className="rf-store-search" role="search" onSubmit={onSubmit}>
        <Search className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
        <label className="sr-only" htmlFor={searchId}>{isAr ? 'البحث في المتجر' : 'Search the store'}</label>
        <input
          ref={searchInputRef}
          id={searchId}
          type="search"
          dir={isAr ? 'rtl' : 'ltr'}
          role="combobox"
          aria-autocomplete="list"
          aria-expanded={suggestionsOpen && suggestions.length > 0}
          aria-controls={suggestionsOpen && suggestions.length > 0 ? searchResultsId : undefined}
          aria-activedescendant={activeSuggestionIndex >= 0 ? `${searchResultsId}-option-${activeSuggestionIndex}` : undefined}
          value={search}
          onChange={event => {
            onSearchChange(event.target.value);
            onSuggestionsClear();
            onSuggestionsOpenChange(false);
            onActiveSuggestionIndexChange(-1);
          }}
          onFocus={() => suggestions.length > 0 && onSuggestionsOpenChange(true)}
          onKeyDown={event => {
            if (event.key === 'ArrowDown' && suggestions.length > 0) {
              event.preventDefault();
              onSuggestionsOpenChange(true);
              onActiveSuggestionIndexChange(current => Math.min(current + 1, suggestions.length - 1));
            } else if (event.key === 'ArrowUp' && suggestions.length > 0) {
              event.preventDefault();
              onActiveSuggestionIndexChange(current => Math.max(current - 1, 0));
            } else if (event.key === 'Enter' && activeSuggestionIndex >= 0 && suggestions[activeSuggestionIndex]) {
              event.preventDefault();
              const item = suggestions[activeSuggestionIndex];
              onNavigate(`${basePath}/products/${encodeURIComponent(item.id)}`);
              onSearchChange('');
              onSuggestionsOpenChange(false);
              onCloseMobileSearch();
              onActiveSuggestionIndexChange(-1);
            } else if (event.key === 'Escape') {
              onSuggestionsOpenChange(false);
              onActiveSuggestionIndexChange(-1);
            }
          }}
          placeholder={isAr ? (isNexaCore ? 'ابحث عن كروت الشاشة، المعالجات، الشاشات...' : 'ماذا تبحث عنه؟') : (isNexaCore ? 'Search graphics cards, processors, monitors...' : 'What are you looking for?')}
          autoComplete="off"
        />
        {search && (
          <button
            type="button"
            className="rf-store-search__clear"
            aria-label={isAr ? 'مسح البحث' : 'Clear search'}
            onClick={() => {
              onSearchChange('');
              onSuggestionsClear();
              onSuggestionsOpenChange(false);
              onActiveSuggestionIndexChange(-1);
            }}
          >
            <X className="size-4" />
          </button>
        )}
        <button type="submit" className="rf-store-search__submit">
          {isNexaCore
            ? <><Search className="size-4" aria-hidden="true" /><span>{isAr ? 'بحث' : 'Search'}</span><ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" /></>
            : (isAr ? 'بحث' : 'Search')}
        </button>
      </form>

      {suggestionsOpen && suggestions.length > 0 && (
        <div className="rf-search-suggestions">
          <div className="rf-search-suggestions__heading">{isAr ? 'منتجات مقترحة' : 'Suggested products'}</div>
          <div id={searchResultsId} role="listbox" aria-label={isAr ? 'اقتراحات البحث' : 'Search suggestions'}>
            {suggestions.map((item, index) => (
              <button
                key={item.id}
                id={`${searchResultsId}-option-${index}`}
                type="button"
                role="option"
                aria-selected={activeSuggestionIndex === index}
                className={`rf-search-suggestion ${activeSuggestionIndex === index ? 'is-active' : ''}`}
                onMouseEnter={() => onActiveSuggestionIndexChange(index)}
                onClick={() => {
                  onNavigate(`${basePath}/products/${encodeURIComponent(item.id)}`);
                  onSearchChange('');
                  onSuggestionsOpenChange(false);
                  onCloseMobileSearch();
                  onActiveSuggestionIndexChange(-1);
                }}
              >
                <span className="rf-search-suggestion__image">
                  {item.primaryImageUrl ? <img src={item.primaryImageUrl} alt="" loading="lazy" /> : <ShoppingBag className="size-4" />}
                </span>
                <span className="min-w-0 flex-1 text-start">
                  <span className="block truncate text-sm font-semibold">{item.name}</span>
                  <small className="block truncate text-xs text-muted-foreground">{item.categoryName}</small>
                </span>
                <span className="shrink-0 text-sm font-bold tabular-nums">
                  {formatMoneyAmount(item.price, locale, item.currencyCode)}{' '}
                  <bdi dir="ltr" className="text-[10px] text-muted-foreground">{item.currencyCode}</bdi>
                </span>
              </button>
            ))}
          </div>
          <button
            type="button"
            className="rf-search-suggestions__all"
            onClick={() => {
              onNavigate(`${basePath}?search=${encodeURIComponent(search.trim())}`);
              onSuggestionsOpenChange(false);
              onSearchChange('');
              onActiveSuggestionIndexChange(-1);
            }}
          >
            {isAr ? 'عرض جميع النتائج' : 'View all results'} <ArrowLeft className="size-3.5 rtl:rotate-180" />
          </button>
        </div>
      )}
    </div>
  );
}
