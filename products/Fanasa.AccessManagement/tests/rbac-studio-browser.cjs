// Disposable Organization.Tests --preview only. Verifies the tenant/product RBAC studio in a real browser.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require(process.env.FANASA_UI_PLAYWRIGHT_MODULE || 'playwright');
const origin = 'http://127.0.0.1:5198';
const output = path.resolve(process.argv[2] || path.join(__dirname, '..', '..', '..', '.build', 'rbac-studio-ui'));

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
  const tab = async name => { await page.locator(`[role="tab"][data-tab="${name}"]`).click(); await page.waitForTimeout(120); };
  const modal = page.locator('#rbac-modal');
  const suffix = Date.now().toString().slice(-6);
  const slug = 'ui-viewer-' + suffix;

  try {
    await check('RBAC studio loads with six KPI cards and a tenant selector', async () => {
      await page.goto(origin + '/Rbac', { waitUntil: 'networkidle' });
      await page.locator('#rbac-stats .rbac-stat').first().waitFor({ timeout: 15000 });
      assert.equal(await page.locator('#rbac-stats .rbac-stat').count(), 6);
      assert.ok((await page.locator('#rbac-tenant option').count()) >= 2);
      assert.equal(await page.locator('#rbac-error').isHidden(), true);
      assert.match(await page.locator('#rbac-app h2').first().innerText(), /تعریف دسترسی/);
    });

    await check('tabs and keyboard navigation switch all four panels', async () => {
      for (const name of ['products', 'roles', 'assignments', 'simulate']) {
        await page.locator(`[role="tab"][data-tab="${name}"]`).click();
        assert.equal(await page.locator(`#rbac-panel-${name}`).isHidden(), false, name);
        assert.equal(await page.locator(`[role="tab"][data-tab="${name}"]`).getAttribute('aria-selected'), 'true');
      }
      await page.locator('[role="tab"][data-tab="products"]').focus();
      await page.keyboard.press('ArrowLeft');
      assert.equal(await page.locator('[role="tab"][data-tab="roles"]').getAttribute('aria-selected'), 'true');
      await page.keyboard.press('End');
      assert.equal(await page.locator('[role="tab"][data-tab="simulate"]').getAttribute('aria-selected'), 'true');
      await tab('products');
    });

    await check('product activation dialog entitles a product and writes a toast', async () => {
      const card = page.locator('.rbac-card', { has: page.getByText('دبیر', { exact: true }) }).first();
      await card.getByRole('button', { name: 'فعالسازی' }).click();
      await modal.waitFor({ state: 'visible' });
      await modal.locator('textarea').fill('فعالسازی محصول دبیر برای آزمایش رابط');
      await modal.locator('button[type="submit"]').click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await page.locator('#rbac-toast').waitFor({ state: 'visible', timeout: 15000 });
      assert.match(await page.locator('#rbac-toast').innerText(), /محصول فعال شد/);
      const entitled = page.locator('.rbac-card--active', { has: page.getByText('دبیر', { exact: true }) });
      await entitled.waitFor({ timeout: 10000 });
      assert.match(await entitled.innerText(), /تنظیم دستی|اشتراک/);
    });

    await check('modal closes with Escape and restores focus', async () => {
      const card = page.locator('.rbac-card--active', { has: page.getByText('دبیر', { exact: true }) }).first();
      const trigger = card.getByRole('button', { name: 'تعلیق' });
      await trigger.click();
      await modal.waitFor({ state: 'visible' });
      await page.keyboard.press('Escape');
      await modal.waitFor({ state: 'hidden' });
      assert.equal(await trigger.evaluate(x => x === document.activeElement), true);
    });

    await check('organization role is defined with permissions and appears in the role table', async () => {
      await tab('roles');
      await page.getByRole('button', { name: 'تعریف نقش سازمانی' }).click();
      await modal.waitFor({ state: 'visible' });
      assert.match(await modal.innerText(), /dabir/);
      await modal.locator('input[placeholder="finance-viewer"]').fill(slug);
      await modal.locator('input[required]:not([placeholder])').first().fill('بینندهٔ آزمایشی');
      const boxes = modal.locator('.rbac-permissions input[type="checkbox"]');
      assert.ok((await boxes.count()) > 0);
      await boxes.first().check();
      await modal.locator('textarea').last().fill('تعریف نقش سازمانی از رابط کاربری');
      await modal.locator('button[type="submit"]').click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await page.waitForFunction(s => document.getElementById('rbac-panel-roles')?.textContent?.includes(s), 'dabir.' + slug);
      assert.match(await page.locator('#rbac-panel-roles').innerText(), new RegExp(slug));
      await page.waitForFunction(() => document.getElementById('rbac-toast')?.textContent?.includes('نسخهٔ تازه'));
      assert.match(await page.locator('#rbac-toast').innerText(), /نسخهٔ تازه/);    });

    await check('assignment dialog assigns the role to a member', async () => {
      await tab('assignments');
      await page.getByRole('button', { name: 'تخصیص نقش', exact: true }).click();
      await modal.waitFor({ state: 'visible' });
      await modal.locator('select').last().selectOption('dabir.' + slug);
      await modal.locator('textarea').fill('تخصیص آزمایشی نقش سازمانی');
      await modal.locator('button[type="submit"]').click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await page.waitForFunction(s => document.getElementById('rbac-panel-assignments')?.textContent?.includes(s), 'dabir.' + slug);
      assert.match(await page.locator('#rbac-panel-assignments').innerText(), /مؤثر/);
      assert.match(await page.locator('#rbac-panel-assignments').innerText(), new RegExp(slug));
    });

    await check('simulation renders a permit decision and effective role sources', async () => {
      await tab('simulate');
      const form = page.locator('#rbac-panel-simulate form').first();
      await form.locator('select').first().selectOption({ index: 0 });
      await form.locator('select').nth(1).selectOption('dabir');
      await form.locator('button[type="submit"]').click();
      await page.locator('#rbac-decision-result .rbac-decision').waitFor({ timeout: 15000 });
      const text = await page.locator('#rbac-decision-result').innerText();
      assert.ok(/اجازه \(Permit\)|منع \(Deny\)/.test(text));
      assert.match(await page.locator('#rbac-panel-simulate').innerText(), /ممیزی تغییرات RBAC/);
    });

    await check('revoking an assignment removes its effective flag', async () => {
      await tab('assignments');
      const row = page.locator('#rbac-panel-assignments tbody tr').first();
      await row.getByRole('button', { name: 'لغو' }).click();
      await modal.waitFor({ state: 'visible' });
      await modal.locator('textarea').fill('پایان آزمایش تخصیص');
      await modal.locator('button[type="submit"]').click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await page.waitForFunction(() => document.getElementById('rbac-panel-assignments')?.textContent?.includes('لغوشده'));
      assert.match(await page.locator('#rbac-panel-assignments').innerText(), /لغوشده/);
    });

    await check('bulk assignment and audit filtering work together', async () => {
      await tab('assignments');
      await page.getByRole('button', { name: 'تخصیص نقش', exact: true }).click();
      await modal.waitFor({ state: 'visible' });
      await modal.getByText('تخصیص همزمان به چند عضو').click();
      const checks = modal.locator('.rbac-permissions input[type="checkbox"]');
      await checks.nth(0).check();
      await checks.nth(1).check();
      await modal.locator('select').last().selectOption('dabir.tenant-admin');
      await modal.locator('textarea').fill('تخصیص گروهی آزمایشی');
      await modal.locator('button[type="submit"]').click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await page.waitForFunction(() => document.getElementById('rbac-toast')?.textContent?.includes('عضو تخصیص یافت'));
      assert.match(await page.locator('#rbac-toast').innerText(), /نقش به 2 عضو/);
      await tab('simulate');
      await page.locator('#rbac-audit-kind').selectOption('product.enabled');
      assert.match(await page.locator('#rbac-audit-table').innerText(), /فعالسازی محصول/);
      assert.equal((await page.locator('#rbac-audit-table').innerText()).includes('تعریف نقش'), false);
      await page.locator('#rbac-audit-kind').selectOption('all');
      await page.locator('input[type="search"]').fill('تخصیص گروهی آزمایشی');
      await page.waitForTimeout(120);
      assert.match(await page.locator('#rbac-audit-table').innerText(), /تخصیص گروهی آزمایشی/);
    });

    await check('tenant selector switches the scoped view without client errors', async () => {
      const options = await page.locator('#rbac-tenant option').all();
      const values = [];
      for (const option of options) values.push(await option.getAttribute('value'));
      const current = await page.locator('#rbac-tenant').inputValue();
      await page.locator('#rbac-tenant').selectOption(values.find(x => x !== current) || values[0]);
      await page.locator('#rbac-stats .rbac-stat').first().waitFor({ timeout: 15000 });
      assert.match(await page.locator('#rbac-stats').innerText(), /محصولات در دسترس/);
      assert.equal(await page.locator('#rbac-error').isHidden(), true);
    });

    await check('no horizontal overflow at 375, 390, 768 and 1440 pixels', async () => {
      for (const width of [375, 390, 768, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        await page.waitForTimeout(120);
        const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        assert.ok(overflow <= 1, `overflow ${overflow}px at ${width}`);
      }
      await page.screenshot({ path: path.join(output, 'rbac-studio-mobile.png'), fullPage: true });
    });

    await check('no client errors and no external requests', async () => {
      assert.deepEqual(errors, []);
      assert.deepEqual(blocked, []);
    });

    fs.writeFileSync(path.join(output, 'rbac-studio-browser-results.json'), JSON.stringify({ checks, errors, blocked }, null, 2));
    console.log(`${checks.length} browser checks passed.`);
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
