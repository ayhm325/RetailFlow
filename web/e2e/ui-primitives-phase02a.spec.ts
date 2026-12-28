import AxeBuilder from '@axe-core/playwright'
import { expect, test } from '@playwright/test'

const PREVIEW_URL = '/?preview=design-system'

test.describe('Phase 02A Shared UI Primitives — Browser Verification', () => {
  test('verifies Dialog, Select, DropdownMenu, and Toast animations, z-index, lifecycle, and Platform Admin scope', async ({ page }) => {
    const consoleErrors: string[] = []
    const pageErrors: string[] = []
    page.on('console', msg => {
      if (msg.type() === 'error') consoleErrors.push(msg.text())
    })
    page.on('pageerror', err => pageErrors.push(err.message))

    await page.goto(PREVIEW_URL)
    await page.waitForSelector('#btnUiDialog')

    // 1. Dialog open/animation/z-index/focus/close
    await page.click('#btnUiDialog')
    const dialogContent = page.locator('[data-slot="dialog-content"]')
    const dialogOverlay = page.locator('[data-slot="dialog-overlay"]')
    await expect(dialogContent).toBeVisible()
    await expect(dialogOverlay).toBeVisible()

    const dialogStyles = await page.evaluate(() => {
      const overlay = document.querySelector('[data-slot="dialog-overlay"]') as HTMLElement
      const content = document.querySelector('[data-slot="dialog-content"]') as HTMLElement
      const os = getComputedStyle(overlay)
      const cs = getComputedStyle(content)
      return {
        overlayZ: os.zIndex,
        overlayAnim: os.animationName,
        overlayDur: os.animationDuration,
        contentZ: cs.zIndex,
        contentAnim: cs.animationName,
        contentDur: cs.animationDuration,
        activeInsideDialog: content.contains(document.activeElement),
      }
    })
    expect(dialogStyles.overlayZ).toBe('50')
    expect(dialogStyles.contentZ).toBe('50')
    expect(dialogStyles.overlayAnim).toBe('rf-overlay-fade-in')
    expect(dialogStyles.contentAnim).toBe('rf-overlay-scale-in')
    expect(dialogStyles.activeInsideDialog).toBe(true)

    await page.keyboard.press('Escape')
    await expect(dialogContent).toBeHidden()
    await expect(page.locator('#btnUiDialog')).toBeFocused()

    // 2. Select open/animation/z-index/keyboard/select
    await page.click('#btnUiSelect')
    const selectContent = page.locator('[data-slot="select-content"]')
    await expect(selectContent).toBeVisible()
    const selectStyles = await page.evaluate(() => {
      const el = document.querySelector('[data-slot="select-content"]') as HTMLElement
      const cs = getComputedStyle(el)
      return { z: cs.zIndex, anim: cs.animationName, dur: cs.animationDuration }
    })
    expect(selectStyles.z).toBe('50')
    expect(selectStyles.anim).toBe('rf-overlay-scale-in')
    await page.keyboard.press('ArrowDown')
    await page.keyboard.press('Enter')
    await expect(selectContent).toBeHidden()

    // 3. DropdownMenu open/animation/z-index/no merchant class/Platform Admin scope
    await page.evaluate(() => document.documentElement.setAttribute('data-console', 'platform'))
    await page.click('#btnUiDropdown')
    const menuContent = page.locator('[data-slot="dropdown-menu-content"]')
    await expect(menuContent).toBeVisible()
    const menuStyles = await page.evaluate(() => {
      const el = document.querySelector('[data-slot="dropdown-menu-content"]') as HTMLElement
      const cs = getComputedStyle(el)
      return {
        hasMerchantClass: el.classList.contains('rf-merchant-portal'),
        z: cs.zIndex,
        anim: cs.animationName,
        dur: cs.animationDuration,
        bg: cs.backgroundColor,
      }
    })
    expect(menuStyles.hasMerchantClass).toBe(false)
    expect(menuStyles.z).toBe('50')
    expect(menuStyles.anim).toBe('rf-overlay-scale-in')
    await page.keyboard.press('ArrowDown')
    await page.keyboard.press('Escape')
    await expect(menuContent).toBeHidden()
    await page.evaluate(() => document.documentElement.removeAttribute('data-console'))

    // 4. Toast auto-dismiss FIRST (before hovering ToastViewport), then multiple toasts + manual dismiss
    await page.click('#btnPushToast')
    const toastItems = page.locator('[data-slot="toast"]')
    await expect(toastItems).toHaveCount(1)
    const toastStyles = await page.evaluate(() => {
      const vp = document.querySelector('[data-slot="toast-viewport"]') as HTMLElement
      const t = document.querySelector('[data-slot="toast"]') as HTMLElement
      return {
        viewportZ: getComputedStyle(vp).zIndex,
        toastAnim: getComputedStyle(t).animationName,
        toastDur: getComputedStyle(t).animationDuration,
      }
    })
    console.log('MEASURED:', JSON.stringify({ dialogStyles, selectStyles, menuStyles, toastStyles }))
    expect(toastStyles.viewportZ).toBe('100')
    expect(toastStyles.toastAnim).toBe('rf-overlay-fade-in')
    await expect(toastItems).toHaveCount(0, { timeout: 6000 })

    // Multiple sticky toasts + manual dismiss
    await page.click('#btnPushStickyToast')
    await page.keyboard.press('Enter')
    await expect(toastItems).toHaveCount(2)
    await toastItems.first().locator('[data-slot="toast-close"]').click()
    await expect(toastItems).toHaveCount(1)
    await toastItems.first().locator('[data-slot="toast-close"]').click()
    await expect(toastItems).toHaveCount(0)

    expect(consoleErrors).toEqual([])
    expect(pageErrors).toEqual([])
  })

  test('verifies reducedMotion: "reduce" collapses animation durations and preserves lifecycle', async ({ browser }) => {
    const context = await browser.newContext({ reducedMotion: 'reduce' })
    const page = await context.newPage()
    await page.goto(PREVIEW_URL)
    await page.waitForSelector('#btnUiDialog')

    await page.click('#btnUiDialog')
    await expect(page.locator('[data-slot="dialog-content"]')).toBeVisible()
    const reducedDialogDur = await page.evaluate(() => {
      const el = document.querySelector('[data-slot="dialog-content"]') as HTMLElement
      return parseFloat(getComputedStyle(el).animationDuration)
    })
    expect(reducedDialogDur).toBeLessThan(0.01)
    await page.keyboard.press('Escape')
    await expect(page.locator('[data-slot="dialog-content"]')).toBeHidden()

    await page.click('#btnUiSelect')
    await expect(page.locator('[data-slot="select-content"]')).toBeVisible()
    const reducedSelectDur = await page.evaluate(() => {
      const el = document.querySelector('[data-slot="select-content"]') as HTMLElement
      return parseFloat(getComputedStyle(el).animationDuration)
    })
    expect(reducedSelectDur).toBeLessThan(0.01)
    await page.keyboard.press('Escape')
    await expect(page.locator('[data-slot="select-content"]')).toBeHidden()

    await page.click('#btnUiDropdown')
    await expect(page.locator('[data-slot="dropdown-menu-content"]')).toBeVisible()
    const reducedMenuDur = await page.evaluate(() => {
      const el = document.querySelector('[data-slot="dropdown-menu-content"]') as HTMLElement
      return parseFloat(getComputedStyle(el).animationDuration)
    })
    expect(reducedMenuDur).toBeLessThan(0.01)
    await page.keyboard.press('Escape')
    await expect(page.locator('[data-slot="dropdown-menu-content"]')).toBeHidden()

    await page.click('#btnPushStickyToast')
    await expect(page.locator('[data-slot="toast"]')).toHaveCount(1)
    const reducedToastDur = await page.evaluate(() => {
      const el = document.querySelector('[data-slot="toast"]') as HTMLElement
      return parseFloat(getComputedStyle(el).animationDuration)
    })
    expect(reducedToastDur).toBeLessThan(0.01)
    await page.locator('[data-slot="toast-close"]').click()
    await expect(page.locator('[data-slot="toast"]')).toHaveCount(0)

    await context.close()
  })

  test('runs Axe-Core audit on open Dialog, Select, DropdownMenu, and visible Toast', async ({ page }) => {
    await page.goto(PREVIEW_URL)
    await page.waitForSelector('#btnUiDialog')

    // Dialog open
    await page.click('#btnUiDialog')
    await expect(page.locator('[data-slot="dialog-content"]')).toBeVisible()
    let results = await new AxeBuilder({ page }).include('[data-slot="dialog-content"]').analyze()
    expect(results.violations).toEqual([])
    await page.keyboard.press('Escape')

    // Select open
    await page.click('#btnUiSelect')
    await expect(page.locator('[data-slot="select-content"]')).toBeVisible()
    results = await new AxeBuilder({ page }).include('[data-slot="select-content"]').analyze()
    expect(results.violations).toEqual([])
    await page.keyboard.press('Escape')

    // DropdownMenu open
    await page.click('#btnUiDropdown')
    await expect(page.locator('[data-slot="dropdown-menu-content"]')).toBeVisible()
    results = await new AxeBuilder({ page }).include('[data-slot="dropdown-menu-content"]').analyze()
    expect(results.violations).toEqual([])
    await page.keyboard.press('Escape')

    // Toast visible
    await page.click('#btnPushStickyToast')
    await expect(page.locator('[data-slot="toast"]')).toHaveCount(1)
    results = await new AxeBuilder({ page }).include('[data-slot="toast-viewport"]').analyze()
    expect(results.violations).toEqual([])
    await page.locator('[data-slot="toast-close"]').click()
  })

  test('observes real exit animations (data-state="closed" -> animationend -> unmount) across all primitives', async ({ page }) => {
    await page.goto(PREVIEW_URL)
    await page.waitForSelector('#btnUiDialog')

    async function observeExit(selector: string, triggerClose: () => Promise<void>) {
      await page.evaluate((sel) => {
        const el = document.querySelector(sel) as HTMLElement | null
        if (!el) throw new Error(`Missing element before close: ${sel}`)
        const record: {
          sawClosedState: boolean
          closedAnimName: string | null
          closedAnimDur: string | null
          animationEndEvent: string | null
          animationEndTime: number | null
          unmountTime: number | null
        } = {
          sawClosedState: false,
          closedAnimName: null,
          closedAnimDur: null,
          animationEndEvent: null,
          animationEndTime: null,
          unmountTime: null,
        }
        ;(window as unknown as Record<string, unknown>).__exitRecord = record

        const attrObs = new MutationObserver(() => {
          if (el.getAttribute('data-state') === 'closed' && !record.sawClosedState) {
            record.sawClosedState = true
            const cs = getComputedStyle(el)
            record.closedAnimName = cs.animationName
            record.closedAnimDur = cs.animationDuration
          }
        })
        attrObs.observe(el, { attributes: true, attributeFilter: ['data-state'] })

        const onEnd = (e: AnimationEvent) => {
          if (e.target === el) {
            record.animationEndEvent = e.animationName
            record.animationEndTime = performance.now()
          }
        }
        el.addEventListener('animationend', onEnd)

        const domObs = new MutationObserver(() => {
          if (!el.isConnected && record.unmountTime === null) {
            record.unmountTime = performance.now()
            attrObs.disconnect()
            domObs.disconnect()
            el.removeEventListener('animationend', onEnd)
          }
        })
        domObs.observe(document.body, { childList: true, subtree: true })
      }, selector)

      await triggerClose()
      await page.locator(selector).waitFor({ state: 'detached', timeout: 3000 })
      return page.evaluate(() => (window as unknown as Record<string, unknown>).__exitRecord as {
        sawClosedState: boolean
        closedAnimName: string | null
        closedAnimDur: string | null
        animationEndEvent: string | null
        animationEndTime: number | null
        unmountTime: number | null
      })
    }

    // Dialog Overlay & Content
    await page.click('#btnUiDialog')
    await expect(page.locator('[data-slot="dialog-overlay"]')).toBeVisible()
    const overlayExit = await observeExit('[data-slot="dialog-overlay"]', () => page.keyboard.press('Escape'))

    await page.click('#btnUiDialog')
    await expect(page.locator('[data-slot="dialog-content"]')).toBeVisible()
    const dialogExit = await observeExit('[data-slot="dialog-content"]', () => page.keyboard.press('Escape'))

    // Select Content
    await page.click('#btnUiSelect')
    await expect(page.locator('[data-slot="select-content"]')).toBeVisible()
    const selectExit = await observeExit('[data-slot="select-content"]', () => page.keyboard.press('Escape'))

    // DropdownMenu Content
    await page.click('#btnUiDropdown')
    await expect(page.locator('[data-slot="dropdown-menu-content"]')).toBeVisible()
    const menuExit = await observeExit('[data-slot="dropdown-menu-content"]', () => page.keyboard.press('Escape'))

    // Toast Root
    await page.click('#btnPushStickyToast')
    await expect(page.locator('[data-slot="toast"]')).toHaveCount(1)
    const toastExit = await observeExit('[data-slot="toast"]', () => page.locator('[data-slot="toast-close"]').click())

    const summary = { overlayExit, dialogExit, selectExit, menuExit, toastExit }
    console.log('EXIT_LIFECYCLE:', JSON.stringify(summary))

    expect(overlayExit.sawClosedState).toBe(true)
    expect(overlayExit.closedAnimName).toBe('rf-overlay-fade-out')
    expect(overlayExit.animationEndEvent).toBe('rf-overlay-fade-out')
    expect(overlayExit.unmountTime).not.toBeNull()

    expect(dialogExit.sawClosedState).toBe(true)
    expect(dialogExit.closedAnimName).toBe('rf-overlay-scale-out')
    expect(dialogExit.animationEndEvent).toBe('rf-overlay-scale-out')
    expect(dialogExit.unmountTime).not.toBeNull()

    expect(selectExit.sawClosedState).toBe(true)
    expect(selectExit.closedAnimName).toBe('rf-overlay-scale-out')
    expect(selectExit.animationEndEvent).toBe('rf-overlay-scale-out')
    expect(selectExit.unmountTime).not.toBeNull()

    expect(menuExit.sawClosedState).toBe(true)
    expect(menuExit.closedAnimName).toBe('rf-overlay-scale-out')
    expect(menuExit.animationEndEvent).toBe('rf-overlay-scale-out')
    expect(menuExit.unmountTime).not.toBeNull()

    expect(toastExit.sawClosedState).toBe(true)
    expect(toastExit.closedAnimName).toBe('rf-overlay-fade-out')
    expect(toastExit.animationEndEvent).toBe('rf-overlay-fade-out')
    expect(toastExit.unmountTime).not.toBeNull()
  })

  test('verifies shared Tooltip and Tabs behavior, RTL, and Axe-Core compliance', async ({ page }) => {
    await page.goto(PREVIEW_URL)
    await page.waitForSelector('#btnUiTooltip')

    // Tooltip focus open, z-index, and Escape close
    await page.locator('#btnUiTooltip').focus()
    const tooltipContent = page.locator('[data-slot="tooltip-content"]')
    await expect(tooltipContent).toBeVisible()
    const tooltipZ = await page.evaluate(() => {
      const el = document.querySelector('[data-slot="tooltip-content"]') as HTMLElement
      return getComputedStyle(el).zIndex
    })
    expect(tooltipZ).toBe('50')

    let results = await new AxeBuilder({ page }).include('#tooltip-tabs-harness-heading').analyze()
    expect(results.violations).toEqual([])

    await page.keyboard.press('Escape')
    await expect(tooltipContent).toBeHidden()

    // Tabs keyboard navigation & Axe audit
    const firstTab = page.locator('[aria-labelledby="tooltip-tabs-harness-heading"] [role="tab"]').first()
    await firstTab.focus()
    await expect(firstTab).toHaveAttribute('aria-selected', 'true')
    await page.keyboard.press('ArrowLeft')
    const secondTab = page.locator('[aria-labelledby="tooltip-tabs-harness-heading"] [role="tab"]').nth(1)
    await expect(secondTab).toHaveAttribute('aria-selected', 'true')

    results = await new AxeBuilder({ page }).include('[aria-labelledby="tooltip-tabs-harness-heading"]').analyze()
    expect(results.violations).toEqual([])
  })

  test('verifies shared Checkbox, RadioGroup, and Switch interactions, RTL, and Axe-Core compliance', async ({ page }) => {
    await page.goto(PREVIEW_URL)
    await page.waitForSelector('#devCbIndeterminate')

    // Checkbox indeterminate -> checked via Space
    const indet = page.locator('#devCbIndeterminate')
    await expect(indet).toHaveAttribute('aria-checked', 'mixed')
    await indet.focus()
    await page.keyboard.press('Space')
    await expect(indet).toHaveAttribute('aria-checked', 'true')

    // RadioGroup arrow key navigation in RTL (moves roving focus to Pickup, then Space confirms selection)
    const delivery = page.locator('#devRdDelivery')
    const pickup = page.locator('#devRdPickup')
    await expect(delivery).toBeChecked()
    await delivery.focus()
    await page.keyboard.press('ArrowLeft')
    await expect(pickup).toBeFocused()
    await page.keyboard.press('Space')
    await expect(pickup).toBeChecked()

    // Switch Space toggling
    const swOn = page.locator('#devSwOn')
    await expect(swOn).toHaveAttribute('aria-checked', 'true')
    await swOn.focus()
    await page.keyboard.press('Space')
    await expect(swOn).toHaveAttribute('aria-checked', 'false')

    const results = await new AxeBuilder({ page }).include('[aria-labelledby="form-controls-harness-heading"]').analyze()
    expect(results.violations).toEqual([])
  })

  test('verifies Popover & Sheet RTL placement, nested Popover Escape order, exit animationend, and Axe-Core', async ({ page }) => {
    await page.goto(PREVIEW_URL)
    await page.waitForSelector('#btnUiPopover')

    // 1. Standalone Popover open, z-index, exit animationend, Axe
    await page.click('#btnUiPopover')
    const popContent = page.locator('[data-slot="popover-content"]')
    await expect(popContent).toBeVisible()
    const popZ = await page.evaluate(() => getComputedStyle(document.querySelector('[data-slot="popover-content"]')!).zIndex)
    expect(popZ).toBe('50')

    let results = await new AxeBuilder({ page }).include('[data-slot="popover-content"]').analyze()
    expect(results.violations).toEqual([])

    await page.evaluate(() => {
      const el = document.querySelector('[data-slot="popover-content"]') as HTMLElement
      const rec = { anim: '', end: '', unmounted: false }
      ;(window as unknown as Record<string, unknown>).__popExit = rec
      const mo = new MutationObserver(() => {
        if (el.getAttribute('data-state') === 'closed' && !rec.anim) {
          rec.anim = getComputedStyle(el).animationName
        }
        if (!el.isConnected) {
          rec.unmounted = true
          mo.disconnect()
        }
      })
      mo.observe(el, { attributes: true, attributeFilter: ['data-state'] })
      mo.observe(document.body, { childList: true, subtree: true })
      el.addEventListener('animationend', e => {
        if (e.target === el) rec.end = e.animationName
      })
    })
    await page.keyboard.press('Escape')
    await popContent.waitFor({ state: 'detached', timeout: 3000 })
    const popExit = await page.evaluate(() => (window as unknown as Record<string, unknown>).__popExit as { anim: string; end: string; unmounted: boolean })
    expect(popExit.anim).toBe('rf-overlay-scale-out')
    expect(popExit.end).toBe('rf-overlay-scale-out')
    expect(popExit.unmounted).toBe(true)

    // 2. Sheet RTL logical placement: end -> left edge, start -> right edge
    await page.click('#btnSheet-end')
    const sheetContent = page.locator('[data-slot="sheet-content"]')
    await expect(sheetContent).toBeVisible()
    await sheetContent.evaluate(el => Promise.all(el.getAnimations().map(a => a.finished)))
    const endBox = await sheetContent.boundingBox()
    expect(endBox).not.toBeNull()
    expect(endBox!.x).toBeLessThan(20) // RTL end = left edge

    // 3. Nested Popover inside Sheet + Escape order (1st closes Popover, 2nd closes Sheet)
    await page.click('#btnNestedPopover')
    await expect(page.locator('[data-slot="popover-content"]')).toBeVisible()
    results = await new AxeBuilder({ page }).include('[data-slot="sheet-content"]').analyze()
    expect(results.violations).toEqual([])

    await page.keyboard.press('Escape')
    await expect(page.locator('[data-slot="popover-content"]')).toHaveCount(0)
    await expect(sheetContent).toBeVisible()

    // Exit animation on Sheet
    await page.evaluate(() => {
      const el = document.querySelector('[data-slot="sheet-content"]') as HTMLElement
      const rec = { anim: '', end: '', unmounted: false }
      ;(window as unknown as Record<string, unknown>).__sheetExit = rec
      const mo = new MutationObserver(() => {
        if (el.getAttribute('data-state') === 'closed' && !rec.anim) {
          rec.anim = getComputedStyle(el).animationName
        }
        if (!el.isConnected) {
          rec.unmounted = true
          mo.disconnect()
        }
      })
      mo.observe(el, { attributes: true, attributeFilter: ['data-state'] })
      mo.observe(document.body, { childList: true, subtree: true })
      el.addEventListener('animationend', e => {
        if (e.target === el) rec.end = e.animationName
      })
    })
    await page.keyboard.press('Escape')
    await sheetContent.waitFor({ state: 'detached', timeout: 3000 })
    const sheetExit = await page.evaluate(() => (window as unknown as Record<string, unknown>).__sheetExit as { anim: string; end: string; unmounted: boolean })
    expect(sheetExit.anim).toBe('rf-sheet-out-left') // RTL end closes to the left!
    expect(sheetExit.end).toBe('rf-sheet-out-left')
    expect(sheetExit.unmounted).toBe(true)

    // Verify RTL start anchors to right edge
    await page.click('#btnSheet-start')
    await expect(sheetContent).toBeVisible()
    await sheetContent.evaluate(el => Promise.all(el.getAnimations().map(a => a.finished)))
    const vp = page.viewportSize()!
    const startBox = await sheetContent.boundingBox()
    expect(startBox!.x + startBox!.width).toBeGreaterThan(vp.width - 20)
    await page.keyboard.press('Escape')
    await sheetContent.waitFor({ state: 'detached', timeout: 3000 })
  })

  test('verifies MobileFilterSheet draft flow, Active Filter Chips target sizes (AR/EN), live announcements, and Axe-Core at 360x800', async ({ page }) => {
    await page.setViewportSize({ width: 360, height: 800 })
    await page.goto(PREVIEW_URL)
    await page.waitForSelector('#filterChipsAndSheetHarness')

    const harness = page.locator('#filterChipsAndSheetHarness')
    const chipRegion = harness.locator('[data-slot="merchant-filter-chips"]')
    await expect(chipRegion).toBeVisible()

    // Measure remove buttons & Clear All via getBoundingClientRect() on 360px mobile
    const metrics = await page.evaluate(() => {
      const region = document.querySelector('#filterChipsAndSheetHarness [data-slot="merchant-filter-chips"]')!
      const removeButtons = Array.from(region.querySelectorAll('button')).filter(b =>
        (b.getAttribute('aria-label') ?? '').includes('إزالة فلتر') ||
        (b.getAttribute('aria-label') ?? '').includes('Remove filter')
      )
      const clearBtn = Array.from(region.querySelectorAll('button')).find(b =>
        (b.textContent ?? '').includes('مسح الكل') || (b.textContent ?? '').includes('Clear all')
      )
      const nestedLive = region.querySelectorAll('[aria-live], [role="status"]')
      return {
        removeRects: removeButtons.map(b => {
          const r = b.getBoundingClientRect()
          return { width: r.width, height: r.height }
        }),
        clearRect: clearBtn ? { width: clearBtn.getBoundingClientRect().width, height: clearBtn.getBoundingClientRect().height } : null,
        nestedLiveCount: nestedLive.length,
        overflowX: document.documentElement.scrollWidth - window.innerWidth,
        dir: document.documentElement.dir,
      }
    })

    console.log('CHIP_METRICS_360x800_AR:', JSON.stringify(metrics))
    expect(metrics.dir).toBe('rtl')
    expect(metrics.overflowX).toBeLessThanOrEqual(0)
    expect(metrics.nestedLiveCount).toBe(0)
    expect(metrics.removeRects.length).toBe(2)
    for (const r of metrics.removeRects) {
      expect(r.width).toBeGreaterThanOrEqual(24)
      expect(r.height).toBeGreaterThanOrEqual(24)
    }
    expect(metrics.clearRect).not.toBeNull()
    expect(metrics.clearRect!.height).toBeGreaterThanOrEqual(32)

    // Verify Axe on chips harness
    const axeChips = await new AxeBuilder({ page }).include('#filterChipsAndSheetHarness').analyze()
    expect(axeChips.violations).toEqual([])

    // Verify Arabic live announcement on single remove
    const liveStatus = harness.locator('[role="status"][aria-live="polite"]')
    await chipRegion.locator('button[aria-label^="إزالة فلتر"]').first().click()
    await expect(liveStatus).toHaveText(/تمت إزالة فلتر/)

    // Restore & verify Arabic Clear All announcement
    await page.click('#btnRestoreHarnessChips')
    await chipRegion.getByRole('button', { name: 'مسح الكل' }).click()
    await expect(liveStatus).toHaveText('تم مسح جميع الفلاتر')

    // Restore & switch to English LTR and verify announcements
    await page.click('#btnRestoreHarnessChips')
    const langBtn = page.getByRole('button', { name: /EN|English/i }).first()
    if (await langBtn.isVisible()) {
      await langBtn.click()
      await chipRegion.locator('button[aria-label^="Remove filter"]').first().click()
      await expect(liveStatus).toHaveText(/Removed filter/)
      await page.click('#btnRestoreHarnessChips')
      await chipRegion.getByRole('button', { name: 'Clear all' }).click()
      await expect(liveStatus).toHaveText('All filters cleared')
      await page.click('#btnRestoreHarnessChips')
    }

    // MobileFilterSheet Draft -> Reset (stays open) -> Escape (discards) -> Apply (commits once)
    await page.click('#btnOpenMobileFilterHarness')
    const sheet = page.locator('[data-slot="mobile-filter-sheet"]')
    await expect(sheet).toBeVisible()
    await sheet.locator('#harnessMobileStatus').selectOption('cancelled')
    await expect(page.locator('#harnessApplyCount')).toHaveText('0')

    // Reset keeps sheet open
    await sheet.getByRole('button', { name: /إعادة ضبط|Reset/i }).click()
    await expect(sheet).toBeVisible()
    await expect(sheet.locator('#harnessMobileStatus')).toHaveValue('all')
    await expect(page.locator('#harnessApplyCount')).toHaveText('0')

    // Escape discards draft
    await sheet.locator('#harnessMobileStatus').selectOption('cancelled')
    await page.keyboard.press('Escape')
    await sheet.waitFor({ state: 'detached', timeout: 3000 })
    await expect(page.locator('#harnessApplyCount')).toHaveText('0')

    // Reopen & Apply commits once
    await page.click('#btnOpenMobileFilterHarness')
    await expect(sheet).toBeVisible()
    await expect(sheet.locator('#harnessMobileStatus')).toHaveValue('confirmed')
    await sheet.locator('#harnessMobileStatus').selectOption('cancelled')
    await sheet.getByRole('button', { name: /تطبيق|Apply/i }).click()
    await sheet.waitFor({ state: 'detached', timeout: 3000 })
    await expect(page.locator('#harnessApplyCount')).toHaveText('1')
  })

  test('verifies MerchantPagination touch targets (390/767/768/1023/1024/1440) and MerchantDataTable scroll affordance', async ({ page }) => {
    await page.goto(PREVIEW_URL)
    await page.waitForSelector('#paginationAndScrollHarness')

    const measurements: Array<Record<string, unknown>> = []
    for (const width of [390, 767, 768, 1023, 1024, 1440]) {
      await page.setViewportSize({ width, height: 800 })
      const mdRects = await page.evaluate(() =>
        Array.from(document.querySelectorAll('#harnessPaginationActive button')).map(b => {
          const r = b.getBoundingClientRect()
          return { w: Math.round(r.width * 10) / 10, h: Math.round(r.height * 10) / 10 }
        })
      )
      await page.click('#btnTogglePaginationBp')
      const lgRects = await page.evaluate(() =>
        Array.from(document.querySelectorAll('#harnessPaginationActive button')).map(b => {
          const r = b.getBoundingClientRect()
          return { w: Math.round(r.width * 10) / 10, h: Math.round(r.height * 10) / 10 }
        })
      )
      await page.click('#btnTogglePaginationBp')

      const m = await page.evaluate(() => {
        const wideScroll = document.querySelector('#harnessWideTable [data-slot="merchant-table-scroll"]') as HTMLElement
        const fitScroll = document.querySelector('#harnessFitTable [data-slot="merchant-table-scroll"]') as HTMLElement
        const wideFadeStart = document.querySelector('#harnessWideTable [data-slot="table-scroll-fade-start"]')
        const wideFadeEnd = document.querySelector('#harnessWideTable [data-slot="table-scroll-fade-end"]')
        const fitFade = document.querySelector('#harnessFitTable [data-slot="table-scroll-fade-start"]')
        return {
          width: window.innerWidth,
          overflowX: document.documentElement.scrollWidth - window.innerWidth,
          wideOverflow: wideScroll?.getAttribute('data-scroll-overflow'),
          wideTabIndex: wideScroll?.getAttribute('tabindex'),
          wideHasFades: Boolean(wideFadeStart && wideFadeEnd),
          wideFadePointerEvents: wideFadeStart ? getComputedStyle(wideFadeStart).pointerEvents : null,
          fitOverflow: fitScroll?.getAttribute('data-scroll-overflow'),
          fitTabIndex: fitScroll?.getAttribute('tabindex'),
          fitHasFade: Boolean(fitFade),
        }
      })
      measurements.push({ ...m, mdRects, lgRects })
      expect(m.overflowX).toBeLessThanOrEqual(0)
      if (width < 768) {
        for (const r of mdRects) {
          expect(r.w).toBeGreaterThanOrEqual(44)
          expect(r.h).toBeGreaterThanOrEqual(44)
        }
      } else {
        for (const r of mdRects) expect(r.h).toBe(36)
      }
      if (width < 1024) {
        for (const r of lgRects) {
          expect(r.w).toBeGreaterThanOrEqual(44)
          expect(r.h).toBeGreaterThanOrEqual(44)
        }
      } else {
        for (const r of lgRects) expect(r.h).toBe(36)
      }
      if (width <= 1024) {
        expect(m.wideOverflow).toBe('true')
        expect(m.wideTabIndex).toBe('0')
        expect(m.wideHasFades).toBe(true)
        expect(m.wideFadePointerEvents).toBe('none')
      }
      expect(m.fitOverflow).toBe('false')
      expect(m.fitTabIndex).toBeNull()
      expect(m.fitHasFade).toBe(false)
    }
    console.log('PHASE0342_VIEWPORTS:', JSON.stringify(measurements))

    const axeResults = await new AxeBuilder({ page }).include('#paginationAndScrollHarness').analyze()
    expect(axeResults.violations).toEqual([])
  })
})
