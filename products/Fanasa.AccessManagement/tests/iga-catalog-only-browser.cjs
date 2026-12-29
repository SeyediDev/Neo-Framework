// Disposable Organization.Tests --preview -- FANASA_PREVIEW_CATALOG_ONLY=1 only.
// Reproduces the real deployment shape: catalog bootstrapped, no demo identities, decision combobox must still work.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require(process.env.FANASA_UI_PLAYWRIGHT_MODULE || 'playwright');
const origin = 'http://127.0.0.1:5198';
const output = path.resolve(process.argv[2] || path.join(__dirname, '..', '..', '..', '.build', 'iga-catalog-only-ui'));

(async () => {
  fs.mkdirSync(output, { recursive: true });
  const browser = await chromium.launch({ channel: 'chrome', headless: true });
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, serviceWorkers: 'block' });
  const blocked = [], errors = [], checks = [];
  await context.route('**/*', route => {
    const req = route.request();
    if (new URL(req.url()).origin === origin && ['GET', 'POST'].includes(req.method())) return route.continue();
    blocked.push(req.method() + ' ' + new URL(req.url()).origin); return route.abort();
  });
  const page = await context.newPage();
  page.on('pageerror', error => errors.push(error.message));
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()); });
  const check = async (name, action) => { await action(); checks.push(name); console.log('PASS ' + name); };

  try {
    await check('catalog-only overview has no demo identities but exposes authoritative member subjects', async () => {
      const response = await page.request.get(origin + '/api/iga/overview');
      assert.equal(response.status(), 200);
      const data = await response.json();
      assert.equal(data.seedData, false);
      assert.equal(data.identities.length, 0);
      assert.ok(data.subjects.some(x => x.subject === 'demo-member' && x.hasIgaIdentity === false));
    });

    await check('data plane decision combobox is populated from memberships', async () => {
      await page.goto(origin + '/Identity?tab=plane', { waitUntil: 'networkidle' });
      await page.locator('#iga-decision-form').waitFor({ timeout: 15000 });
      const options = await page.locator('#iga-plane-subject option').allTextContents();
      assert.ok(options.length > 0, 'subject combobox must not be empty');
      assert.match(options.join(' | '), /عضو سازمان|عضو نمونه/);
      assert.equal(await page.locator('#iga-plane-subject-free').count(), 1);
      assert.equal(await page.locator('#iga-error').isHidden(), true);
    });

    await check('evaluating a membership-only subject returns a decision instead of identity-not-found', async () => {
      const form = page.locator('#iga-decision-form');
      await form.locator('select[name="subject"]').selectOption('demo-member');
      await form.locator('select[name="appKey"]').selectOption('dabir');
      await form.locator('button[type="submit"]').click();
      await page.locator('#iga-plane-result .iga-decision').waitFor({ timeout: 15000 });
      const text = await page.locator('#iga-plane-result').innerText();
      assert.match(text, /Deny|اجازه/);
      assert.equal(text.includes('identity-not-found'), false);
      assert.match(text, /demo-member/);
    });

    await check('free-text subject can be evaluated without any registered identity', async () => {
      const form = page.locator('#iga-decision-form');
      await page.locator('#iga-plane-subject-free').fill('external-subject-123');
      await form.locator('button[type="submit"]').click();
      await page.waitForFunction(() => document.getElementById('iga-plane-result')?.textContent?.includes('external-subject-123'));
      assert.match(await page.locator('#iga-plane-result').innerText(), /identity-not-found/);
      await page.locator('#iga-plane-subject-free').fill('');
    });

    await check('no client errors and no external requests', async () => {
      assert.deepEqual(errors, []);
      assert.deepEqual(blocked, []);
    });

    fs.writeFileSync(path.join(output, 'iga-catalog-only-results.json'), JSON.stringify({ checks, errors, blocked }, null, 2));
    console.log(`${checks.length} browser checks passed.`);
  } finally {
    await page.screenshot({ path: path.join(output, 'iga-catalog-only-plane.png'), fullPage: true });
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
