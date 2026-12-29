// Disposable Organization.Tests --preview only. No production requests or writes.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require(process.env.FANASA_UI_PLAYWRIGHT_MODULE || 'playwright');
const origin = 'http://127.0.0.1:5198';
const output = path.resolve(process.argv[2] || '../../../../NeoCluster/.build/identity-fabric-20261228');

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
  const tab = async name => { await page.locator(`[role="tab"][data-tab="${name}"]`).click(); await page.waitForTimeout(150); };
  const waitLoaded = async () => { await page.locator('#iga-stats .iga-stat').first().waitFor({ timeout: 15000 }); await page.waitForFunction(() => document.getElementById('iga-error')?.hidden === true); };
  const modal = page.locator('#iga-modal');
  const modalSubmit = () => modal.locator('button[type="submit"]');
  const suffix = Date.now().toString().slice(-6);
  const username = 'ui.tester.' + suffix;
  const roleSlug = 'ui-auditor-' + suffix;
  const seatCode = 'IGA-UI-' + suffix;

  try {
    await check('unified IGA page loads with six KPI cards and no client errors', async () => {
      await page.goto(origin + '/Identity', { waitUntil: 'networkidle' });
      await waitLoaded();
      assert.equal(await page.locator('#iga-stats .iga-stat').count(), 6);
      assert.match(await page.locator('#iga-stats').innerText(), /برنامه‌های ثبت‌شده/);
      assert.match(await page.locator('#iga-mode-note').innerText(), /شبیه‌سازی/);
      assert.equal(new URL(page.url()).pathname, '/Identity');
    });

    await check('tabs switch panels with click and keyboard and all seven panels render', async () => {
      for (const name of ['overview', 'people', 'apps', 'org', 'access', 'plane', 'evidence']) {
        await page.locator(`[role="tab"][data-tab="${name}"]`).click();
        await page.waitForTimeout(80);
        assert.equal(await page.locator(`#panel-${name}`).isHidden(), false, name);
        assert.equal(await page.locator(`[role="tab"][data-tab="${name}"]`).getAttribute('aria-selected'), 'true');
      }
      await page.locator('[role="tab"][data-tab="overview"]').focus();
      await page.keyboard.press('ArrowLeft');
      assert.equal(await page.locator('[role="tab"][data-tab="people"]').getAttribute('aria-selected'), 'true');
      await page.keyboard.press('Home');
      assert.equal(await page.locator('[role="tab"][data-tab="overview"]').getAttribute('aria-selected'), 'true');
    });

    await check('people tab shows multi-organization identity, seat roles and effective access', async () => {
      await tab('people');
      await page.locator('#panel-people input[type="search"]').fill('علی حسینی');
      assert.match(await page.locator('#iga-people-count').innerText(), /۱ از [۰-۹]+ هویت با فیلتر «علی حسینی»/);
      await page.locator('#iga-people-list .iga-item').first().click();
      const detail = page.locator('#iga-person-detail');
      assert.match(await detail.innerText(), /علی حسینی/);
      assert.match(await detail.innerText(), /گروه توسعه سرمایه‌گذاری انتخاب/);
      assert.match(await detail.innerText(), /باسلام/);
      assert.match(await detail.innerText(), /dabir\.tenant-admin/);
      assert.match(await detail.innerText(), /نیازمند SSO/);
      assert.match(await detail.innerText(), /مدیر فناوری و محصول باسلام/);
      await page.locator('#panel-people input[type="search"]').fill('');
    });

    await check('creating an SSO user joins selected organizations and never exposes the password again', async () => {
      await tab('people');
      await page.getByRole('button', { name: 'تعریف کاربر در SSO', exact: true }).first().click();
      await modal.waitFor({ state: 'visible' });
      await modal.locator('input[name="username"]').fill(username);
      await modal.locator('input[name="displayName"]').fill('کاربر آزمایش رابط');
      await modal.locator('input[name="email"]').fill(username + '@example.test');
      await modal.locator('input[name="temporaryPassword"]').fill('UiTest!23456');
      await modal.locator('label.iga-check').filter({ hasText: 'گروه توسعه سرمایه‌گذاری انتخاب' }).locator('input').check();
      await modal.locator('label.iga-check').filter({ hasText: 'باسلام' }).locator('input').check();
      await modalSubmit().click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await page.locator('#iga-person-detail').getByRole('heading', { name: 'کاربر آزمایش رابط', exact: true }).waitFor({ timeout: 15000 });
      assert.match(await page.locator('#iga-toast').innerText(), /کاربر در SSO تعریف شد/);
      assert.match(await page.locator('#iga-person-detail').innerText(), /کاربر آزمایش رابط/);
      assert.match(await page.locator('#iga-person-detail').innerText(), /۲ سازمان/);
      assert.equal((await page.locator('#iga-person-detail').innerText()).includes('UiTest!23456'), false);
    });

    await check('apps tab lists standard roles and dynamically adds and versions a role for the selected app', async () => {
      await tab('apps');
      await page.locator('.iga-app-tile').filter({ hasText: /^دبیر/ }).click();
      assert.match(await page.locator('#panel-apps').innerText(), /dabir\.tenant-admin/);
      assert.match(await page.locator('#panel-apps').innerText(), /\{app-key\}\.\{role-slug\}/);
      await page.getByRole('button', { name: 'افزودن نقش', exact: true }).click();
      await modal.waitFor({ state: 'visible' });
      await modal.locator('input[name="slug"]').fill(roleSlug);
      await modal.locator('input[name="displayName"]').fill('حسابرس رابط');
      await modal.locator('textarea[name="description"]').fill('نقش آزمایشی برای بررسی استاندارد نام‌گذاری و نسخه‌دهی.');
      await modal.locator('textarea[name="permissions"]').fill('dabir.reports.view\ndabir.audit.read');
      await modal.locator('input[name="evidence"]').fill('identity-fabric-browser.cjs');
      await modalSubmit().click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await waitLoaded();
      const card = page.locator('.iga-role-card').filter({ hasText: 'dabir.' + roleSlug });
      await card.waitFor();
      assert.match(await card.innerText(), /حسابرس رابط/);
      assert.match(await card.innerText(), /نسخهٔ ۱/);
      await card.getByRole('button', { name: 'ویرایش نقش', exact: true }).click();
      await modal.locator('input[name="displayName"]').fill('حسابرس ارشد رابط');
      await modal.locator('input[name="reason"]').fill('افزودن خروجی گزارش در نسخهٔ دوم');
      await modalSubmit().click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      const updated = page.locator('.iga-role-card').filter({ hasText: 'dabir.' + roleSlug }).filter({ hasText: 'نسخهٔ ۲' });
      await updated.waitFor({ timeout: 15000 });
      assert.match(await updated.innerText(), /حسابرس ارشد رابط/);
      assert.match(await updated.innerText(), /نسخهٔ ۲/);
    });

    await check('apps tab exposes SSO migration status and evidence without claiming connection', async () => {
      await page.locator('.iga-app-tile').filter({ hasText: /^سیمرغ/ }).click();
      const panel = page.locator('#panel-apps');
      assert.match(await panel.innerText(), /مهاجرت SSO لازم/);
      assert.match(await panel.innerText(), /ثبت شاهد اتصال SSO/);
      assert.match(await panel.innerText(), /OIDC\/PKCE پیاده شد/);
    });

    await check('organization tab defaults to the holding chart and shows seat-derived role bindings', async () => {
      await tab('org');
      const holdingTab = page.locator('.iga-org-tab').filter({ hasText: 'گروه توسعه سرمایه‌گذاری انتخاب' });
      assert.equal(await holdingTab.getAttribute('aria-pressed'), 'true');
      const panel = page.locator('#panel-org');
      assert.match(await panel.innerText(), /مدیرعامل گروه/);
      assert.match(await panel.innerText(), /محمدرضا دیانی/);
      assert.match(await panel.innerText(), /simorgh\.ceo/);
      assert.match(await panel.innerText(), /چارت نمونه/);
      await page.locator('.iga-seat').filter({ hasText: 'مدیر امنیت و زیرساخت' }).click();
      assert.match(await page.locator('#iga-seat-detail').innerText(), /مرتضی سرلک/);
      assert.match(await page.locator('#iga-seat-detail').innerText(), /access\.security-admin/);
    });

    await check('seat can be created, bound to an app role, assigned to a person and ended through the UI', async () => {
      await page.getByRole('button', { name: 'افزودن سیت', exact: true }).click();
      await modal.waitFor({ state: 'visible' });
      await modal.locator('input[name="name"]').fill('سیت آزمایش رابط');
      await modal.locator('input[name="code"]').fill(seatCode);
      await modal.locator('input[name="capacity"]').fill('1');
      await modal.locator('input[name="reason"]').fill('آزمون رابط ایجاد سیت پویا');
      await modalSubmit().click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await page.locator('#iga-seat-detail').getByRole('heading', { name: 'سیت آزمایش رابط', exact: true }).waitFor({ timeout: 15000 });
      assert.match(await page.locator('#iga-seat-detail').innerText(), new RegExp(seatCode));

      await page.locator('#iga-seat-detail').getByRole('button', { name: 'افزودن نقش به سیت', exact: true }).click();
      await modal.waitFor({ state: 'visible' });
      await modal.locator('select[name="appKey"]').selectOption('dabir');
      await modal.locator('select[name="roleKey"]').selectOption('dabir.observer');
      await modal.locator('input[name="reason"]').fill('آزمون رابط اتصال نقش به سیت');
      await modalSubmit().click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await page.locator('#iga-seat-detail .iga-binding-row').filter({ hasText: 'dabir.observer' }).waitFor({ timeout: 15000 });
      assert.match(await page.locator('#iga-seat-detail').innerText(), /dabir\.observer/);

      await page.locator('#iga-seat-detail').getByRole('button', { name: 'انتصاب فرد به این سیت', exact: true }).click();
      await modal.waitFor({ state: 'visible' });
      await modal.locator('select[name="subject"]').selectOption({ label: 'سارا امینی — s.amini' });
      await modal.locator('input[name="reason"]').fill('آزمون رابط انتصاب در سیت');
      await modalSubmit().click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      const detail = page.locator('#iga-seat-detail');
      await detail.locator('.iga-binding-row').filter({ hasText: 'سارا امینی' }).filter({ hasText: 'فعال' }).waitFor({ timeout: 15000 });
      assert.match(await detail.innerText(), /سارا امینی/);
      assert.match(await detail.innerText(), /انتصاب فعال/);
      const endButton = detail.getByRole('button', { name: 'پایان انتصاب', exact: true }).first();
      await endButton.click();
      await modal.waitFor({ state: 'visible' });
      await modal.locator('input[name="reason"]').fill('آزمون رابط پایان انتصاب');
      await modalSubmit().click();
      await modal.waitFor({ state: 'hidden', timeout: 15000 });
      await page.locator('#iga-seat-detail').getByText('این سیت هنوز متصدی فعالی ندارد.').waitFor({ timeout: 15000 });
      assert.equal((await page.locator('#iga-seat-detail').innerText()).includes('سارا امینی'), false);
      assert.match(await page.locator('#iga-toast').innerText(), /انتصاب پایان یافت/);
    });

    await check('selecting an app exposes only its roles and direct assignment updates effective access', async () => {
      await tab('access');
      const selects = page.locator('#panel-access select');
      await selects.nth(0).selectOption({ label: 'گروه توسعه سرمایه‌گذاری انتخاب' });
      await page.waitForTimeout(150);
      await page.locator('#panel-access select').nth(1).selectOption({ label: 'کاربر آزمایش رابط — ' + username });
      await page.waitForTimeout(150);
      await page.locator('#panel-access select').nth(2).selectOption('dabir');
      await page.waitForTimeout(150);
      const roleChecks = page.locator('#iga-access-roles input[type="checkbox"]');
      assert.ok(await roleChecks.count() >= 10, 'dabir roles should populate the checklist');
      const memberLabel = page.locator('#iga-access-roles label.iga-check').filter({ hasText: 'dabir.member' });
      await memberLabel.locator('input').check();
      await page.locator('#iga-access-form input[name="reason"]').fill('آزمون رابط تخصیص مستقیم نقش عضو کارتابل');
      await page.locator('#iga-access-form button[type="submit"]').click();
      await page.waitForFunction(() => !document.getElementById('iga-toast')?.hidden && /تخصیص مستقیم ثبت شد/.test(document.getElementById('iga-toast')?.textContent || ''), null, { timeout: 15000 });
      await page.locator('#panel-access .iga-binding-row').filter({ hasText: 'dabir.member' }).first().waitFor({ timeout: 15000 });
      const accessText = await page.locator('#panel-access').innerText();
      assert.match(accessText, /dabir\.member/);
      assert.match(accessText, /دسترسی مؤثر این کاربر/);
      assert.equal(await page.locator('#iga-access-roles label.iga-check').filter({ hasText: 'dabir.member' }).locator('input').isDisabled(), true);
    });

    await check('data plane evaluator distinguishes permit, SSO-blocked deny and permission deny', async () => {
      await tab('plane');
      const form = page.locator('#iga-decision-form');
      await form.locator('select[name="subject"]').selectOption('a.hosseini');
      await form.locator('select[name="appKey"]').selectOption('dabir');
      await form.locator('select[name="tenantId"]').selectOption({ label: 'باسلام (گروه انتخاب)' });
      await form.locator('input[name="permission"]').fill('dabir.workspace.manage');
      await form.locator('button[type="submit"]').click();
      await page.locator('#iga-plane-result .iga-decision--permit').waitFor({ timeout: 15000 });
      let result = await page.locator('#iga-plane-result').innerText();
      assert.match(result, /Permit/);
      assert.match(result, /dabir\.tenant-admin/);
      assert.match(result, /مدیر فناوری و محصول باسلام/);

      await form.locator('select[name="appKey"]').selectOption('simorgh');
      await form.locator('select[name="tenantId"]').selectOption({ label: 'گروه توسعه سرمایه‌گذاری انتخاب' });
      await form.locator('input[name="permission"]').fill('');
      await form.locator('button[type="submit"]').click();
      await page.locator('#iga-plane-result .iga-decision--deny').waitFor({ timeout: 15000 });
      result = await page.locator('#iga-plane-result').innerText();
      assert.match(result, /sso-migration-required/);
      assert.match(result, /SSO/);

      await form.locator('select[name="subject"]').selectOption({ label: 'کاربر آزمایش رابط — ' + username });
      await form.locator('select[name="appKey"]').selectOption('dabir');
      await form.locator('select[name="tenantId"]').selectOption({ label: 'گروه توسعه سرمایه‌گذاری انتخاب' });
      await form.locator('input[name="permission"]').fill('dabir.workspace.manage');
      await form.locator('button[type="submit"]').click();
      await page.waitForFunction(() => /permission-not-granted/.test(document.getElementById('iga-plane-result')?.textContent || ''), null, { timeout: 15000 });
      result = await page.locator('#iga-plane-result').innerText();
      assert.match(result, /permission-not-granted/);
      assert.match(await page.locator('#panel-plane').innerText(), /mock evidence/);
    });

    await check('evidence tab filters audit by kind and search and exposes source limitations', async () => {
      await tab('evidence');
      const panel = page.locator('#panel-evidence');
      assert.match(await panel.innerText(), /شواهد ممیزی IGA/);
      await panel.locator('select').selectOption('direct.assigned');
      await page.waitForTimeout(100);
      assert.match(await panel.locator('#iga-audit-table').innerText(), /direct\.assigned/);
      assert.equal((await panel.locator('#iga-audit-table').innerText()).includes('role.saved'), false);
      await panel.locator('input[type="search"]').fill('کاربر آزمایش رابط');
      await page.waitForTimeout(100);
      assert.match(await panel.locator('#iga-audit-table').innerText(), /کاربر آزمایش رابط/);
      assert.match(await panel.locator('#iga-audit-table').innerText(), /dabir\.member/);
      await panel.locator('select').selectOption('all');
      await panel.locator('input[type="search"]').fill('');
      const text = await panel.innerText();
      assert.match(text, /D:\/sjvs\/Projects\/Fanasa\/Simorgh\/src\/lib\/auth\/rbac\.ts/);
      assert.match(text, /چارت رسمی مصوب گروه توسعه سرمایه‌گذاری انتخاب در این workspace یافت نشد/);
    });

    await check('legacy placeholder routes and landing redirect into the unified IGA tabs', async () => {
      await page.goto(origin + '/', { waitUntil: 'networkidle' });
      await page.waitForURL('**/Identity');
      await waitLoaded();
      await page.goto(origin + '/Users', { waitUntil: 'networkidle' });
      await waitLoaded();
      assert.equal(await page.locator('[role="tab"][data-tab="people"]').getAttribute('aria-selected'), 'true');
      await page.goto(origin + '/Roles', { waitUntil: 'networkidle' });
      await waitLoaded();
      assert.equal(await page.locator('[role="tab"][data-tab="apps"]').getAttribute('aria-selected'), 'true');
      await page.goto(origin + '/Tenants', { waitUntil: 'networkidle' });
      await waitLoaded();
      assert.equal(await page.locator('[role="tab"][data-tab="org"]').getAttribute('aria-selected'), 'true');
    });

    await check('desktop and mobile layouts have no horizontal overflow and screenshots are captured', async () => {
      await page.goto(origin + '/Identity', { waitUntil: 'networkidle' });
      await waitLoaded();
      for (const [label, width, height] of [['desktop', 1440, 1000], ['tablet', 768, 1024], ['mobile', 390, 844], ['narrow', 375, 812]]) {
        await page.setViewportSize({ width, height });
        await page.evaluate(() => document.fonts.ready);
        for (const name of ['overview', 'people', 'apps', 'org', 'access', 'plane', 'evidence']) {
          await tab(name);
          const layout = await page.evaluate(() => ({ client: document.documentElement.clientWidth, scroll: document.documentElement.scrollWidth }));
          assert.ok(layout.scroll <= layout.client, `${label}/${name} overflow: ${JSON.stringify(layout)}`);
          if (['overview', 'people', 'org', 'access', 'plane'].includes(name) || width >= 768) {
            await page.screenshot({ path: path.join(output, `iga-${name}-${label}.png`), fullPage: name !== 'evidence' });
          }
        }
        await tab('overview');
        await page.screenshot({ path: path.join(output, `iga-overview-${label}.png`), fullPage: true });
      }
    });

    assert.deepEqual(blocked, []);
    assert.deepEqual(errors, []);
    fs.writeFileSync(path.join(output, 'identity-fabric-browser-results.json'), JSON.stringify({ fixtureOnly: true, operationalAcceptance: false, checks, blocked, errors }, null, 2));
    console.log(`\n${checks.length} browser checks passed. Evidence: ${output}`);
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
