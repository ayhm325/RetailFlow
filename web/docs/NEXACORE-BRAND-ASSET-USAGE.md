# NexaCore Web Brand Asset Usage

## Use the logo as a UI asset — not as a banner image

All brand marks are standalone vector assets under `public/brand/nexacore/`.

| Asset | Intended placement | Notes |
|---|---|---|
| `logo.svg` | Desktop wordmark, branded sign-in or customer-facing page header | Horizontal full logo with tagline; transparent background; designed for dark surfaces |
| `logo-compact.svg` | Header mark, footer mark, compact navigation and avatar-like brand placement | Square N symbol with its own dark tile |
| `favicon.svg` | Browser tab / pinned shortcut | Compact N symbol |

## React usage examples

Full wordmark:

```tsx
<a href={`/s/${slug}`} aria-label="NexaCore home" className="inline-flex items-center">
  <img
    src="/brand/nexacore/logo.svg"
    alt="NexaCore"
    width={190}
    height={42}
    className="h-auto w-[clamp(8rem,14vw,12rem)] object-contain"
  />
</a>
```

Compact mark:

```tsx
<img
  src="/brand/nexacore/logo-compact.svg"
  alt=""
  aria-hidden="true"
  width={48}
  height={48}
  className="size-12 object-contain"
/>
```

When a parent link already has an accessible name, the compact mark should use an empty `alt` to avoid repeating the brand name to assistive technology.

## Usage rules

- Preserve the SVG aspect ratio; never stretch the mark horizontally or vertically.
- Keep the full wordmark on the dark NexaCore surfaces for its current white/red treatment.
- Use the compact mark only when the wordmark would be too small to read.
- Do not recreate the logo with text, use a screenshot of the branding board, or crop the logo from a promotional image.
- Do not apply CSS filters that alter brand colors.
- Maintain visible breathing room around the symbol and wordmark.
- The header/footer currently use the compact SVG plus live text. This keeps the store name available as real text, allows responsive truncation, and avoids rasterized branding.

## Favicon behavior

`AppHeader` switches the favicon to `/brand/nexacore/favicon.svg` when the current store identity matches NexaCore, then restores the RetailFlow favicon during cleanup. The static `index.html` favicon remains the fallback for routes before tenant identity is known.
