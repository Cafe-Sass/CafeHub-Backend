import { test, expect } from '../fixtures/test';
import { token } from '../fixtures/auth';
import { idem, image, owner, paidOnline, png } from '../fixtures/billing';
import { bearer, env, tenant } from '../fixtures/env';

test.describe('Flow 7: refund request', () => {
  test('guest asks, staff assigns and decides, guest sees the result', async ({ request }) => {
    const o = await paidOnline(request);
    const ask = (amount: number, headers: Record<string, string>) =>
      request.post(tenant(`/guest/bills/${o.billRef}/refund-requests`), {
        headers,
        multipart: {
          PaymentId: o.paymentId,
          ClaimedAmount: String(amount),
          Reason: 'ZZ_TEST wrong item',
          Details: 'ZZ_TEST details',
          GuestDisplayName: o.guest.name,
          Evidence: image(),
        },
      });

    expect((await ask(o.total * 100, idem('refund'))).status()).toBe(409);
    const headers = idem('refund');
    const created = await ask(o.total, headers);
    expect(created.status(), await created.text()).toBe(201);
    const ref = (await created.json()).publicReference;
    const replay = await ask(o.total, headers);
    expect([200, 201]).toContain(replay.status());
    expect((await replay.json()).publicReference).toBe(ref);

    const list = await request.get(tenant(`/refund-requests?BranchId=${o.table.branchId}&PageSize=100`), { headers: owner() });
    expect(list.status()).toBe(200);
    const found = (await list.json()).items.find((r: { publicReference: string }) => r.publicReference === ref);
    expect(found, 'refund in the staff list').toBeTruthy();
    const url = tenant(`/refund-requests/${found.id}`);

    const staff = await request.get(tenant('/staff?PageSize=50'), { headers: owner() });
    const cashier = (await staff.json()).items.find((s: { email: string }) => s.email === env.emails.cashier);
    expect((await request.post(`${url}/assign`, { headers: owner(), data: { assignedUserId: cashier.id } })).status()).toBe(200);

    const detail = await request.get(url, { headers: owner() });
    expect(detail.status()).toBe(200);
    const refund = await detail.json();
    expect(refund.assignedUserId).toBe(cashier.id);
    expect(refund.attachments, 'one attachment').toHaveLength(1);
    const attachment = `${url}/attachments/${refund.attachments[0].id}`;
    const file = await request.get(attachment, { headers: owner() });
    expect(file.status()).toBe(200);
    expect(Buffer.compare(await file.body(), png)).toBe(0);
    expect((await request.get(attachment)).status()).toBe(401);
    expect((await request.get(tenant(`/refund-requests/${found.id}`, env.slug2), { headers: bearer(token('ownerQamar')) })).status()).toBe(404);

    const decide = (status: string) => request.post(`${url}/status`, { headers: owner(), data: { status, note: `ZZ_TEST ${status}` } });
    expect((await decide('ZZ_NotAStatus')).status()).toBe(400);
    expect((await decide('Approved')).status()).toBe(200);
    expect((await decide('Rejected')).status()).toBe(409);

    const guestView = await request.get(tenant(`/guest/refund-requests/${ref}`));
    expect(guestView.status()).toBe(200);
    expect((await guestView.json()).status).toBe('Approved');
  });
});
