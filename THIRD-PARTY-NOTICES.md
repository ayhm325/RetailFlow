# Third-Party Notices

This repository includes third-party source code subject to the following license and attribution terms.

## React Bits — PillNav (`web/src/components/PillNav.tsx`)

- **Upstream Source:** `https://reactbits.dev/r/PillNav-TS-TW.json` (`https://github.com/DavidHDev/react-bits`)
- **Copyright:** Copyright (c) David Haz (React Bits)
- **License:** MIT License with Commons Clause License Condition v1.0 (not an unrestricted OSI-approved open-source license; subject to the Commons Clause restriction below)
- **Permitted Use & Commons Clause Restriction:** RetailFlow incorporates `PillNav` as part of its e-commerce SaaS web application (storefront, merchant, and platform UI). Under the Commons Clause License Condition v1.0, the software may not be sold, resold, redistributed, or sublicensed as a standalone component library, template pack, UI kit, or competing developer tool.
- **RetailFlow Modifications:**
  - Moved `settingsRef` assignment into `useLayoutEffect` and deferred state resets via `queueMicrotask` for React 19 `eslint-plugin-react-hooks` compliance.
  - Added `ResizeObserver` and `Element.prototype.animate` guards for `jsdom` test compatibility and prevented hidden measurement nodes from contributing to horizontal document overflow.
  - Replaced physical `text-left` and `inset-x-0` collapsed panel classes with logical `text-start` and `start-0` alignment for Arabic RTL / English LTR support, and bounded collapsed panel width (`min-w-[180px] max-w-[calc(100vw-2rem)]`).
  - Added `openMenuLabel` and `closeMenuLabel` props for localized disclosure button `aria-label` values.
  - Adjusted `--pn-text` `color-mix` opacity from `64%` to `88%` to preserve WCAG 2.2 AA (`>= 4.5:1`) normal-text contrast on RetailFlow's dark Espresso header surface.

### Upstream MIT + Commons Clause Notice

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction (subject to the Commons Clause License Condition v1.0), including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
>
> Commons Clause License Condition v1.0: Without limiting other conditions in the License, the grant of rights under the License will not include, and the License does not grant to you, the right to Sell the Software.
