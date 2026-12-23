import { adminCookieSignIn, go, test } from './support';
test('probe', async ({ page, lng }) => {
  await page.setViewportSize({ width: 360, height: 740 });
  await adminCookieSignIn(page);
  await go(page, lng, '/admin');
  await page.waitForTimeout(3000);
  const r = await page.evaluate(() => {
    const out: string[] = [];
    document.querySelectorAll('body *').forEach((el) => {
      const b = el.getBoundingClientRect();
      if (b.right > 360.5 || b.left < -0.5) out.push(`${el.tagName}.${(el.getAttribute('class') ?? '').slice(0, 60)} L${Math.round(b.left)} R${Math.round(b.right)}`);
    });
    return out.slice(0, 12);
  });
  console.log('PROBE', lng, JSON.stringify(r));
});
