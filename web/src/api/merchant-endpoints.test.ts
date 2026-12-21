import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  AppRole,
  DeliveryFailureReasonCode,
  FulfillmentStatus,
  ProductStatus,
} from '@/api/contracts';
import { merchantApi, platformApi, storeAuthApi } from '@/api/endpoints';

function jsonOk(payload: unknown, status = 200) {
  return new Response(status === 204 ? null : JSON.stringify(payload), {
    status,
    headers: status === 204 ? {} : { 'content-type': 'application/json' },
  });
}

describe('merchantApi contract wrappers', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('rejects empty/whitespace order rejection reasons client-side and never sends null reason', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonOk({ id: 'o1' }));
    vi.stubGlobal('fetch', fetchMock);

    expect(() => merchantApi.rejectOrder('cedar', 'o1', '   ', 'ver-1')).toThrow(
      /Rejection reason is required/i
    );
    expect(fetchMock).not.toHaveBeenCalled();

    await merchantApi.rejectOrder('cedar', 'o1', '  Out of seasonal stock  ', 'ver-1');

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/stores/cedar/merchant/orders/o1/reject');
    expect(init.method).toBe('POST');
    expect(JSON.parse(init.body as string)).toEqual({ reason: 'Out of seasonal stock' });
    const headers = new Headers(init.headers);
    expect(headers.get('X-CSRF')).toBe('1');
    expect(headers.get('If-Match')).toBe('"ver-1"');
  });

  it('sends typed product update, move-to-draft, and inventory If-Match requests', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonOk({ id: 'p1', status: ProductStatus.Published }))
      .mockResolvedValueOnce(jsonOk(null, 204))
      .mockResolvedValueOnce(jsonOk(null, 204));
    vi.stubGlobal('fetch', fetchMock);

    await merchantApi.updateProduct(
      'cedar',
      'p1',
      {
        categoryId: 'cat-1',
        name: 'Olive Soap',
        description: 'Cold-pressed',
        sku: 'SKU-OLV-01',
        price: 6.5,
      },
      'prod-rv-1'
    );
    await merchantApi.moveProductToDraft('cedar', 'p1', 'prod-rv-2');
    await merchantApi.setInventory('cedar', 'p1', 24, 'inv-rv-7');

    expect(fetchMock).toHaveBeenCalledTimes(3);

    const [updateUrl, updateInit] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(updateUrl).toBe('/api/stores/cedar/merchant/products/p1');
    expect(updateInit.method).toBe('PUT');
    expect(new Headers(updateInit.headers).get('If-Match')).toBe('"prod-rv-1"');
    expect(JSON.parse(updateInit.body as string)).toEqual({
      categoryId: 'cat-1',
      name: 'Olive Soap',
      description: 'Cold-pressed',
      sku: 'SKU-OLV-01',
      price: 6.5,
    });

    const [draftUrl, draftInit] = fetchMock.mock.calls[1] as [string, RequestInit];
    expect(draftUrl).toBe('/api/stores/cedar/merchant/products/p1/move-to-draft');
    expect(draftInit.method).toBe('POST');
    expect(new Headers(draftInit.headers).get('If-Match')).toBe('"prod-rv-2"');

    const [invUrl, invInit] = fetchMock.mock.calls[2] as [string, RequestInit];
    expect(invUrl).toBe('/api/stores/cedar/merchant/products/p1/inventory');
    expect(invInit.method).toBe('PUT');
    expect(JSON.parse(invInit.body as string)).toEqual({ onHand: 24 });
    expect(new Headers(invInit.headers).get('If-Match')).toBe('"inv-rv-7"');
  });

  it('sends typed category update and delivery zone create/update using isEnabled', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(
        jsonOk({
          id: 'cat-1',
          storeId: 's1',
          name: 'Ceramics',
          slug: 'ceramics',
          sortOrder: 2,
          isActive: false,
        })
      )
      .mockResolvedValueOnce(
        jsonOk(
          {
            id: 'z-1',
            storeId: 's1',
            name: 'West Amman',
            flatFee: 2.5,
            isEnabled: true,
            createdAtUtc: '2026-12-07T09:00:00Z',
          },
          201
        )
      )
      .mockResolvedValueOnce(
        jsonOk({
          id: 'z-1',
          storeId: 's1',
          name: 'West Amman',
          flatFee: 3.0,
          isEnabled: false,
          createdAtUtc: '2026-12-07T09:00:00Z',
        })
      );
    vi.stubGlobal('fetch', fetchMock);

    await merchantApi.updateCategory(
      'cedar',
      'cat-1',
      {
        name: 'Ceramics',
        slug: 'ceramics',
        sortOrder: 2,
        isActive: false,
      },
      'cat-rv-1'
    );

    const createdZone = await merchantApi.createDeliveryZone('cedar', {
      name: 'West Amman',
      flatFee: 2.5,
      isEnabled: true,
    });
    expect(createdZone.isEnabled).toBe(true);

    const updatedZone = await merchantApi.updateDeliveryZone(
      'cedar',
      'z-1',
      {
        name: 'West Amman',
        flatFee: 3.0,
        isEnabled: false,
      },
      'zone-rv-1'
    );
    expect(updatedZone.isEnabled).toBe(false);

    const [catUrl, catInit] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(catUrl).toBe('/api/stores/cedar/merchant/categories/cat-1');
    expect(catInit.method).toBe('PUT');
    expect(new Headers(catInit.headers).get('If-Match')).toBe('"cat-rv-1"');

    const [createZoneUrl, createZoneInit] = fetchMock.mock.calls[1] as [string, RequestInit];
    expect(createZoneUrl).toBe('/api/stores/cedar/merchant/delivery-zones');
    expect(createZoneInit.method).toBe('POST');
    expect(JSON.parse(createZoneInit.body as string)).toEqual({
      name: 'West Amman',
      flatFee: 2.5,
      isEnabled: true,
    });

    const [updateZoneUrl, updateZoneInit] = fetchMock.mock.calls[2] as [string, RequestInit];
    expect(updateZoneUrl).toBe('/api/stores/cedar/merchant/delivery-zones/z-1');
    expect(updateZoneInit.method).toBe('PUT');
    expect(new Headers(updateZoneInit.headers).get('If-Match')).toBe('"zone-rv-1"');
    expect(JSON.parse(updateZoneInit.body as string)).toEqual({
      name: 'West Amman',
      flatFee: 3.0,
      isEnabled: false,
    });
  });

  it('sends advanceFulfillment with If-Match and FailureReasonCode when marking delivery Failed', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonOk({ id: 'o1' }));
    vi.stubGlobal('fetch', fetchMock);

    await merchantApi.advanceFulfillment(
      'cedar',
      'o1',
      {
        nextStatus: FulfillmentStatus.Failed,
        failureReasonCode: DeliveryFailureReasonCode.CustomerUnavailable,
        failureNote: 'Doorbell unanswered twice',
      },
      'ord-v3'
    );

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/stores/cedar/merchant/orders/o1/fulfillment');
    expect(init.method).toBe('POST');
    expect(new Headers(init.headers).get('If-Match')).toBe('"ord-v3"');
    expect(JSON.parse(init.body as string)).toEqual({
      nextStatus: FulfillmentStatus.Failed,
      failureReasonCode: DeliveryFailureReasonCode.CustomerUnavailable,
      failureNote: 'Doorbell unanswered twice',
    });
  });

  it('exports product CSV through the shared first-party blob transport', async () => {
    const csv = 'id,name\n1,Olive Soap\n';
    const fetchMock = vi.fn().mockResolvedValue(
      new Response(new Blob([csv]), {
        status: 200,
        headers: { 'content-type': 'text/csv' },
      })
    );
    vi.stubGlobal('fetch', fetchMock);

    const blob = await merchantApi.exportProductsCsv('cedar', {
      q: 'Olive',
      availabilityStatus: 2,
      hasReservations: true,
    });

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/stores/cedar/merchant/products/export');
    expect(init.method).toBe('POST');
    expect(init.credentials).toBe('same-origin');
    expect(new Headers(init.headers).get('X-CSRF')).toBe('1');
    expect(JSON.parse(init.body as string)).toEqual({
      availability: 2,
      hasReservations: true,
      query: 'Olive',
    });
    expect(await blob.text()).toBe(csv);
  });

  it('normalizes string ClaimTypes.Role values returned by /auth/me to numeric AppRole values', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(
        jsonOk({
          userId: 'u-1',
          storeId: 's-1',
          email: 'owner@cedar.local',
          displayName: 'Cedar Owner',
          role: 'MerchantOwner',
        })
      )
      .mockResolvedValueOnce(
        jsonOk({
          userId: 'u-admin',
          email: 'admin@retailflow.local',
          displayName: 'Platform Admin',
          role: 'PlatformAdmin',
        })
      );
    vi.stubGlobal('fetch', fetchMock);

    const storeUser = await storeAuthApi.me('cedar');
    expect(storeUser.role).toBe(AppRole.MerchantOwner);
    expect(storeUser.storeId).toBe('s-1');

    const adminUser = await platformApi.me();
    expect(adminUser.role).toBe(AppRole.PlatformAdmin);
    expect(adminUser.storeId).toBeNull();
  });
});
