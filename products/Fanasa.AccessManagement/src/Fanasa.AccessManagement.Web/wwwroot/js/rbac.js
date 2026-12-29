(() => {
  'use strict';

  const root = document.getElementById('rbac-app');
  if (!root || root.dataset.canManage !== 'true') return;

  const API = root.dataset.api || '/api/rbac';
  const csrf = root.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
  const TABS = ['products', 'roles', 'assignments', 'simulate'];
  const STATUS = { active: 'فعال', suspended: 'معلق', inherited: 'از اشتراک/قرارداد', none: 'فعال نشده', draft: 'پیشنویس', retired: 'بازنشسته', revoked: 'لغوشده' };
  const ORIGIN = { catalog: 'استاندارد', custom: 'سازمانی' };
  const SOURCE = { manual: 'تنظیم دستی', subscription: 'اشتراک/قرارداد', none: '—' };
  const AUDIT_KIND = {
    'product.enabled': 'فعالسازی محصول', 'product.suspended': 'تعلیق محصول',
    'role.defined': 'تعریف نقش', 'role.versioned': 'نسخهٔ تازهٔ نقش',
    'assignment.created': 'تخصیص نقش', 'assignment.revoked': 'لغو تخصیص'
  };

  const state = {
    data: null,
    tab: TABS.includes(root.dataset.tab) ? root.dataset.tab : 'products',
    tenantId: root.dataset.tenant || '',
    productFilter: 'all',
    roleApp: '',
    assignmentApp: '',
    decision: null,
    auditKind: 'all',
    auditSearch: '',
    modalReturnFocus: null,
    toastTimer: null
  };

  // ------------------------------------------------------------------ DOM helpers

  function h(tag, attrs, ...children) {
    const el = document.createElement(tag);
    if (attrs) {
      for (const [key, value] of Object.entries(attrs)) {
        if (value == null || value === false) continue;
        if (key === 'class') el.className = value;
        else if (key === 'text') el.textContent = value;
        else if (key === 'dataset') Object.assign(el.dataset, value);
        else if (key.startsWith('on') && typeof value === 'function') el.addEventListener(key.slice(2).toLowerCase(), value);
        else if (['checked', 'selected', 'disabled', 'hidden', 'readOnly', 'required', 'multiple'].includes(key)) el[key] = Boolean(value);
        else if (key === 'value') el.value = value;
        else el.setAttribute(key, String(value));
      }
    }
    for (const child of children.flat(Infinity)) {
      if (child == null || child === false || child === '') continue;
      el.append(child.nodeType ? child : document.createTextNode(String(child)));
    }
    return el;
  }
  const byId = id => document.getElementById(id);
  const clear = el => { if (el) el.replaceChildren(); return el; };
  const el = (tag, cls, text) => h(tag, cls ? { class: cls } : null, text);
  const code = text => h('code', { class: 'rbac-code', dir: 'ltr' }, text == null ? '—' : String(text));
  const chip = (text, tone) => h('span', { class: 'rbac-chip rbac-chip--' + (tone || 'slate') }, text);
  const num = n => Number(n || 0).toLocaleString('fa-IR');
  const empty = message => h('div', { class: 'rbac-empty' }, message);

  function fmtDate(value, withTime = true) {
    if (!value) return '—';
    const d = new Date(value);
    if (Number.isNaN(d.getTime())) return '—';
    try {
      return new Intl.DateTimeFormat('fa-IR', withTime
        ? { calendar: 'persian', year: 'numeric', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' }
        : { calendar: 'persian', year: 'numeric', month: 'short', day: 'numeric' }).format(d);
    } catch { return d.toLocaleString('fa-IR'); }
  }
  function isoFromLocal(value) {
    if (!value) return null;
    const d = new Date(value);
    return Number.isNaN(d.getTime()) ? null : d.toISOString();
  }
  function toast(message, isError) {
    const node = byId('rbac-toast');
    if (!node) return;
    node.hidden = false;
    node.className = 'rbac-toast' + (isError ? ' rbac-toast--error' : '');
    node.textContent = message;
    if (state.toastTimer) clearTimeout(state.toastTimer);
    state.toastTimer = setTimeout(() => { node.hidden = true; }, isError ? 9000 : 6000);
  }
  function section(title, subtitle, actions, ...body) {
    return h('section', { class: 'rbac-section' },
      h('div', { class: 'rbac-section__head' },
        h('div', { class: 'rbac-section__title' }, h('h3', {}, title), subtitle ? h('p', { class: 'rbac-muted rbac-small' }, subtitle) : null),
        actions ? h('div', { class: 'rbac-section__actions' }, actions) : null),
      ...body);
  }
  function field(label, control, hint) {
    return h('label', { class: 'rbac-field' }, h('span', { class: 'rbac-label' }, label), control,
      hint ? h('small', {}, hint) : null);
  }
  function errorBox() { return h('p', { class: 'rbac-error-text', role: 'alert', hidden: true }); }
  function showFormError(form, error) {
    const box = form.querySelector('.rbac-error-text');
    if (!box) return;
    box.hidden = false;
    box.textContent = error && error.message ? error.message : String(error || 'عملیات انجام نشد.');
  }
  function setBusy(button, busy, busyText) {
    if (!button) return;
    if (busy) {
      button.dataset.label = button.textContent;
      button.disabled = true;
      button.textContent = busyText || 'در حال ذخیره…';
    } else {
      button.disabled = false;
      if (button.dataset.label) button.textContent = button.dataset.label;
    }
  }
  function table(headers, rows) {
    if (!rows.length) return empty('موردی برای نمایش وجود ندارد.');
    return h('div', { class: 'rbac-table-wrap' },
      h('table', { class: 'rbac-table' },
        h('thead', {}, h('tr', {}, headers.map(x => h('th', { scope: 'col' }, x)))),
        h('tbody', {}, rows.map(cells => h('tr', {}, cells.map(cell => h('td', {}, cell)))))));
  }

  async function api(path, options = {}) {
    const method = options.method || 'GET';
    const headers = { Accept: 'application/json', ...(options.headers || {}) };
    if (options.body) headers['Content-Type'] = 'application/json';
    if (method !== 'GET') headers['X-CSRF-TOKEN'] = csrf;
    let response;
    try { response = await fetch(API + path, { ...options, method, headers, credentials: 'same-origin' }); }
    catch { throw new Error('ارتباط با سرور برقرار نشد؛ اتصال شبکه را بررسی کنید.'); }
    let payload = null;
    if ((response.headers.get('content-type') || '').includes('application/json')) payload = await response.json().catch(() => null);
    if (!response.ok) {
      const message = payload?.error || (response.status === 403 ? 'اجازهٔ انجام این عملیات را ندارید.' : response.status === 404 ? 'رکورد مورد نظر پیدا نشد.' : 'درخواست انجام نشد؛ دوباره تلاش کنید.');
      const error = new Error(message);
      error.status = response.status;
      throw error;
    }
    return payload;
  }

  const post = (path, body) => api(path, { method: 'POST', body: JSON.stringify(body || {}) });

  // ------------------------------------------------------------------ modal / tabs

  function openModal(title, body) {
    const modal = byId('rbac-modal');
    state.modalReturnFocus = document.activeElement;
    byId('rbac-modal-title').textContent = title;
    clear(byId('rbac-modal-body')).append(body);
    modal.hidden = false;
    const dialog = modal.querySelector('.rbac-modal__dialog');
    dialog.focus();
    const focusable = dialog.querySelectorAll('input, select, textarea, button');
    if (focusable.length) focusable[0].focus();
  }
  function closeModal() {
    const modal = byId('rbac-modal');
    if (modal.hidden) return;
    modal.hidden = true;
    clear(byId('rbac-modal-body'));
    if (state.modalReturnFocus?.focus) state.modalReturnFocus.focus();
  }
  root.addEventListener('click', event => {
    if (event.target instanceof HTMLElement && event.target.dataset.closeModal) closeModal();
  });
  document.addEventListener('keydown', event => {
    const modal = byId('rbac-modal');
    if (modal.hidden) return;
    if (event.key === 'Escape') { closeModal(); return; }
    if (event.key !== 'Tab') return;
    const items = [...modal.querySelectorAll('.rbac-modal__dialog button, .rbac-modal__dialog input, .rbac-modal__dialog select, .rbac-modal__dialog textarea, .rbac-modal__dialog a[href]')]
      .filter(x => !x.disabled && x.offsetParent !== null);
    if (!items.length) return;
    const first = items[0], last = items[items.length - 1];
    if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
    else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
  });

  function setTab(tab, focus = false) {
    if (!TABS.includes(tab)) return;
    state.tab = tab;
    document.querySelectorAll('.rbac-tabs [role="tab"]').forEach(button => {
      const active = button.dataset.tab === tab;
      button.setAttribute('aria-selected', String(active));
      button.tabIndex = active ? 0 : -1;
      if (active && focus) button.focus();
    });
    TABS.forEach(name => { const panel = byId('rbac-panel-' + name); if (panel) panel.hidden = name !== tab; });
    renderPanels();
  }
  document.querySelectorAll('.rbac-tabs [role="tab"]').forEach(button => button.addEventListener('click', () => setTab(button.dataset.tab)));
  document.querySelector('.rbac-tabs')?.addEventListener('keydown', event => {
    const tabs = [...document.querySelectorAll('.rbac-tabs [role="tab"]')];
    const index = tabs.indexOf(document.activeElement);
    if (index < 0) return;
    let next = null;
    if (event.key === 'ArrowLeft') next = (index + 1) % tabs.length;
    else if (event.key === 'ArrowRight') next = (index - 1 + tabs.length) % tabs.length;
    else if (event.key === 'Home') next = 0;
    else if (event.key === 'End') next = tabs.length - 1;
    if (next == null) return;
    event.preventDefault();
    setTab(tabs[next].dataset.tab, true);
  });

  // ------------------------------------------------------------------ lookups

  const products = () => state.data?.products || [];
  const entitled = () => products().filter(x => x.entitled);
  const roles = () => state.data?.roles || [];
  const members = () => state.data?.members || [];
  const assignments = () => state.data?.assignments || [];
  const product = key => products().find(x => x.appKey === key);
  const appOptions = (all = false) => (all ? products() : entitled()).map(x => h('option', { value: x.appKey }, x.name));

  // ------------------------------------------------------------------ load / render

  async function load(tenantId) {
    const loading = byId('rbac-loading'), error = byId('rbac-error');
    loading.hidden = false; error.hidden = true;
    try {
      const query = tenantId ? '?tenantId=' + encodeURIComponent(tenantId) : '';
      state.data = await api('/overview' + query);
      state.tenantId = state.data.tenantId || '';
      renderAll();
    } catch (ex) {
      error.hidden = false;
      error.textContent = ex.status === 403
        ? 'دسترسی به این سازمان ندارید. سازمان دیگری را انتخاب کنید یا از مدیر پلتفرم نقش مؤثر IGA بگیرید.'
        : (ex.message || 'بارگذاری استودیو انجام نشد.');
      clear(byId('rbac-stats'));
      TABS.forEach(name => clear(byId('rbac-panel-' + name)));
    } finally { loading.hidden = true; }
  }

  function renderAll() {
    if (!state.data) return;
    renderTenants(); renderStats(); renderNote(); renderPanels();
  }

  function renderTenants() {
    const select = byId('rbac-tenant');
    clear(select);
    (state.data.tenants || []).forEach(t => select.append(h('option', { value: t.id, selected: t.selected }, t.name)));
    if (!(state.data.tenants || []).length) select.append(h('option', { value: '' }, 'سازمانی در دسترس نیست'));
    select.disabled = (state.data.tenants || []).length < 2;
    select.onchange = () => { if (select.value) load(select.value); };
  }

  function renderStats() {
    const stats = state.data.stats || {};
    const items = [
      ['محصولات در دسترس', stats.entitledProducts], ['نقشهای سازمانی', stats.customRoles],
      ['نقشهای استاندارد', stats.catalogRoles], ['اعضای سازمان', stats.members],
      ['تخصیص مؤثر', stats.effectiveAssignments], ['مجوزها', stats.permissions]
    ];
    clear(byId('rbac-stats')).append(...items.map(([label, value]) =>
      h('div', { class: 'rbac-stat' }, h('strong', { class: 'rbac-stat__value rbac-num' }, num(value)), h('span', { class: 'rbac-stat__label' }, label))));
  }

  function renderNote() {
    const note = byId('rbac-mode-note');
    if (!note) return;
    if (!state.data.tenantId) {
      note.hidden = false; note.className = 'rbac-banner rbac-banner--warn';
      note.textContent = 'هیچ سازمانی در دامنهٔ دسترسی شما نیست.';
      return;
    }
    if (!state.data.capabilities.canEdit) {
      note.hidden = false; note.className = 'rbac-banner rbac-banner--warn';
      note.textContent = 'دسترسی شما به این سازمان فقط خواندنی است؛ تعریف و تخصیص نیازمند مجوز مدیریت تخصیص همان سازمان است.';
    } else if (products().some(x => x.entitled && !x.ssoReady)) {
      note.hidden = false; note.className = 'rbac-banner rbac-banner--warn';
      note.textContent = 'برخی محصولات فعالاند ولی اتصال SSO آنها تأیید نشده است؛ تعریف نقش ممکن است، ولی شبیهسازی دیتاپلین منع میشود.';
    } else { note.hidden = true; }
  }

  function renderPanels() {
    if (!state.data) return;
    if (state.tab === 'products') renderProducts();
    if (state.tab === 'roles') renderRoles();
    if (state.tab === 'assignments') renderAssignments();
    if (state.tab === 'simulate') renderSimulate();
  }

  async function refresh(message) {
    try { await load(state.tenantId); if (message) toast(message); }
    catch (ex) { toast(ex.message || 'بازخوانی انجام نشد.', true); }
  }

  // ------------------------------------------------------------------ products

  function renderProducts() {
    const panel = byId('rbac-panel-products');
    const filters = h('select', { id: 'rbac-product-filter', 'aria-label': 'فیلتر محصولات' },
      h('option', { value: 'all' }, 'همهٔ محصولات'), h('option', { value: 'entitled' }, 'فعال برای سازمان'),
      h('option', { value: 'none' }, 'فعال نشده'), h('option', { value: 'suspended' }, 'معلق'));
    filters.value = state.productFilter;
    filters.onchange = () => { state.productFilter = filters.value; renderProducts(); };
    const list = products().filter(x => state.productFilter === 'all' || x.entitlement === state.productFilter
      || (state.productFilter === 'entitled' && x.entitled));
    const cards = list.map(item => {
      const tone = item.entitled ? 'teal' : item.entitlement === 'suspended' ? 'amber' : 'slate';
      return h('article', { class: 'rbac-card rbac-card--' + (item.entitled ? 'active' : item.entitlement === 'suspended' ? 'suspended' : '') },
        h('div', { class: 'rbac-card__head' },
          h('div', {}, h('div', { class: 'rbac-card__title' }, item.name), h('div', { class: 'rbac-muted rbac-small' }, code(item.appKey))),
          chip(STATUS[item.entitlement] || item.entitlement, tone)),
        h('div', { class: 'rbac-card__body' },
          h('span', {}, 'دسته: ' + (item.category || '—')),
          h('span', {}, 'منبع دسترسی: ' + (SOURCE[item.entitlementSource] || item.entitlementSource)),
          h('span', {}, 'وضعیت SSO: ' + (item.ssoReady ? 'متصل و تأییدشده' : 'نیازمند مهاجرت')),
          h('span', {}, 'نقشها: ' + num(item.catalogRoles) + ' استاندارد، ' + num(item.customRoles) + ' سازمانی'),
          h('span', {}, 'تخصیصها: ' + num(item.assignments) + ' · مجوزها: ' + num(item.permissions.length))),
        h('div', { class: 'rbac-card__foot' },
          h('button', { type: 'button', class: 'rbac-btn rbac-btn--secondary rbac-btn--sm', onclick: () => { state.roleApp = item.appKey; setTab('roles', true); } }, 'نقشها'),
          h('button', { type: 'button', class: 'rbac-btn rbac-btn--ghost rbac-btn--sm', onclick: () => { state.assignmentApp = item.appKey; setTab('assignments', true); } }, 'تخصیصها'),
          state.data.capabilities.canEdit
            ? h('button', { type: 'button', class: 'rbac-btn rbac-btn--' + (item.entitled ? 'danger' : 'primary') + ' rbac-btn--sm', onclick: () => productDialog(item) }, item.entitled ? 'تعلیق' : 'فعالسازی')
            : null));
    });
    clear(panel).append(section('محصولات سازمان',
      'محصولاتی که برای این سازمان فعالاند، امکان تعریف نقش و تخصیص دارند. اشتراک یا قرارداد فعال بهصورت خودکار بهعنوان دسترسی موروثی شناخته میشود.',
      field('نمایش', filters),
      cards.length ? h('div', { class: 'rbac-grid' }, cards) : empty('محصولی با این فیلتر یافت نشد.')));
  }

  function productDialog(item) {
    const activate = !item.entitled;
    const form = h('form', { class: 'rbac-modal__body' });
    const reason = h('textarea', { required: true, placeholder: 'دلیل تغییر وضعیت محصول…' });
    const submit = h('button', { type: 'submit', class: 'rbac-btn rbac-btn--primary' }, activate ? 'فعالسازی محصول' : 'تعلیق محصول');
    form.append(
      h('p', {}, activate ? 'محصول «' + item.name + '» برای این سازمان فعال میشود و امکان تعریف نقش و تخصیص میگیرد.'
        : 'با تعلیق، تخصیصهای مؤثر این محصول تا فعالسازی مجدد بلااثر میشوند؛ رکوردها حذف نمیشوند.'),
      field('دلیل تغییر', reason, 'بین ۳ تا ۵۰۰ نویسه؛ در ممیزی ثبت میشود.'), errorBox(),
      h('div', { class: 'rbac-form-actions' }, h('button', { type: 'button', class: 'rbac-btn rbac-btn--ghost', 'data-close-modal': 'true' }, 'انصراف'), submit));
    form.addEventListener('submit', async event => {
      event.preventDefault(); setBusy(submit, true);
      try {
        await post('/tenants/' + state.tenantId + '/products', { appKey: item.appKey, active: activate, reason: reason.value });
        closeModal(); await refresh(activate ? 'محصول فعال شد.' : 'محصول معلق شد.');
      } catch (ex) { showFormError(form, ex); } finally { setBusy(submit, false); }
    });
    openModal((activate ? 'فعالسازی ' : 'تعلیق ') + item.name, form);
  }

  // ------------------------------------------------------------------ roles

  function renderRoles() {
    const panel = byId('rbac-panel-roles');
    const choices = entitled();
    if (!state.roleApp || !choices.some(x => x.appKey === state.roleApp)) state.roleApp = choices[0]?.appKey || '';
    const select = h('select', { id: 'rbac-role-app', 'aria-label': 'انتخاب محصول' }, appOptions());
    select.value = state.roleApp;
    select.onchange = () => { state.roleApp = select.value; renderRoles(); };
    const list = roles().filter(x => x.appKey === state.roleApp);
    const rows = list.map(role => [
      h('div', {}, h('strong', {}, role.displayName), h('br'), code(role.roleKey)),
      chip(ORIGIN[role.origin] || role.origin, role.origin === 'catalog' ? 'blue' : 'violet'),
      chip(STATUS[role.status] || role.status, role.status === 'active' ? 'teal' : role.status === 'draft' ? 'amber' : 'rose'),
      h('span', { class: 'rbac-num' }, num(role.permissions.length)),
      h('span', { class: 'rbac-num' }, num(role.version)),
      h('span', { class: 'rbac-num' }, num(role.assignmentCount)),
      h('div', { class: 'rbac-section__actions' },
        h('button', { type: 'button', class: 'rbac-btn rbac-btn--ghost rbac-btn--sm', onclick: () => roleDetail(role) }, 'جزئیات'),
        state.data.capabilities.canEdit && role.origin === 'custom'
          ? h('button', { type: 'button', class: 'rbac-btn rbac-btn--secondary rbac-btn--sm', onclick: () => roleDialog(role) }, 'ویرایش / نسخهٔ تازه')
          : null,
        state.data.capabilities.canEdit && role.status === 'active'
          ? h('button', { type: 'button', class: 'rbac-btn rbac-btn--primary rbac-btn--sm', onclick: () => { state.assignmentApp = role.appKey; setTab('assignments', true); assignDialog({ roleKey: role.roleKey, appKey: role.appKey }); } }, 'تخصیص')
          : null)
    ]);
    const actions = state.data.capabilities.canEdit && choices.length
      ? h('button', { type: 'button', class: 'rbac-btn rbac-btn--primary', onclick: () => roleDialog(null) }, 'تعریف نقش سازمانی')
      : null;
    clear(panel).append(section('نقشها و مجوزها',
      'نقشهای استاندارد از کاتالوگ فابریک هویت فقطخواندنیاند؛ نقشهای سازمانی در همین سازمان نسخهبندی میشوند و کلید آنها «app-key.role-slug» است.',
      actions,
      h('div', { class: 'rbac-toolbar' }, field('محصول', select)),
      choices.length ? table(['نقش', 'منبع', 'وضعیت', 'مجوزها', 'نسخه', 'تخصیصها', 'اقدامات'], rows)
        : empty('ابتدا یک محصول را از تب «محصولات سازمان» فعال کنید.')));
  }

  function roleDetail(role) {
    openModal(role.displayName, h('div', {},
      h('dl', { class: 'rbac-detail-list' },
        ...[['کلید نقش', code(role.roleKey)], ['برنامه', code(role.appKey)], ['منبع', ORIGIN[role.origin]],
          ['وضعیت', STATUS[role.status]], ['نسخه', num(role.version)], ['الگو', role.basedOn ? code(role.basedOn) : '—'],
          ['آخرین تغییر', fmtDate(role.updatedAt)], ['توضیح', role.description || '—']]
          .map(([label, value]) => h('div', {}, h('dt', {}, label), h('dd', {}, value)))),
      h('h4', {}, 'مجوزها'),
      role.permissions.length ? h('div', { class: 'rbac-permissions' }, role.permissions.map(x => h('div', {}, code(x)))) : empty('مجوزی ثبت نشده است.')));
  }

  function roleDialog(role) {
    const choices = entitled();
    const appKey = role?.appKey || state.roleApp || choices[0]?.appKey || '';
    const item = product(appKey);
    const catalog = roles().filter(x => x.appKey === appKey);
    const known = [...new Set((item?.permissions || []).concat(...catalog.map(x => x.permissions)))].sort();
    const form = h('form', { class: 'rbac-modal__body' });
    const appSelect = h('select', { disabled: Boolean(role) }, appOptions());
    appSelect.value = appKey;
    const slug = h('input', { required: true, dir: 'ltr', placeholder: 'finance-viewer', value: role?.slug || '', disabled: Boolean(role) });
    const name = h('input', { required: true, value: role?.displayName || '' });
    const description = h('textarea', {}, role?.description || '');
    const basedOn = h('select', {}, h('option', { value: '' }, 'بدون الگو'),
      ...catalog.filter(x => x.origin === 'catalog' && x.status === 'active').map(x => h('option', { value: x.roleKey }, x.displayName)));
    if (role?.basedOn) basedOn.value = role.basedOn;
    const status = h('select', {}, ['draft', 'active', 'retired'].map(x => h('option', { value: x }, STATUS[x])));
    status.value = role?.status || 'active';
    const reason = h('textarea', { required: true, placeholder: 'دلیل تعریف یا تغییر نقش…' });
    const permissionList = h('div', { class: 'rbac-permissions' });
    const custom = h('input', { dir: 'ltr', placeholder: 'app.permission.key' });
    const selected = new Set(role?.permissions || []);
    const renderPermissions = () => {
      clear(permissionList);
      known.forEach(key => {
        const input = h('input', { type: 'checkbox', value: key, checked: selected.has(key) });
        input.addEventListener('change', () => { if (input.checked) selected.add(key); else selected.delete(key); });
        permissionList.append(h('label', { class: 'rbac-check' }, input, code(key)));
      });
      if (!known.length) permissionList.append(h('span', { class: 'rbac-muted rbac-small' }, 'مجوز شناختهشدهای برای این محصول نیست؛ میتوانید مجوز تازه اضافه کنید.'));
    };
    renderPermissions();
    const submit = h('button', { type: 'submit', class: 'rbac-btn rbac-btn--primary' }, role ? 'ذخیرهٔ نسخهٔ تازه' : 'تعریف نقش');
    appSelect.onchange = () => { state.roleApp = appSelect.value; closeModal(); renderRoles(); roleDialog(null); };
    const addCustom = h('button', { type: 'button', class: 'rbac-btn rbac-btn--ghost rbac-btn--sm', onclick: () => {
      const value = custom.value.trim().toLowerCase();
      if (!value || known.includes(value)) return;
      known.push(value); known.sort(); selected.add(value); custom.value = ''; renderPermissions();
    } }, 'افزودن مجوز');
    const keyPreview = code(appKey + '.' + (slug.value || 'role-slug'));
    form.append(
      h('p', { class: 'rbac-muted rbac-small' }, 'کلید نهایی: ', keyPreview),
      h('div', { class: 'rbac-field-grid' }, field('محصول', appSelect), field('شناسهٔ نقش', slug, 'حروف کوچک انگلیسی، رقم و خط تیره؛ پس از ساخت تغییر نمیکند.'),
        field('نام نمایشی', name), field('وضعیت', status), field('الگوی استاندارد', basedOn)),
      field('توضیح', description),
      h('div', {}, h('span', { class: 'rbac-label' }, 'مجوزها'), permissionList),
      h('div', { class: 'rbac-toolbar' }, field('مجوز تازه', custom), addCustom),
      field('دلیل تغییر', reason), errorBox(),
      h('div', { class: 'rbac-form-actions' }, h('button', { type: 'button', class: 'rbac-btn rbac-btn--ghost', 'data-close-modal': 'true' }, 'انصراف'), submit));
    slug.addEventListener('input', () => { keyPreview.textContent = appKey + '.' + (slug.value || 'role-slug'); });
    basedOn.onchange = () => {
      const source = catalog.find(x => x.roleKey === basedOn.value);
      if (!source) return;
      source.permissions.forEach(key => { if (!known.includes(key)) { known.push(key); known.sort(); } selected.add(key); });
      renderPermissions();
    };
    form.addEventListener('submit', async event => {
      event.preventDefault(); setBusy(submit, true);
      const permissions = [...permissionList.querySelectorAll('input:checked')].map(x => x.value);
      try {
        await post('/tenants/' + state.tenantId + '/roles', {
          id: role?.id || null, appKey, slug: slug.value.trim(), displayName: name.value,
          description: description.value, permissions, status: status.value,
          basedOn: basedOn.value || null, reason: reason.value
        });
        state.roleApp = appKey; closeModal(); await refresh('نقش ذخیره شد و نسخهٔ تازه ثبت شد.');
      } catch (ex) { showFormError(form, ex); } finally { setBusy(submit, false); }
    });
    openModal(role ? 'ویرایش ' + role.displayName : 'تعریف نقش سازمانی', form);
  }

  // ------------------------------------------------------------------ assignments

  function renderAssignments() {
    const panel = byId('rbac-panel-assignments');
    const choices = entitled();
    if (!state.assignmentApp || !choices.some(x => x.appKey === state.assignmentApp)) state.assignmentApp = choices[0]?.appKey || '';
    const appSelect = h('select', { id: 'rbac-assignment-app', 'aria-label': 'فیلتر محصول' }, h('option', { value: '' }, 'همهٔ محصولات'), appOptions());
    appSelect.value = state.assignmentApp;
    appSelect.onchange = () => { state.assignmentApp = appSelect.value; renderAssignments(); };
    const list = assignments().filter(x => !state.assignmentApp || x.appKey === state.assignmentApp);
    const rows = list.map(a => [
      h('div', {}, h('strong', {}, a.memberName), h('br'), h('span', { class: 'rbac-muted rbac-small' }, code(a.subject))),
      h('div', {}, a.roleName, h('br'), code(a.roleKey)),
      code(a.appKey),
      h('span', {}, fmtDate(a.validFrom, false), ' تا ', a.validTo ? fmtDate(a.validTo, false) : 'بدون پایان'),
      chip(a.status === 'active' ? (a.effective ? 'مؤثر' : 'غیرمؤثر') : STATUS[a.status],
        a.status === 'active' ? (a.effective ? 'teal' : 'amber') : 'rose'),
      h('span', { class: 'rbac-small' }, a.reason),
      state.data.capabilities.canEdit && a.status === 'active'
        ? h('button', { type: 'button', class: 'rbac-btn rbac-btn--danger rbac-btn--sm', onclick: () => revokeDialog(a) }, 'لغو')
        : '—'
    ]);
    clear(panel).append(section('تخصیص نقش به اعضا',
      'نقش فقط به عضو فعال همان سازمان و فقط برای محصول فعال تخصیص مییابد. لغو یا پایان اعتبار در ارزیابی بعدی اثر میکند.',
      state.data.capabilities.canEdit && choices.length
        ? h('button', { type: 'button', class: 'rbac-btn rbac-btn--primary', onclick: () => assignDialog(null) }, 'تخصیص نقش')
        : null,
      h('div', { class: 'rbac-toolbar' }, field('محصول', appSelect)),
      table(['عضو', 'نقش', 'محصول', 'بازهٔ اعتبار', 'اثر', 'دلیل', 'اقدامات'], rows)));
  }

  function assignDialog(preset) {
    const choices = entitled();
    if (!choices.length) { toast('ابتدا یک محصول را فعال کنید.', true); return; }
    const form = h('form', { class: 'rbac-modal__body' });
    const appSelect = h('select', {}, appOptions());
    appSelect.value = preset?.appKey || state.assignmentApp || choices[0].appKey;
    const memberSelect = h('select', {}, ...members().map(x => h('option', { value: x.subject, disabled: !x.active }, x.displayName + (x.active ? '' : ' (غیرفعال)'))));
    const memberChecks = h('div', { class: 'rbac-permissions' });
    members().filter(x => x.active).forEach(x => memberChecks.append(h('label', { class: 'rbac-check' },
      h('input', { type: 'checkbox', value: x.subject }), x.displayName)));
    const multi = h('input', { type: 'checkbox' });
    const memberField = h('div', { class: 'rbac-field' }, h('span', { class: 'rbac-label' }, 'عضو سازمان'), memberSelect);
    const multiToggle = () => {
      clear(memberField).append(h('span', { class: 'rbac-label' }, multi.checked ? 'اعضای سازمان (چند انتخاب)' : 'عضو سازمان'),
        multi.checked ? memberChecks : memberSelect);
    };
    multi.onchange = multiToggle;
    const roleSelect = h('select', {});
    const from = h('input', { type: 'datetime-local' }), to = h('input', { type: 'datetime-local' });
    const reason = h('textarea', { required: true, placeholder: 'دلیل تخصیص نقش…' });
    const fillRoles = () => {
      const key = appSelect.value;
      clear(roleSelect).append(...roles().filter(x => x.appKey === key && x.status === 'active')
        .map(x => h('option', { value: x.roleKey }, x.displayName + ' (' + ORIGIN[x.origin] + ')')));
      if (preset?.roleKey && [...roleSelect.options].some(x => x.value === preset.roleKey)) roleSelect.value = preset.roleKey;
      if (!roleSelect.options.length) roleSelect.append(h('option', { value: '' }, 'نقش فعالی برای این محصول نیست'));
    };
    appSelect.onchange = fillRoles; fillRoles();
    const submit = h('button', { type: 'submit', class: 'rbac-btn rbac-btn--primary' }, 'تخصیص نقش');
    form.append(
      h('div', { class: 'rbac-field-grid' }, field('محصول', appSelect), memberField, field('نقش', roleSelect)),
      h('label', { class: 'rbac-check' }, multi, h('span', {}, 'تخصیص همزمان به چند عضو (حداکثر ۵۰ نفر)')),
      h('div', { class: 'rbac-field-grid' }, field('آغاز اعتبار', from, 'خالی = اکنون'), field('پایان اعتبار', to, 'خالی = بدون پایان')),
      field('دلیل تخصیص', reason), errorBox(),
      h('div', { class: 'rbac-form-actions' }, h('button', { type: 'button', class: 'rbac-btn rbac-btn--ghost', 'data-close-modal': 'true' }, 'انصراف'), submit));
    form.addEventListener('submit', async event => {
      event.preventDefault(); setBusy(submit, true);
      const subjects = [...memberChecks.querySelectorAll('input:checked')].map(x => x.value);
      try {
        if (multi.checked) {
          if (!subjects.length) throw new Error('دستکم یک عضو را انتخاب کنید.');
          await post('/tenants/' + state.tenantId + '/assignments/bulk', {
            appKey: appSelect.value, roleKey: roleSelect.value, subject: '', subjects,
            validFrom: isoFromLocal(from.value), validTo: isoFromLocal(to.value), reason: reason.value
          });
        } else {
          await post('/tenants/' + state.tenantId + '/assignments', {
            appKey: appSelect.value, roleKey: roleSelect.value, subject: memberSelect.value,
            validFrom: isoFromLocal(from.value), validTo: isoFromLocal(to.value), reason: reason.value
          });
        }
        state.assignmentApp = appSelect.value; closeModal();
        await refresh(multi.checked ? `نقش به ${subjects.length} عضو تخصیص یافت.` : 'نقش به عضو تخصیص یافت.');
      } catch (ex) { showFormError(form, ex); } finally { setBusy(submit, false); }
    });
    openModal('تخصیص نقش', form);
  }

  function revokeDialog(assignment) {
    const form = h('form', { class: 'rbac-modal__body' });
    const reason = h('textarea', { required: true, placeholder: 'دلیل لغو تخصیص…' });
    const submit = h('button', { type: 'submit', class: 'rbac-btn rbac-btn--danger' }, 'لغو تخصیص');
    form.append(h('p', {}, 'تخصیص ' + code(assignment.roleKey) + ' به «' + assignment.memberName + '» لغو میشود و رکورد آن در ممیزی باقی میماند.'),
      field('دلیل لغو', reason), errorBox(),
      h('div', { class: 'rbac-form-actions' }, h('button', { type: 'button', class: 'rbac-btn rbac-btn--ghost', 'data-close-modal': 'true' }, 'انصراف'), submit));
    form.addEventListener('submit', async event => {
      event.preventDefault(); setBusy(submit, true);
      try {
        await post('/tenants/' + state.tenantId + '/assignments/' + encodeURIComponent(assignment.id) + '/revoke', { reason: reason.value });
        closeModal(); await refresh('تخصیص لغو شد.');
      } catch (ex) { showFormError(form, ex); } finally { setBusy(submit, false); }
    });
    openModal('لغو تخصیص', form);
  }

  // ------------------------------------------------------------------ simulation and audit

  function renderSimulate() {
    const panel = byId('rbac-panel-simulate');
    const memberSelect = h('select', {}, ...members().map(x => h('option', { value: x.subject }, x.displayName)));
    const appSelect = h('select', {}, appOptions(true));
    const permissionInput = h('input', { list: 'rbac-permission-list', dir: 'ltr', placeholder: 'اختیاری: app.permission.key' });
    const datalist = h('datalist', { id: 'rbac-permission-list' }, ...(state.data.permissions || []).map(x => h('option', { value: x })));
    const result = h('div', { id: 'rbac-decision-result' });
    const button = h('button', { type: 'submit', class: 'rbac-btn rbac-btn--primary' }, 'ارزیابی دسترسی مؤثر');
    const form = h('form', {},
      h('div', { class: 'rbac-field-grid' }, field('عضو سازمان', memberSelect), field('محصول', appSelect), field('مجوز درخواستی', permissionInput, 'خالی = فقط وجود نقش مؤثر بررسی میشود')),
      datalist, errorBox(), h('div', { class: 'rbac-form-actions' }, button));
    form.addEventListener('submit', async event => {
      event.preventDefault(); setBusy(button, true, 'در حال ارزیابی…');
      try {
        state.decision = await post('/tenants/' + state.tenantId + '/decisions', {
          subject: memberSelect.value, appKey: appSelect.value, permission: permissionInput.value.trim() || null
        });
        renderDecision(result, state.decision);
      } catch (ex) { showFormError(form, ex); } finally { setBusy(button, false); }
    });
    const auditSelect = h('select', { id: 'rbac-audit-kind' }, h('option', { value: 'all' }, 'همهٔ تغییرها'),
      ...Object.entries(AUDIT_KIND).map(([key, label]) => h('option', { value: key }, label)));
    auditSelect.value = state.auditKind;
    const auditSearch = h('input', { type: 'search', placeholder: 'جستوجو در شرح، دلیل یا عامل', value: state.auditSearch });
    const auditTable = h('div', { id: 'rbac-audit-table' });
    const renderAudit = () => {
      const term = state.auditSearch.trim().toLowerCase();
      const audits = (state.data.audit || []).filter(a => (state.auditKind === 'all' || a.kind === state.auditKind)
        && (!term || [a.summary, a.reason, a.actor, a.appKey].some(v => (v || '').toLowerCase().includes(term))))
        .map(a => [
          fmtDate(a.at), chip(AUDIT_KIND[a.kind] || a.kind, a.kind.includes('revoked') || a.kind.includes('suspended') ? 'amber' : 'teal'),
          a.appKey ? code(a.appKey) : '—', h('span', {}, a.summary), h('span', { class: 'rbac-small' }, a.reason), code(a.actor)
        ]);
      clear(auditTable).append(table(['زمان', 'نوع', 'محصول', 'شرح', 'دلیل', 'عامل'], audits));
    };
    auditSelect.onchange = () => { state.auditKind = auditSelect.value; renderAudit(); };
    auditSearch.oninput = () => { state.auditSearch = auditSearch.value; renderAudit(); };
    renderAudit();
    clear(panel).append(
      section('شبیهسازی تصمیم دیتاپلین', 'ارزیابی فقطخواندنی است و هیچ رکوردی نمیسازد؛ اجرای واقعی مجوز بر عهدهٔ API همان محصول است.', null, form, result),
      section('دسترسی مؤثر اعضا', 'مجوزهای مؤثر از تخصیصهای فعال، نقش فعال و محصول فعال محاسبه میشوند.', null,
        table(['عضو', 'وضعیت', 'نقشهای مؤثر', 'مجوزها'], (members()).map(m => [
          h('div', {}, h('strong', {}, m.displayName), h('br'), code(m.subject)),
          chip(m.active ? 'فعال' : 'غیرفعال', m.active ? 'teal' : 'rose'),
          h('span', { class: 'rbac-num' }, num(m.roleCount)),
          m.permissions.length ? h('div', {}, ...m.permissions.slice(0, 6).map(x => chip(x, 'blue')), m.permissions.length > 6 ? ' و ' + num(m.permissions.length - 6) + ' مورد دیگر' : '') : '—'
        ]))),
      section('ممیزی تغییرات RBAC', 'همهٔ تغییرها با عامل، دلیل و زمان در همان تراکنش فابریک ثبت شدهاند.', null,
        h('div', { class: 'rbac-toolbar' }, field('نوع تغییر', auditSelect), field('جستوجو', auditSearch)), auditTable));
    if (state.decision) renderDecision(result, state.decision);
  }

  function renderDecision(container, decision) {
    if (!container || !decision) return;
    const permit = decision.decision === 'Permit';
    clear(container).append(h('div', { class: 'rbac-decision rbac-decision--' + (permit ? 'permit' : 'deny'), role: 'status' },
      h('h4', {}, permit ? 'اجازه (Permit)' : 'منع (Deny) · ' + (decision.reason || '')),
      h('p', {}, decision.explanation),
      h('p', { class: 'rbac-small' }, 'زمان ارزیابی: ' + fmtDate(decision.at)),
      decision.roles?.length ? h('div', {}, ...decision.roles.map(x => chip(x.roleName + ' · ' + ORIGIN[x.origin], 'blue'))) : null,
      decision.permissions?.length ? h('div', { class: 'rbac-permissions', style: 'margin-top:10px;max-height:180px' },
        decision.permissions.map(x => h('div', {}, code(x)))) : null));
  }

  // ------------------------------------------------------------------ boot

  setTab(state.tab);
  load(state.tenantId);
})();
