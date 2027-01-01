// p14 t5: pre-register fake staging phones (otp/request + otp/verify with consent). Usage: node p14t5-precreate.mjs +966500000160 ...
// Reads the test-support key from %LOCALAPPDATA%\dsr\secrets (never printed). Staging must be on the DEV SMS sender.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
const base = 'http://localhost:5300';
const key = readFileSync(join(process.env.LOCALAPPDATA, 'dsr', 'secrets', 'test-support-key.txt'), 'utf8').trim();
const post = async (p, b) => {
  const r = await fetch(base + p, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(b) });
  return [r.status, await r.text()];
};
for (const phone of process.argv.slice(2)) {
  if (!/^\+96650000(01[5-9]\d)$/.test(phone)) { console.log('refused (not a fake 150..199 number):', phone); continue; }
  const [s1] = await post('/api/v1/auth/otp/request', { mobile: phone, language: 'EN' });
  let code = null;
  for (let i = 0; i < 15 && !code; i++) {
    await new Promise((r) => setTimeout(r, 1000));
    const r = await fetch(`${base}/api/test-support/outbox/latest?to=${encodeURIComponent(phone)}&kind=otp`, { headers: { 'X-Test-Support-Key': key } });
    if (r.status === 200) code = (await r.json()).code;
  }
  if (!code) { console.log(phone, 'request', s1, 'no code in outbox'); continue; }
  const [s2, t2] = await post('/api/v1/auth/otp/verify', {
    mobile: phone, code, clientType: 'mobile', fullName: 'QA p14 ' + phone.slice(-3), preferredLanguage: 'EN',
    acceptTerms: true, acceptPrivacy: true, termsVersion: '1.0', privacyVersion: '1.0', marketingOptIn: false,
  });
  console.log(phone, 'request', s1, 'verify', s2, s2 >= 300 ? t2.slice(0, 120) : '');
}
