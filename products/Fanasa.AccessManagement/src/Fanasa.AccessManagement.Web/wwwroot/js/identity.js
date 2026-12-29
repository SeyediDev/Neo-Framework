(() => {
  'use strict';

  const root = document.getElementById('iga-app');
  if (!root) return;
  if (root.dataset.canManage !== 'true') return;

  const API = root.dataset.api || '/api/iga';
  const csrf = root.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
  const TABS = ['overview', 'people', 'apps', 'org', 'access', 'plane', 'evidence'];
  const ROLE_STATUS = { active: 'فعال', draft: 'پیش‌نویس', retired: 'بازنشسته' };
  const SOURCE = { seat: 'سیت سازمانی', direct: 'تخصیص مستقیم', rbac: 'استودیوی RBAC' };
  const DECISION = { Permit: 'اجازه (Permit)', Deny: 'منع (Deny)' };
  const KIND_TONES = { 'seed.completed': 'violet', 'app.registered': 'lapis', 'app.sso-updated': 'teal', 'role.defined': 'teal', 'role.saved': 'teal', 'identity.created': 'lapis', 'seat.created': 'blue', 'seat.binding.created': 'violet', 'seat.binding.revoked': 'amber', 'seat.assigned': 'teal', 'seat.assignment.ended': 'amber', 'direct.assigned': 'teal', 'direct.revoked': 'rose' };

  const state = {
    data: null,
    tab: TABS.includes(root.dataset.tab) ? root.dataset.tab : 'overview',
    selectedPerson: null,
    selectedApp: null,
    selectedOrg: null,
    selectedSeat: null,
    peopleSearch: '',
    accessChecked: new Set(),
    accessSubject: null,
    accessTenant: null,
    accessApp: null,
    lastDecision: null,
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
  function clear(el) { if (el) el.replaceChildren(); return el; }
  const el = (tag, cls, text) => h(tag, cls ? { class: cls } : null, text);
  const code = (text, cls) => h('code', { class: 'iga-code ' + (cls || ''), dir: 'ltr' }, text == null ? '—' : String(text));
  const chip = (text, tone) => h('span', { class: 'iga-chip iga-chip--' + (tone || 'slate') }, text);
  const num = n => Number(n || 0).toLocaleString('fa-IR');
  const pct = (a, b) => b ? Math.round((a / b) * 100) + '٪' : '۰٪';

  function fmtDate(value, withTime = true) {
    if (!value) return '—';
    const d = new Date(value);
    if (Number.isNaN(d.getTime())) return '—';
    try {
      return new Intl.DateTimeFormat('fa-IR', withTime
        ? { calendar: 'persian', year: 'numeric', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' }
        : { calendar: 'persian', year: 'numeric', month: 'short', day: 'numeric' }).format(d);
    } catch {
      return d.toLocaleString('fa-IR');
    }
  }
  function toLocalInput(date, withSeconds = false) {
    const d = date instanceof Date ? date : new Date(date);
    const pad = n => String(n).padStart(2, '0');
    return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()) + 'T' + pad(d.getHours()) + ':' + pad(d.getMinutes()) + (withSeconds ? ':' + pad(d.getSeconds()) : '');
  }
  function isoFromLocal(value) {
    if (!value) return null;
    const d = new Date(value);
    return Number.isNaN(d.getTime()) ? null : d.toISOString();
  }
  function initials(name) {
    const parts = String(name || '؟').trim().split(/\s+/).filter(Boolean);
    return (parts[0]?.[0] || '؟') + (parts.length > 1 ? (parts[parts.length - 1]?.[0] || '') : '');
  }
  function toast(message, isError) {
    const node = byId('iga-toast');
    if (!node) return;
    node.hidden = false;
    node.className = 'iga-toast' + (isError ? ' iga-toast--error' : '');
    node.textContent = message;
    if (state.toastTimer) clearTimeout(state.toastTimer);
    state.toastTimer = setTimeout(() => { node.hidden = true; }, isError ? 9000 : 6000);
  }
  function empty(message) { return h('div', { class: 'iga-empty' }, message); }
  function section(title, subtitle, actions, ...body) {
    return h('section', { class: 'iga-section' },
      h('div', { class: 'iga-section__head' },
        h('div', { class: 'iga-section__title' }, h('h3', {}, title), subtitle ? h('p', { class: 'iga-muted' }, subtitle) : null),
        actions ? h('div', { class: 'iga-section__actions' }, actions) : null),
      ...body);
  }
  function detailGrid(items) {
    return h('dl', { class: 'iga-detail-list' }, items.map(([label, value]) => h('div', {}, h('dt', {}, label), h('dd', {}, value == null || value === '' ? '—' : value))));
  }
  function field(label, control, hint) {
    return h('label', { class: 'iga-field' }, h('span', { class: 'iga-label' }, label), control, hint ? h('small', {}, hint) : null);
  }
  function check(label, input) {
    return h('label', { class: 'iga-check' }, input, h('span', {}, label));
  }
  function errorBox() { return h('p', { class: 'iga-error-text', role: 'alert', hidden: true }); }
  function showFormError(form, error) {
    const box = form.querySelector('.iga-error-text');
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

  // ------------------------------------------------------------------ API and lookups

  async function api(path, options = {}) {
    const method = options.method || 'GET';
    const headers = { Accept: 'application/json', ...(options.headers || {}) };
    if (options.body) headers['Content-Type'] = 'application/json';
    if (method !== 'GET') headers['X-CSRF-TOKEN'] = csrf;
    let response;
    try {
      response = await fetch(API + path, { ...options, method, headers, credentials: 'same-origin' });
    } catch {
      throw new Error('ارتباط با سرور برقرار نشد؛ اتصال شبکه را بررسی کنید.');
    }
    let payload = null;
    const contentType = response.headers.get('content-type') || '';
    if (contentType.includes('application/json')) payload = await response.json().catch(() => null);
    if (!response.ok) {
      const message = payload?.error || (response.status === 403 ? 'اجازهٔ انجام این عملیات را ندارید.' : response.status === 404 ? 'رکورد مورد نظر پیدا نشد.' : 'درخواست انجام نشد؛ دوباره تلاش کنید.');
      const error = new Error(message);
      error.status = response.status;
      throw error;
    }
    return payload;
  }
  const post = (path, body) => api(path, { method: 'POST', body: JSON.stringify(body) });

  const d = () => state.data || { identities: [], applications: [], roles: [], organizations: [], seatBindings: [], directAssignments: [], audit: [], loginEvents: [], stats: {}, evidenceSources: [] };
  const accessInfo = () => d().access || { isPlatformAdmin: false, canRead: true, canManageRoles: false, canManageIdentities: false, canManageApps: false, assignmentTenantIds: [] };
  const canAssign = tenantId => { const a = accessInfo(); return Boolean(a.isPlatformAdmin || (a.assignmentTenantIds || []).includes(tenantId)); };
  const directoryReady = () => { const dir = d().directory || {}; return dir.mode === 'keycloak-admin' ? dir.ready !== false : dir.mode === 'mock'; };
  const canCreateIdentity = () => accessInfo().canManageIdentities && directoryReady();
  const findIdentity = subject => d().identities.find(x => x.subject === subject) || null;
  const findApp = key => d().applications.find(x => x.key === key) || null;
  const findRole = key => d().roles.find(x => x.roleKey === key) || null;
  const findOrg = id => d().organizations.find(x => x.tenantId === id) || null;
  const findOrgByKey = key => d().organizations.find(x => x.tenantKey === key) || null;
  const tenantName = id => findOrg(id)?.tenantName || '—';
  const orgForSubject = (identity, tenantId) => identity?.organizations?.find(x => x.tenantId === tenantId) || null;
  const sourceLabel = grant => grant.source === 'seat'
    ? 'سیت: ' + (grant.seatName || '—') + (grant.unitName ? ' · ' + grant.unitName : '')
    : 'تخصیص مستقیم';
  function flattenUnits(units, depth = 0, out = []) {
    for (const unit of units || []) {
      out.push({ id: unit.id, name: unit.name, code: unit.code, depth });
      flattenUnits(unit.children, depth + 1, out);
    }
    return out;
  }
  function allSeats(org) {
    const result = [];
    const walk = units => {
      for (const unit of units || []) {
        for (const seat of unit.seats || []) result.push({ ...seat, unitName: unit.name, unitCode: unit.code, unitKind: unit.kind });
        walk(unit.children);
      }
    };
    walk(org?.units);
    return result;
  }
  function appRoles(appKey) { return d().roles.filter(r => r.appKey === appKey); }
  function rolePermissionsForApp(appKey) {
    const set = new Set();
    for (const role of appRoles(appKey)) for (const p of role.permissions || []) set.add(p);
    return [...set].sort();
  }
  function appTile(app) {
    return h('button', {
      type: 'button', class: 'iga-app-tile', 'aria-pressed': String(state.selectedApp === app.key), onclick: () => { state.selectedApp = app.key; renderApps(); }
    },
      h('strong', {}, app.displayName),
      h('small', {}, app.category),
      h('div', { class: 'iga-kv-inline' }, chip(app.ssoStatus === 'enforced' ? 'SSO اجباری' : 'مهاجرت SSO لازم', app.ssoStatus === 'enforced' ? 'teal' : 'amber'), chip(num(app.roleCount) + ' نقش', 'slate')));
  }
  function appChip(app) { return app ? chip(app.displayName, app.color || 'slate') : chip('—', 'slate'); }
  function personLine(identity) {
    return h('span', { class: 'iga-person' },
      h('span', { class: 'iga-avatar', 'aria-hidden': 'true' }, initials(identity.displayName)),
      h('span', { class: 'iga-person__text' }, h('strong', {}, identity.displayName), h('span', { dir: 'ltr' }, identity.username + ' · ' + identity.email)));
  }
  function orgOptions(selected) {
    return d().organizations.map(org => new Option(org.tenantName, org.tenantId, false, org.tenantId === selected));
  }
  function identityOptions(selected) {
    return d().identities.map(identity => new Option(identity.displayName + ' — ' + identity.username, identity.subject, false, identity.subject === selected));
  }
  function subjectOptions(selected) {
    return (d().subjects || d().identities).map(item => new Option(
      item.displayName + ' — ' + (item.username || item.subject) + (item.hasIgaIdentity === false ? ' (عضو سازمان)' : ''),
      item.subject, false, item.subject === selected));
  }
  function appOptions(selected) {
    return d().applications.map(app => new Option(app.displayName + (app.ssoStatus === 'enforced' ? '' : ' · مهاجرت SSO لازم'), app.key, false, app.key === selected));
  }
  function allPermissionsForApp(appKey) {
    return rolePermissionsForApp(appKey).map(p => h('option', { value: p }));
  }

  // ------------------------------------------------------------------ load and tab state

  function ensureSelections() {
    const data = d();
    if (!findIdentity(state.selectedPerson)) {
      state.selectedPerson = (findIdentity('demo') || data.identities.find(x => x.status === 'active') || data.identities[0])?.subject || (data.subjects || [])[0]?.subject || null;
    }
    if (!findApp(state.selectedApp)) state.selectedApp = findApp('access')?.key || data.applications[0]?.key || null;
    if (!findOrg(state.selectedOrg)) state.selectedOrg = findOrgByKey('entekhab-group')?.tenantId || data.organizations[0]?.tenantId || null;
    const org = findOrg(state.selectedOrg);
    const seats = allSeats(org);
    if (!seats.some(s => s.positionId === state.selectedSeat)) state.selectedSeat = (seats.find(s => /-CEO$/.test(s.code)) || seats[0])?.positionId || null;
    if (!findIdentity(state.accessSubject)) state.accessSubject = state.selectedPerson;
    if (!findOrg(state.accessTenant)) state.accessTenant = state.selectedOrg;
    if (!findApp(state.accessApp)) state.accessApp = findApp('dabir')?.key || data.applications[0]?.key || null;
  }

  async function load() {
    const loading = byId('iga-loading');
    const errorNode = byId('iga-error');
    try {
      if (!state.data && loading) { loading.hidden = false; loading.textContent = 'در حال بارگذاری فابریک هویت…'; }
      const data = await api('/overview');
      state.data = data;
      ensureSelections();
      if (errorNode) errorNode.hidden = true;
      if (loading) loading.hidden = true;
      renderAll();
    } catch (error) {
      if (loading) loading.hidden = true;
      if (errorNode) { errorNode.hidden = false; errorNode.textContent = error.message; }
    }
  }

  function setTab(tab, focusButton = false, skipHash = false) {
    if (!TABS.includes(tab)) tab = 'overview';
    state.tab = tab;
    for (const button of root.querySelectorAll('[role="tab"]')) {
      const active = button.dataset.tab === tab;
      button.setAttribute('aria-selected', String(active));
      button.tabIndex = active ? 0 : -1;
      if (active && focusButton) button.focus();
    }
    for (const panel of root.querySelectorAll('.iga-panel')) {
      const active = panel.id === 'panel-' + tab;
      panel.hidden = !active;
    }
    if (!skipHash) {
      try { history.replaceState(null, '', location.pathname + location.search + '#' + tab); } catch { /* file/test contexts */ }
    }
  }

  function renderAll() {
    ensureSelections();
    const heroCreate = byId('iga-open-create-user');
    if (heroCreate) heroCreate.hidden = !canCreateIdentity();
    renderStats();
    renderModeNote();
    renderOverview();
    renderPeople();
    renderApps();
    renderOrg();
    renderAccess();
    renderPlane();
    renderEvidence();
    setTab(state.tab, false, true);
  }

  // ------------------------------------------------------------------ overview, stats and banner

  function renderStats() {
    const s = d().stats || {};
    const item = (label, value, hint, accent) => h('div', { class: 'iga-stat' + (accent ? ' iga-stat--accent' : '') },
      h('span', { class: 'iga-stat__label' }, label), h('strong', { class: 'iga-stat__value' }, num(value)), h('span', { class: 'iga-stat__hint' }, hint));
    const total = Number(s.effectiveSeatAssignments || 0) + Number(s.effectiveDirectAssignments || 0);
    clear(byId('iga-stats')).append(
      item('برنامه‌های ثبت‌شده', s.applications, num(s.ssoEnforcedApplications) + ' متصل به SSO (' + pct(s.ssoEnforcedApplications, s.applications) + ')'),
      item('نقش‌های استاندارد', s.roles, num(s.activeRoles) + ' نقش فعال با کلید app.role'),
      item('هویت‌های SSO', s.activeIdentities, num(s.multiOrganizationIdentities) + ' هویت چندسازمانی'),
      item('سیت‌ها و انتصاب‌ها', s.seats, num(s.activeAppointments) + ' انتصاب فعال در ' + num(s.organizations) + ' سازمان'),
      item('تخصیص‌های مؤثر', total, num(s.effectiveSeatAssignments) + ' از سیت + ' + num(s.effectiveDirectAssignments) + ' مستقیم'),
      item('مهاجرت SSO باقی‌مانده', s.migrationRequiredApplications, 'برنامه‌های بدون SSO مرکزی؛ تصمیم آن‌ها منع است', Number(s.migrationRequiredApplications) > 0));
  }

  function renderModeNote() {
    const node = byId('iga-mode-note');
    if (!node) return;
    const directory = d().directory || {};
    const parts = [];
    if (directory.mode === 'keycloak-admin') parts.push('دایرکتوری SSO در حالت اتصال مدیریتی Keycloak است؛ ایجاد کاربر از Admin API انجام می‌شود و گذرواژه در فابریک هویت ذخیره نمی‌شود.');
    else if (directory.mode === 'mock') parts.push('دایرکتوری SSO در حالت شبیه‌سازی محلی است؛ کاربران تعریف‌شده فقط در همین محیط نمونه اعتبار دارند. برای Keycloak واقعی، Sso:Mode=keycloak-admin را تنظیم کنید.');
    else parts.push('دایرکتوری SSO برای این محیط پیکربندی نشده است؛ تعریف کاربر غیرفعال است و برای اتصال واقعی Sso:Mode=keycloak-admin و credential مدیریتی لازم است.');
    if (d().seedData) parts.push('دادهٔ نمونهٔ IGA (سازمان‌ها، هویت‌ها، لاگ‌های ورود و چارت نمونهٔ گروه انتخاب) فعال است؛ این داده‌ها شاهد نمونه‌اند، نه دادهٔ عملیاتی مشتری.');
    node.textContent = parts.join(' ');
    node.className = 'iga-banner ' + (directory.mode === 'keycloak-admin' ? 'iga-banner--info' : 'iga-banner--warn');
  }

  function renderOverview() {
    const panel = clear(byId('panel-overview'));
    const data = d();
    const plane = section('معماری کنترل‌پلین و دیتاپلین', 'کنترل‌پلین مرجع تعریف است؛ دیتاپلین فقط از روی وضعیت فعال، عضویت، سیت و بازهٔ اعتبار تصمیم می‌گیرد.', null,
      h('div', { class: 'iga-plane-flow' },
        h('div', { class: 'iga-plane-card iga-plane-card--control' },
          h('h4', {}, 'کنترل‌پلین', chip('Source of Truth', 'lapis')),
          h('ul', {},
            h('li', {}, 'کاتالوگ برنامه‌ها و نقش‌های استاندارد با الگوی ' + '{app-key}.{role-slug}'),
            h('li', {}, 'تعریف کاربر در SSO و عضویت در چند سازمان'),
            h('li', {}, 'چارت سازمانی، سیت و اتصال صریح نقش‌های برنامه به سیت'),
            h('li', {}, 'تخصیص مستقیم نقش با بازهٔ اعتبار و دلیل ثبت‌شده'))),
        h('div', { class: 'iga-plane-card iga-plane-card--data' },
          h('h4', {}, 'دیتاپلین', chip('Erase on read', 'amber')),
          h('ul', {},
            h('li', {}, 'محاسبهٔ زندهٔ نقش‌های مؤثر از عضویت فعال + انتصاب + اتصال نقش'),
            h('li', {}, 'الزام SSO برای همهٔ برنامه‌ها؛ برنامهٔ متصل‌نشده منع می‌شود'),
            h('li', {}, 'پاسخ تصمیم همراه نقش، منبع، سازمان و مجوزهای پوشش‌دهنده'),
            h('li', {}, 'شواهد ورود و ممیزی برای پیگیری و حسابرسی'))),
        h('p', { class: 'iga-flow-arrow' }, 'هر تغییر در کنترل‌پلین، در ارزیابی بعدی دیتاپلین دیده می‌شود؛ لغو اتصال یا پایان انتصاب در همان لحظه اثر می‌کند.')));

    const migration = data.applications.filter(a => a.ssoStatus !== 'enforced');
    const ssoSection = section('وضعیت SSO برنامه‌ها', num(data.stats.ssoEnforcedApplications) + ' از ' + num(data.stats.applications) + ' برنامه به SSO مرکزی متصل‌اند؛ تصمیم برنامه‌های باقی‌مانده منع است.', null,
      migration.length ? h('div', { class: 'iga-note iga-note--warn' }, 'برنامه‌های زیر هنوز ورود محلی دارند یا OIDC آن‌ها پیاده نشده است: ' + migration.map(a => a.displayName).join('، ') + '. تا ثبت شاهد اتصال SSO، هیچ نقش این برنامه‌ها در دیتاپلین مجاز نمی‌شود.')
        : h('div', { class: 'iga-note' }, 'همهٔ برنامه‌های ثبت‌شده به SSO مرکزی متصل‌اند.'),
      h('div', { class: 'iga-table-wrap' }, h('table', { class: 'iga-table' },
        h('thead', {}, h('tr', {}, h('th', {}, 'برنامه'), h('th', {}, 'وضعیت SSO'), h('th', {}, 'کلاینت OIDC'), h('th', {}, 'شاهد'))),
        h('tbody', {}, data.applications.map(app => h('tr', {},
          h('td', {}, h('div', { class: 'iga-kv-inline' }, appChip(app), code(app.key))),
          h('td', {}, chip(app.ssoStatus === 'enforced' ? 'SSO اجباری' : 'مهاجرت SSO لازم', app.ssoStatus === 'enforced' ? 'teal' : 'amber')),
          h('td', {}, code(app.ssoClientId || '—')),
          h('td', {}, h('div', { class: 'iga-kv-inline' }, h('span', { class: 'iga-small iga-muted' }, app.ssoEvidence), h('button', { type: 'button', class: 'iga-btn iga-btn--ghost iga-btn--small', onclick: () => { state.selectedApp = app.key; renderApps(); setTab('apps'); byId('panel-apps')?.scrollIntoView({ block: 'start' }); } }, 'بررسی')))))))));

    const multi = data.identities.filter(x => x.organizationCount > 1 || x.seatCount > 1).sort((a, b) => (b.organizationCount + b.seatCount) - (a.organizationCount + a.seatCount)).slice(0, 7);
    const multiSection = section('هویت‌های چندسازمانی و چندسیتی', 'یک هویت می‌تواند در چند سازمان عضو و در چند سیت منصوب باشد؛ نقش‌ها از همهٔ سیت‌ها با هم جمع می‌شوند.', null,
      multi.length ? h('div', { class: 'iga-list' }, multi.map(identity => h('button', { type: 'button', class: 'iga-item', onclick: () => { state.selectedPerson = identity.subject; renderPeople(); setTab('people'); } },
        h('div', { class: 'iga-item__title' }, personLine(identity), chip(num(identity.organizationCount) + ' سازمان', 'lapis')),
        h('div', { class: 'iga-item__meta' }, chip(num(identity.seatCount) + ' سیت فعال', 'teal'), chip(num(identity.effectiveGrants.length) + ' نقش مؤثر', 'slate'), h('span', { class: 'iga-muted' }, identity.organizations.map(x => x.tenantName).join(' · '))))))
        : empty('هنوز هویت چندسازمانی ثبت نشده است. در تب کاربران SSO می‌توانید یک هویت را به چند سازمان متصل کنید.'));

    const recentAudit = data.audit.slice(0, 6);
    const auditSection = section('آخرین رویدادهای ممیزی', 'هر تعریف نقش، اتصال سیت، تخصیص و لغو با عامل، زمان و شاهد ثبت می‌شود.', h('button', { type: 'button', class: 'iga-btn iga-btn--ghost iga-btn--small', onclick: () => setTab('evidence') }, 'مشاهدهٔ همهٔ شواهد'),
      recentAudit.length ? h('div', { class: 'iga-table-wrap' }, h('table', { class: 'iga-table' },
        h('thead', {}, h('tr', {}, h('th', {}, 'زمان'), h('th', {}, 'رخداد'), h('th', {}, 'خلاصه'), h('th', {}, 'عامل'))),
        h('tbody', {}, recentAudit.map(item => h('tr', {}, h('td', { class: 'iga-small' }, fmtDate(item.at)), h('td', {}, chip(item.kind, KIND_TONES[item.kind] || 'slate')), h('td', {}, item.summary), h('td', {}, code(item.actor)))))))
        : empty('رویدادی ثبت نشده است.'));

    panel.append(plane, h('div', { class: 'iga-grid iga-grid--wide' }, ssoSection, multiSection), auditSection);
  }

  // ------------------------------------------------------------------ people / SSO users

  function renderPeople() {
    const panel = clear(byId('panel-people'));
    const data = d();
    const listWrap = h('div', { id: 'iga-people-list', class: 'iga-list', 'aria-live': 'polite' });
    const countNode = h('p', { id: 'iga-people-count', class: 'iga-search-count' });
    const search = h('input', { type: 'search', placeholder: 'جست‌وجوی نام، نام کاربری یا ایمیل', 'aria-label': 'جست‌وجوی کاربران SSO', value: state.peopleSearch, oninput: event => { state.peopleSearch = event.target.value; renderPeopleList(); } });
    const listSection = h('section', { class: 'iga-section' },
      h('div', { class: 'iga-section__head' },
        h('div', { class: 'iga-section__title' }, h('h3', {}, 'کاربران SSO'), h('p', { class: 'iga-muted' }, 'هویت‌ها در SSO تعریف می‌شوند؛ اینجا عضویت سازمانی و نقش‌ها مدیریت می‌شود.')),
        canCreateIdentity() ? h('button', { type: 'button', class: 'iga-btn iga-btn--primary iga-btn--small', onclick: () => openCreateUserModal() }, 'تعریف کاربر در SSO') : chip(!accessInfo().canManageIdentities ? 'فقط‌خواندنی؛ بدون نقش مدیر هویت' : 'دایرکتوری SSO پیکربندی نشده', 'slate')),
      h('div', { class: 'iga-toolbar' }, field('جست‌وجو', search)), countNode, listWrap);
    const detail = h('section', { class: 'iga-section', id: 'iga-person-detail' });
    const wrap = h('div', { class: 'iga-master-detail' }, listSection, detail);
    panel.append(wrap);

    function renderPeopleList() {
      const query = state.peopleSearch.trim().toLowerCase();
      const list = data.identities.filter(x => !query || [x.displayName, x.username, x.email, x.subject].some(v => String(v || '').toLowerCase().includes(query)));
      countNode.textContent = num(list.length) + ' از ' + num(data.identities.length) + ' هویت' + (query ? ' با فیلتر «' + state.peopleSearch.trim() + '»' : '');
      clear(listWrap);
      if (!list.length) { listWrap.append(empty('هیج هویتی با این جست‌وجو پیدا نشد. فیلتر را پاک کنید یا کاربر تازه تعریف کنید.')); return; }
      for (const identity of list) {
        const button = h('button', { type: 'button', class: 'iga-item', 'aria-pressed': String(state.selectedPerson === identity.subject), onclick: () => { state.selectedPerson = identity.subject; renderPeople(); } },
          h('div', { class: 'iga-item__title' }, personLine(identity), chip(identity.status === 'active' ? 'فعال' : identity.status, identity.status === 'active' ? 'teal' : 'slate')),
          h('div', { class: 'iga-item__meta' }, chip(num(identity.organizationCount) + ' سازمان', 'lapis'), chip(num(identity.seatCount) + ' سیت', 'violet'), chip(num(identity.effectiveGrants.length) + ' نقش مؤثر', 'slate')));
        listWrap.append(button);
      }
    }

    function renderPersonDetail() {
      clear(detail);
      const identity = findIdentity(state.selectedPerson);
      if (!identity) { detail.append(empty('یک کاربر را از فهرست انتخاب کنید.')); return; }
      const activeGrants = identity.effectiveGrants || [];
      const orgViews = identity.organizations || [];
      detail.append(
        h('div', { class: 'iga-section__head' },
          h('div', { class: 'iga-section__title' }, h('h3', {}, identity.displayName), h('p', { class: 'iga-muted' }, code(identity.username), ' · ', h('bdi', { dir: 'ltr' }, identity.email))),
          h('div', { class: 'iga-section__actions' },
            chip(identity.status === 'active' ? 'هویت فعال' : identity.status, identity.status === 'active' ? 'teal' : 'slate'),
            identity.mfa ? chip('MFA ثبت‌شده', 'teal') : chip('MFA ثبت نشده', 'amber'),
            h('button', { type: 'button', class: 'iga-btn iga-btn--secondary iga-btn--small', onclick: () => { state.accessSubject = identity.subject; state.accessTenant = identity.organizations?.[0]?.tenantId || state.accessTenant; renderAccess(); setTab('access'); } }, 'تخصیص نقش مستقیم'))),
        detailGrid([
          ['شناسهٔ هویت (sub)', code(identity.subject)],
          ['نام کاربری', code(identity.username)],
          ['ایمیل', h('bdi', { dir: 'ltr' }, identity.email)],
          ['دایرکتوری', identity.directory === 'keycloak-admin' ? 'Keycloak Admin API' : identity.directory === 'keycloak-simulated' ? 'شبیه‌سازی Keycloak (نمونه)' : identity.directory],
          ['تعداد سازمان', num(identity.organizationCount) + ' سازمان (' + orgViews.map(x => x.tenantName).join('، ') + ')'],
          ['تعداد سیت فعال', num(identity.seatCount) + ' سیت'],
          ['شفافیت منبع', identity.source],
          ['زمان تعریف', fmtDate(identity.createdAt)]
        ]));

      const orgBox = h('div', { class: 'iga-list', style: null });
      if (!orgViews.length) orgBox.append(empty('این هویت هنوز عضو هیچ سازمانی نیست؛ از تخصیص نقش یا انتصاب سیت، عضویت فعال می‌شود.'));
      for (const org of orgViews) {
        orgBox.append(h('div', { class: 'iga-role-card' },
          h('div', { class: 'iga-role-card__head' },
            h('div', {}, h('h4', {}, org.tenantName), h('div', { class: 'iga-item__meta' }, chip(org.membershipActive ? 'عضویت فعال' : 'عضویت غیرفعال', org.membershipActive ? 'teal' : 'amber'), chip(num(org.effectiveRoleCount) + ' نقش مؤثر', 'lapis'))),
            (org.seatNames || []).length ? h('div', { class: 'iga-tag-list' }, org.seatNames.map(name => chip('سیت: ' + name, 'violet'))) : chip('بدون سیت فعال', 'slate')),
          h('p', { class: 'iga-small iga-muted' }, 'دسترسی‌های این سازمان از عضویت فعال و سیت‌های همین سازمان محاسبه می‌شوند؛ بالابودن در چارت به‌تنهایی دسترسی زیرمجموعه‌ها را نمی‌دهد.')));
      }
      detail.append(h('h4', { style: null }, 'سازمان‌ها و سیت‌ها'), orgBox);

      const grantsSection = h('div', {},
        h('h4', {}, 'نقش‌های مؤثر (سیت + تخصیص مستقیم)'),
        h('p', { class: 'iga-small iga-muted' }, 'این فهرست از ارزیابی زندهٔ عضویت فعال، انتصاب‌های معتبر، اتصال نقش به سیت و تخصیص‌های مستقیم به‌دست آمده است.'));
      if (!activeGrants.length) grantsSection.append(empty('برای این هویت هنوز نقش مؤثری محاسبه نشده است.'));
      else grantsSection.append(h('div', { class: 'iga-table-wrap' }, h('table', { class: 'iga-table' },
        h('thead', {}, h('tr', {}, h('th', {}, 'برنامه'), h('th', {}, 'نقش'), h('th', {}, 'سازمان'), h('th', {}, 'منبع'), h('th', {}, 'SSO'), h('th', {}, 'مجوزها'))),
        h('tbody', {}, activeGrants.map(grant => h('tr', {},
          h('td', {}, h('div', { class: 'iga-kv-inline' }, appChip(findApp(grant.appKey)), code(grant.appKey))),
          h('td', {}, h('strong', {}, grant.roleName), h('div', {}, code(grant.roleKey))),
          h('td', {}, grant.tenantName),
          h('td', {}, chip(SOURCE[grant.source] || grant.source, grant.source === 'seat' ? 'violet' : 'lapis'), h('div', { class: 'iga-small iga-muted' }, sourceLabel(grant))),
          h('td', {}, chip(grant.allowedBySso ? 'مجاز' : 'نیازمند SSO', grant.allowedBySso ? 'teal' : 'amber')),
          h('td', {}, permissionsSummary(grant.permissions))))))) );
      detail.append(h('hr', { class: 'iga-divider' }), grantsSection);

      const directActive = (identity.directAssignments || []).filter(x => x.status === 'active');
      detail.append(h('hr', { class: 'iga-divider' }),
        h('h4', {}, 'تخصیص‌های مستقیم'),
        directActive.length ? h('div', { class: 'iga-list' }, directActive.map(item => h('div', { class: 'iga-binding-row' },
          h('div', { class: 'iga-binding-row__main' }, h('strong', {}, (findRole(item.roleKey)?.displayName || item.roleKey) + ' · ' + item.roleKey), h('small', {}, tenantName(item.tenantId) + ' · از ' + fmtDate(item.validFrom) + (item.validTo ? ' تا ' + fmtDate(item.validTo) : ' · بدون پایان') + ' · ' + item.reason)),
          chip('مستقیم', 'lapis'))))
          : empty('تخصیص مستقیم فعالی برای این هویت وجود ندارد.'));
    }

    renderPeopleList();
    renderPersonDetail();
  }

  function permissionsSummary(permissions) {
    const list = permissions || [];
    if (!list.length) return h('span', { class: 'iga-muted iga-small' }, 'بدون مجوز ثابت');
    const visible = list.slice(0, 3);
    return h('div', { class: 'iga-tag-list', style: null },
      ...visible.map(p => code(p, 'iga-chip iga-chip--slate')),
      list.length > visible.length ? chip('+' + num(list.length - visible.length) + ' مجوز', 'slate') : null);
  }

  // ------------------------------------------------------------------ apps and roles

  function renderApps() {
    const panel = clear(byId('panel-apps'));
    const data = d();
    const app = findApp(state.selectedApp) || data.applications[0] || null;
    const catalog = section('کاتالوگ برنامه‌های فن‌آسا', 'هر برنامه از پیش نقش‌های خود را دارد. کلید نقش با الگوی استاندارد app.role ساخته می‌شود و در محیط پویا قابل مدیریت است.', null,
      app ? null : empty('برنامه‌ای ثبت نشده است.'),
      h('div', { class: 'iga-app-grid' }, data.applications.map(appTile)));
    panel.append(catalog);
    if (!app) return;

    const roles = appRoles(app.key);
    const roleList = h('div', { class: 'iga-role-list' });
    if (!roles.length) roleList.append(empty('برای این برنامه هنوز نقشی تعریف نشده است.'));
    for (const role of roles) {
      const details = h('details', {}, h('summary', {}, 'نمایش ' + num((role.permissions || []).length) + ' مجوز'), h('div', { class: 'iga-tag-list' }, (role.permissions || []).length ? role.permissions.map(p => code(p, 'iga-chip iga-chip--slate')) : h('span', { class: 'iga-muted iga-small' }, 'مجوز ثابتی ثبت نشده است.')));
      roleList.append(h('article', { class: 'iga-role-card' },
        h('div', { class: 'iga-role-card__head' },
          h('div', {}, h('h4', {}, role.displayName), code(role.roleKey, 'iga-role-card__key')),
          h('div', { class: 'iga-kv-inline' }, chip(ROLE_STATUS[role.status] || role.status, role.status === 'active' ? 'teal' : role.status === 'draft' ? 'amber' : 'slate'), chip('نسخهٔ ' + num(role.version), 'slate'))),
        h('p', {}, role.description),
        h('div', { class: 'iga-item__meta' }, 'کلید نقش در محصول مبدأ: ', code(role.sourceRoleKey || '—'), ' · دامنه: ', role.scope === 'organization' ? 'سازمان' : role.scope === 'workspace' ? 'فضای کاری' : role.scope === 'self' ? 'فضای شخصی' : role.scope),
        details,
        h('div', { class: 'iga-role-card__foot' },
          h('small', { class: 'iga-muted' }, 'شاهد: ' + role.evidence),
          accessInfo().canManageRoles ? h('button', { type: 'button', class: 'iga-btn iga-btn--secondary iga-btn--small', onclick: () => openRoleModal(app, role) }, 'ویرایش نقش') : null)));
    }

    const ssoTone = app.ssoStatus === 'enforced' ? 'teal' : 'amber';
    const canSso = accessInfo().canManageIdentities || accessInfo().canManageApps;
    const detail = section(app.displayName, app.category, canSso ? h('button', { type: 'button', class: 'iga-btn iga-btn--secondary iga-btn--small', onclick: () => openSsoModal(app) }, app.ssoStatus === 'enforced' ? 'به‌روزرسانی شاهد SSO' : 'ثبت شاهد اتصال SSO') : null,
      detailGrid([
        ['کلید برنامه', code(app.key)],
        ['وضعیت SSO', chip(app.ssoStatus === 'enforced' ? 'SSO اجباری' : 'مهاجرت SSO لازم', ssoTone)],
        ['کلاینت OIDC', code(app.ssoClientId || '—')],
        ['نشانی رسمی', app.canonicalUrl ? h('a', { href: app.canonicalUrl, target: '_blank', rel: 'noreferrer', dir: 'ltr' }, app.canonicalUrl) : '—'],
        ['مرکز قابلیت', code(app.center)],
        ['منبع شاهد', app.source === 'migration-evidence' ? 'شاهد شکاف SSO در کد محصول' : app.source === 'sso-evidence' ? 'شاهد ثبت‌شده در IGA' : 'شاهد کد/سند محصول']
      ]),
      app.ssoStatus === 'enforced'
        ? h('div', { class: 'iga-note' }, 'این برنامه در دیتاپلین فقط با SSO مرکزی مجاز است. شاهد اتصال: ' + app.ssoEvidence)
        : h('div', { class: 'iga-note iga-note--warn' }, 'این برنامه هنوز SSO اجباری ندارد؛ ' + app.ssoEvidence + ' تا زمان ثبت شاهد اتصال، تصمیم‌های دیتاپلین برای آن منع است.'),
      h('h4', { style: null }, 'استاندارد نام‌گذاری نقش‌ها'),
      h('p', { class: 'iga-small' }, 'کلید نقش همیشه ', code('{app-key}.{role-slug}'), ' است؛ بخش برنامه ثابت و بخش نقش با حروف کوچک انگلیسی، رقم و خط تیره. مثال: ', code(app.key + '.workspace-viewer'), '.'),
      h('div', { class: 'iga-role-card__head', style: null }, h('h3', {}, 'نقش‌های این برنامه'), accessInfo().canManageRoles ? h('button', { type: 'button', class: 'iga-btn iga-btn--primary iga-btn--small', onclick: () => openRoleModal(app, null) }, 'افزودن نقش') : chip('فقط‌خواندنی', 'slate')),
      roleList);

    panel.append(h('div', { class: 'iga-grid iga-grid--wide' }, detail,
      section('خلاصهٔ کاتالوگ', 'خواندن سریع برای انتخاب برنامه', null,
        detailGrid([
          ['تعداد نقش‌ها', num(app.roleCount)],
          ['نقش‌های فعال', num(app.activeRoleCount)],
          ['اتصال‌های فعال به سیت‌ها', num(app.seatBindingCount)],
          ['کل برنامه‌های SSO اجباری', num(data.stats.ssoEnforcedApplications) + ' از ' + num(data.stats.applications)]
        ]),
        h('p', { class: 'iga-small iga-muted' }, 'با انتخاب برنامه در تب «تخصیص دسترسی»، فقط نقش‌های همین برنامه برای کاربر نمایش داده می‌شود.'))));
  }

  // ------------------------------------------------------------------ organization chart and seats

  function renderOrg() {
    const panel = clear(byId('panel-org'));
    const data = d();
    const org = findOrg(state.selectedOrg) || data.organizations[0] || null;
    if (!org) { panel.append(empty('سازمان فعالی برای نمایش چارت وجود ندارد. ابتدا سازمان و چارت آن را ایجاد کنید.')); return; }
    state.selectedOrg = org.tenantId;
    const seats = allSeats(org);
    if (!seats.some(s => s.positionId === state.selectedSeat)) state.selectedSeat = seats[0]?.positionId || null;
    const selectedSeat = seats.find(s => s.positionId === state.selectedSeat) || null;

    const orgTabs = h('div', { class: 'iga-org-tabs', role: 'group', 'aria-label': 'انتخاب سازمان' }, data.organizations.map(item => h('button', {
      type: 'button', class: 'iga-org-tab', 'aria-pressed': String(item.tenantId === org.tenantId), onclick: () => { state.selectedOrg = item.tenantId; state.selectedSeat = null; renderOrg(); }
    }, item.tenantName + ' (' + num(item.seatCount) + ' سیت)')));
    const chartSection = h('div', {},
      orgTabs,
      h('div', { class: 'iga-note iga-note--warn' }, org.chartSource),
      h('div', { class: 'iga-tree', id: 'iga-org-tree' }, org.units.length ? org.units.map(renderUnitNode) : empty('برای این سازمان هنوز واحد و سیتی ثبت نشده است.')));

    function renderUnitNode(unit) {
      const seatButtons = (unit.seats || []).map(renderSeatButton);
      return h('div', { class: 'iga-node' },
        h('div', { class: 'iga-node__head' },
          h('span', { class: 'iga-node__name' }, unit.name),
          code(unit.code),
          chip(unit.kind === 'division' ? 'بخش' : unit.kind === 'department' ? 'واحد' : unit.kind === 'team' ? 'تیم' : unit.kind, 'slate'),
          chip(num((unit.seats || []).length) + ' سیت', 'slate')),
        seatButtons.length ? h('div', { class: 'iga-seat-grid' }, seatButtons) : null,
        unit.children?.length ? h('div', { class: 'iga-node__children' }, unit.children.map(renderUnitNode)) : null);
    }

    function renderSeatButton(seat) {
      const activeOccupants = (seat.occupants || []).filter(o => o.active);
      const roles = (seat.bindings || []).filter(b => b.status === 'active');
      return h('button', {
        type: 'button', class: 'iga-seat', 'aria-pressed': String(state.selectedSeat === seat.positionId), onclick: () => { state.selectedSeat = seat.positionId; renderOrg(); byId('iga-seat-detail')?.scrollIntoView({ block: 'nearest' }); }
      },
        h('span', { class: 'iga-seat__title' }, h('span', {}, seat.name), chip(num(activeOccupants.length) + '/' + num(seat.capacity), activeOccupants.length >= seat.capacity ? 'amber' : 'teal')),
        h('span', { class: 'iga-seat__meta' }, code(seat.code), ' · ', activeOccupants.length ? activeOccupants.map(o => o.displayName).join('، ') : 'بدون متصدی'),
        h('span', { class: 'iga-seat-bindings' }, roles.slice(0, 3).map(b => chip(b.roleKey, findApp(b.appKey)?.color || 'slate')), roles.length > 3 ? chip('+' + num(roles.length - 3), 'slate') : null));
    }

    const top = section('چارت سازمانی، سیت‌ها و نقش‌های خودکار', 'سیت، جایگاه سازمانی در یک واحد است. هر فردی که در یک سیت منصوب شود، نقش‌های متصل به آن سیت را به‌صورت خودکار و تا زمان پایان انتصاب دریافت می‌کند.', canAssign(org.tenantId) ? h('button', { type: 'button', class: 'iga-btn iga-btn--primary iga-btn--small', onclick: () => openCreateSeatModal(org) }, 'افزودن سیت') : chip('فقط‌خواندنی برای این سازمان', 'slate'),
      h('div', { class: 'iga-grid iga-grid--wide' }, h('div', {}, chartSection), h('div', { id: 'iga-seat-detail' }, renderSeatDetail(org, selectedSeat))));
    panel.append(top);
  }

  function renderSeatDetail(org, seat) {
    if (!seat) return empty('یک سیت را از چارت انتخاب کنید تا نقش‌های متصل و متصدیان آن را ببینید.');
    const activeBindings = (seat.bindings || []).filter(b => b.status === 'active');
    const otherBindings = (seat.bindings || []).filter(b => b.status !== 'active');
    const occupants = seat.occupants || [];
    return h('div', {},
      h('div', { class: 'iga-section__head' },
        h('div', { class: 'iga-section__title' }, h('h3', {}, seat.name), h('p', { class: 'iga-muted' }, seat.unitName, ' · ', code(seat.code))),
        h('div', { class: 'iga-section__actions' }, chip('ظرفیت ' + num(seat.capacity), 'slate'), chip(seat.active ? 'سیت فعال' : 'بایگانی‌شده', seat.active ? 'teal' : 'slate'))),
      h('div', { class: 'iga-kv-inline', style: null },
        canAssign(org.tenantId) ? [
          h('button', { type: 'button', class: 'iga-btn iga-btn--primary iga-btn--small', onclick: () => openAssignSeatModal(org, seat) }, 'انتصاب فرد به این سیت'),
          h('button', { type: 'button', class: 'iga-btn iga-btn--secondary iga-btn--small', onclick: () => openBindModal(org, seat) }, 'افزودن نقش به سیت')
        ] : chip('نقش شما در این سازمان فقط اجازهٔ مشاهده دارد', 'slate')),
      h('h4', { style: null }, 'نقش‌های برنامه که از این سیت مشتق می‌شوند (' + num(activeBindings.length) + ')'),
      activeBindings.length ? activeBindings.map(binding => h('div', { class: 'iga-binding-row' },
        h('div', { class: 'iga-binding-row__main' },
          h('strong', {}, (binding.roleName || binding.roleKey) + ' · ' + binding.appName),
          h('small', {}, code(binding.roleKey), ' · دامنه ', binding.scope === 'unit' ? 'واحد' : 'سازمان', ' · ', binding.reason)),
        canAssign(org.tenantId) ? h('button', { type: 'button', class: 'iga-btn iga-btn--danger iga-btn--small', onclick: () => openRevokeBindingModal(org, binding) }, 'برداشتن اتصال') : null))
        : empty('هیچ نقشی به این سیت متصل نیست؛ با «افزودن نقش به سیت» نقش برنامه را به آن متصل کنید.'),
      otherBindings.length ? h('details', { style: null }, h('summary', {}, num(otherBindings.length) + ' اتصال لغوشده (تاریخچه)'), otherBindings.map(binding => h('div', { class: 'iga-binding-row' }, h('div', { class: 'iga-binding-row__main' }, h('strong', {}, binding.roleName + ' · ' + binding.roleKey), h('small', {}, 'لغو: ' + fmtDate(binding.validTo || binding.createdAt) + ' · ' + binding.reason))))) : null,
      h('h4', { style: null }, 'متصدیان سیت (' + num(occupants.length) + ')'),
      occupants.length ? occupants.map(occupant => h('div', { class: 'iga-binding-row' },
        h('div', { class: 'iga-binding-row__main' },
          h('strong', {}, occupant.displayName + ' · ' + occupant.subject),
          h('small', {}, 'از ' + fmtDate(occupant.from) + (occupant.to ? ' تا ' + fmtDate(occupant.to) : ' · بدون پایان') + (occupant.active ? ' · انتصاب فعال' : ' · پایان‌یافته'))),
        h('div', { class: 'iga-kv-inline' }, chip(occupant.active ? 'فعال' : 'پایان‌یافته', occupant.active ? 'teal' : 'slate'),
          occupant.active && canAssign(org.tenantId) ? h('button', { type: 'button', class: 'iga-btn iga-btn--danger iga-btn--small', onclick: () => openEndSeatModal(org, seat, occupant) }, 'پایان انتصاب') : null)))
        : empty('این سیت هنوز متصدی فعالی ندارد.'));
  }

  // ------------------------------------------------------------------ access assignment

  function pruneAccessChecked() {
    const app = findApp(state.accessApp) || d().applications[0];
    if (!app) { state.accessChecked = new Set(); return; }
    const roleKeys = new Set(appRoles(app.key).map(r => r.roleKey));
    for (const key of [...state.accessChecked]) if (!roleKeys.has(key)) state.accessChecked.delete(key);
  }

  function renderAccess() {
    const panel = clear(byId('panel-access'));
    const data = d();
    const org = findOrg(state.accessTenant) || data.organizations[0] || null;
    const subject = findIdentity(state.accessSubject) || data.identities[0] || null;
    const app = findApp(state.accessApp) || findApp('dabir') || data.applications[0] || null;
    if (!org || !subject || !app) { panel.append(empty('برای تخصیص دسترسی، حداقل یک سازمان، یک کاربر و یک برنامه لازم است.')); return; }
    state.accessTenant = org.tenantId; state.accessSubject = subject.subject; state.accessApp = app.key;
    const orgMember = orgForSubject(subject, org.tenantId);
    const canEdit = canAssign(org.tenantId);
    const appRolesList = appRoles(app.key);
    const directActive = (subject.directAssignments || []).filter(x => x.tenantId === org.tenantId && x.appKey === app.key && x.status === 'active');
    const assignedKeys = new Set(directActive.map(x => x.roleKey));
    const beforeSelected = new Set([...state.accessChecked].filter(key => !assignedKeys.has(key)));

    const controls = section('تخصیص نقش برنامه به کاربر (RBAC)', 'کاربر، سازمان و برنامه را انتخاب کنید؛ نقش‌های همان برنامه نمایش داده می‌شوند. انتساب مستقیم جدا از نقش‌های سیت است و با پایان انتصاب از بین نمی‌رود.', null,
      h('div', { class: 'iga-toolbar' },
        field('سازمان', h('select', { 'aria-label': 'انتخاب سازمان برای تخصیص', onchange: event => { state.accessTenant = event.target.value; state.accessChecked = new Set(); renderAccess(); } }, orgOptions(org.tenantId))),
        field('کاربر', h('select', { 'aria-label': 'انتخاب کاربر برای تخصیص', onchange: event => { state.accessSubject = event.target.value; state.accessChecked = new Set(); renderAccess(); } }, identityOptions(subject.subject))),
        field('برنامه', h('select', { 'aria-label': 'انتخاب برنامه برای تخصیص', onchange: event => { state.accessApp = event.target.value; state.accessChecked = new Set(); renderAccess(); } }, appOptions(app.key)))),
      h('div', { class: 'iga-kv-inline', style: null }, personLine(subject), appChip(app), chip(org.tenantName, 'lapis'), orgMember?.membershipActive ? chip('عضویت فعال', 'teal') : chip('عضویت در این سازمان فعال نیست؛ هنگام تخصیص فعال می‌شود', 'amber')));

    const existingSection = h('div', {},
      h('h4', {}, 'تخصیص‌های مستقیم فعال این کاربر در این برنامه (' + num(directActive.length) + ')'),
      directActive.length ? directActive.map(item => h('div', { class: 'iga-binding-row' },
        h('div', { class: 'iga-binding-row__main' }, h('strong', {}, (findRole(item.roleKey)?.displayName || item.roleKey) + ' · ' + item.roleKey), h('small', {}, 'از ' + fmtDate(item.validFrom) + (item.validTo ? ' تا ' + fmtDate(item.validTo) : ' · بدون پایان') + ' · ' + item.reason)),
        canEdit ? h('button', { type: 'button', class: 'iga-btn iga-btn--danger iga-btn--small', onclick: () => openRevokeDirectModal(item) }, 'لغو تخصیص') : null))
        : empty('برای این برنامه تخصیص مستقیم فعالی وجود ندارد.'));

    const roleChecks = h('div', { class: 'iga-checklist', id: 'iga-access-roles' });
    if (!appRolesList.length) roleChecks.append(empty('این برنامه نقشی ندارد. ابتدا در تب «برنامه‌ها و نقش‌ها» نقش تعریف کنید.'));
    for (const role of appRolesList) {
      const assigned = assignedKeys.has(role.roleKey);
      const inactive = role.status !== 'active';
      const checkbox = h('input', { type: 'checkbox', value: role.roleKey, checked: beforeSelected.has(role.roleKey), disabled: !canEdit || assigned || inactive, onchange: event => { if (event.target.checked) state.accessChecked.add(role.roleKey); else state.accessChecked.delete(role.roleKey); updateAccessSubmit(); } });
      roleChecks.append(h('label', { class: 'iga-check', title: inactive ? 'نقش فعال نیست' : assigned ? 'از قبل به‌صورت مستقیم تخصیص یافته است' : '' },
        checkbox,
        h('span', {}, h('strong', {}, role.displayName), h('br'), code(role.roleKey), h('br'), h('small', { class: 'iga-muted' }, num((role.permissions || []).length) + ' مجوز' + (inactive ? ' · ' + (ROLE_STATUS[role.status] || role.status) : '') + (assigned ? ' · تخصیص مستقیم فعال' : '')))));
    }

    const reasonInput = h('input', { name: 'reason', type: 'text', placeholder: 'مثلاً: نیاز عملیاتی تأییدشده توسط مدیر واحد', maxlength: 1000, required: true });
    const validToInput = h('input', { name: 'validTo', type: 'datetime-local', 'aria-label': 'پایان اختیاری اعتبار تخصیص' });
    const formError = errorBox();
    const submit = h('button', { type: 'submit', class: 'iga-btn iga-btn--primary' }, 'ثبت تخصیص مستقیم');
    const countNode = h('span', { class: 'iga-chip iga-chip--lapis', id: 'iga-access-count' }, num(0) + ' نقش انتخاب شده');
    const assignForm = h('form', { id: 'iga-access-form', class: 'iga-access-form' },
      h('h4', {}, 'انتخاب نقش‌های برنامهٔ ' + app.displayName),
      h('p', { class: 'iga-small iga-muted' }, 'فقط نقش‌های فعالی که از قبل تخصیص مستقیم ندارند قابل انتخاب‌اند. نقش‌های ناشی از سیت جداگانه و خودکار محاسبه می‌شوند.'),
      roleChecks,
      h('div', { class: 'iga-form-row' }, field('دلیل تخصیص', reasonInput), field('اعتبار تا (اختیاری)', validToInput, 'خالی یعنی بدون تاریخ پایان؛ ارزیابی همیشه از ساعت سرور استفاده می‌کند.')),
      formError,
      h('div', { class: 'iga-kv-inline' }, countNode, submit));

    function updateAccessSubmit() {
      const selected = [...roleChecks.querySelectorAll('input[type="checkbox"]:checked')].map(x => x.value);
      countNode.textContent = num(selected.length) + ' نقش انتخاب شده';
      submit.disabled = !canEdit || selected.length === 0;
    }
    updateAccessSubmit();

    assignForm.addEventListener('submit', async event => {
      event.preventDefault();
      formError.hidden = true;
      const roleKeys = [...roleChecks.querySelectorAll('input[type="checkbox"]:checked')].map(x => x.value);
      const reason = reasonInput.value.trim();
      if (!roleKeys.length) { showFormError(assignForm, new Error('حداقل یک نقش را انتخاب کنید.')); return; }
      if (!reason) { showFormError(assignForm, new Error('دلیل تخصیص را وارد کنید.')); reasonInput.focus(); return; }
      const validTo = validToInput.value ? isoFromLocal(validToInput.value) : null;
      if (validToInput.value && !validTo) { showFormError(assignForm, new Error('زمان پایان اعتبار معتبر نیست.')); return; }
      if (validTo && new Date(validTo) <= new Date()) { showFormError(assignForm, new Error('زمان پایان اعتبار باید در آینده باشد.')); return; }
      setBusy(submit, true, 'در حال ثبت تخصیص…');
      try {
        await post('/assignments/direct', { tenantId: org.tenantId, subject: subject.subject, appKey: app.key, roleKeys, validFrom: null, validTo, reason });
        state.accessChecked = new Set();
        toast('تخصیص مستقیم ثبت شد؛ ارزیابی مؤثر این کاربر به‌روزرسانی شد.');
        await load();
        renderAccess();
      } catch (error) { showFormError(assignForm, error); setBusy(submit, false); updateAccessSubmit(); }
    });

    const assignmentSection = section('ثبت تخصیص مستقیم', 'نقش‌های انتخاب‌شده به‌صورت مستقیم به همین کاربر در سازمان انتخاب‌شده داده می‌شوند؛ سیت لازم نیست.', null, existingSection,
      canEdit ? assignForm : h('div', { class: 'iga-note' }, 'نقش مؤثر شما در این سازمان اجازهٔ تخصیص مستقیم ندارد؛ فقط مشاهدهٔ دسترسی‌ها فعال است.'));

    const grants = (subject.effectiveGrants || []).filter(g => g.tenantId === org.tenantId);
    const effectiveSection = section('دسترسی مؤثر این کاربر در سازمان ' + org.tenantName, 'این جدول همهٔ نقش‌های مؤثر کاربر در این سازمان را نشان می‌دهد؛ ستون SSO می‌گوید کدام برنامه در دیتاپلین مجاز است.', null,
      grants.length ? h('div', { class: 'iga-table-wrap' }, h('table', { class: 'iga-table' },
        h('thead', {}, h('tr', {}, h('th', {}, 'برنامه'), h('th', {}, 'نقش'), h('th', {}, 'منبع'), h('th', {}, 'SSO'), h('th', {}, 'مجوزها'))),
        h('tbody', {}, grants.map(grant => h('tr', {},
          h('td', {}, appChip(findApp(grant.appKey))),
          h('td', {}, h('strong', {}, grant.roleName), h('div', {}, code(grant.roleKey))),
          h('td', {}, chip(SOURCE[grant.source] || grant.source, grant.source === 'seat' ? 'violet' : 'lapis'), h('div', { class: 'iga-small iga-muted' }, sourceLabel(grant))),
          h('td', {}, chip(grant.allowedBySso ? 'مجاز' : 'نیازمند SSO', grant.allowedBySso ? 'teal' : 'amber')),
          h('td', {}, permissionsSummary(grant.permissions)))))))
        : empty('برای این کاربر در این سازمان هنوز نقش مؤثری وجود ندارد.'));

    panel.append(controls, h('div', { class: 'iga-grid iga-grid--wide' }, assignmentSection, effectiveSection));
  }

  // ------------------------------------------------------------------ control / data plane

  function renderPlane() {
    const panel = clear(byId('panel-plane'));
    const data = d();
    const migration = data.applications.filter(a => a.ssoStatus !== 'enforced');
    const controlSection = section('کنترل‌پلین', 'مرجع تعریف و تغییر دسترسی؛ هر تغییر با ممیزی ثبت می‌شود.', appChip(findApp('access') || data.applications[0]),
      detailGrid([
        ['حالت دایرکتوری SSO', (data.directory?.mode === 'keycloak-admin' ? 'Keycloak Admin API' : 'شبیه‌سازی محلی (نمونه)')],
        ['Realm / Authority', h('span', {}, code(data.directory?.realm || '—'), ' · ', data.directory?.authority || '—')],
        ['الگوی نام نقش', code(data.roleNamingPattern)],
        ['برنامه‌های SSO اجباری', num(data.stats.ssoEnforcedApplications) + ' از ' + num(data.stats.applications)],
        ['اتصال‌های فعال سیت', num(data.stats.seatBindings)],
        ['تخصیص مستقیم فعال', num(data.stats.directAssignments)],
        ['دادهٔ نمونه', data.seedData ? 'فعال (شواهد نمونه)' : 'خاموش']
      ]),
      h('div', { class: 'iga-note' }, 'ارزیابی دیتاپلین فقط‌خواندنی است و وضعیت را تغییر نمی‌دهد. تصمیم Permit به‌تنهایی اجرای عملیات در محصول مقصد نیست؛ هر محصول باید مجوز را در API خود اعمال کند.'),
      migration.length ? h('div', { class: 'iga-note iga-note--warn' }, 'برنامه‌های نیازمند مهاجرت SSO: ' + migration.map(a => a.displayName + ' (' + a.key + ')').join('، ') + '. تا ثبت شاهد اتصال، تصمیم آن‌ها منع است.') : null);

    const subjectSelect = h('select', { id: 'iga-plane-subject', name: 'subject' }, subjectOptions(state.selectedPerson || state.accessSubject));
    const freeSubject = h('input', { id: 'iga-plane-subject-free', name: 'subjectFree', dir: 'ltr', autocomplete: 'off', placeholder: 'شناسهٔ subject کاربر (مثلاً شناسهٔ Keycloak)' });
    const subjectHint = (d().subjects || []).length
      ? 'اگر هویت در فهرست نیست، شناسهٔ subject را مستقیم وارد کنید تا عضویت و نقش‌های مؤثر بررسی شود.'
      : 'هیچ هویت یا عضو ثبت‌شده‌ای نیست؛ شناسهٔ subject را مستقیم وارد کنید و درخواست را ارسال کنید.';
    const appSelect = h('select', { id: 'iga-plane-app', name: 'appKey', required: true }, appOptions(state.selectedApp || 'dabir'));
    const tenantSelect = h('select', { id: 'iga-plane-tenant', name: 'tenantId' }, h('option', { value: '' }, 'همهٔ سازمان‌های مجاز'), orgOptions(state.selectedOrg));
    const permissionInput = h('input', { id: 'iga-plane-permission', name: 'permission', type: 'text', placeholder: 'خالی یعنی هر مجوزی از برنامه کافی است', list: 'iga-plane-permissions', autocomplete: 'off' });
    const datalist = h('datalist', { id: 'iga-plane-permissions' }, allPermissionsForApp(appSelect.value));
    appSelect.addEventListener('change', () => { clear(datalist); datalist.append(...allPermissionsForApp(appSelect.value)); permissionInput.value = ''; });
    const errorNode = errorBox();
    const submit = h('button', { type: 'submit', class: 'iga-btn iga-btn--primary' }, 'ارزیابی دسترسی');
    const resultBox = h('div', { id: 'iga-plane-result', 'aria-live': 'polite' });
    const decisionForm = h('form', { id: 'iga-decision-form', class: 'iga-decision-form' },
      field('هویت (subject)', subjectSelect),
      field('شناسهٔ هویت دلخواه', freeSubject, subjectHint),
      h('div', { class: 'iga-form-row' }, field('برنامه', appSelect), field('سازمان', tenantSelect)),
      field('مجوز مشخص (اختیاری)', permissionInput, 'اگر خالی بماند، داشتن حداقل یک نقش فعال از برنامه کافی است.'),
      datalist, errorNode,
      h('div', { class: 'iga-kv-inline', style: null }, submit, chip('شبیه‌سازی PDP · فقط‌خواندنی', 'slate')));
    decisionForm.addEventListener('submit', async event => {
      event.preventDefault();
      errorNode.hidden = true;
      setBusy(submit, true, 'در حال ارزیابی…');
      try {
        const subject = freeSubject.value.trim() || subjectSelect.value;
        if (!subject) throw new Error('هویت را انتخاب کنید یا شناسهٔ subject را وارد کنید.');
        const request = { subject, appKey: appSelect.value, tenantId: tenantSelect.value || null, permission: permissionInput.value.trim() || null };
        const result = await post('/decisions', request);
        state.lastDecision = { request, result };
        renderDecisionResult(resultBox, state.lastDecision);
      } catch (error) { showFormError(decisionForm, error); }
      finally { setBusy(submit, false); }
    });
    if (state.lastDecision) renderDecisionResult(resultBox, state.lastDecision);
    else resultBox.append(h('div', { class: 'iga-empty' }, 'درخواست را ارسال کنید تا تصمیم Permit/Deny همراه علت، نقش‌ها و مجوزهای مؤثر را ببینید.'));

    const dataSection = section('دیتاپلین · ارزیابی تصمیم', 'آیا این هویت با عضویت فعال، سیت‌های سازمانی و تخصیص‌های مستقیم می‌تواند این برنامه را در سازمان انتخاب‌شده استفاده کند؟', null,
      decisionForm, resultBox);

    const logs = data.loginEvents || [];
    const logSection = section('شواهد ورود و تصمیم دیتاپلین', 'این ردیف‌ها دادهٔ ماک برای نشان‌دادن شواهد تعریف نقش و الزام SSO هستند؛ ورود موفق فقط برای برنامه‌های دارای SSO اجباری ثبت شده است.', chip('دادهٔ ماک', 'amber'),
      logs.length ? h('div', { class: 'iga-table-wrap' }, h('table', { class: 'iga-table' },
        h('thead', {}, h('tr', {}, h('th', {}, 'زمان'), h('th', {}, 'هویت'), h('th', {}, 'برنامه'), h('th', {}, 'سازمان'), h('th', {}, 'نتیجه'), h('th', {}, 'روش'), h('th', {}, 'علت / شاهد'))),
        h('tbody', {}, logs.map(item => h('tr', {},
          h('td', { class: 'iga-small' }, fmtDate(item.at)),
          h('td', {}, h('strong', {}, item.displayName), h('div', {}, code(item.subject))),
          h('td', {}, appChip(findApp(item.appKey) || { displayName: item.appName, color: 'slate' })),
          h('td', {}, item.tenantName),
          h('td', {}, chip(item.result === 'permit' ? 'Permit' : 'Deny', item.result === 'permit' ? 'teal' : 'amber')),
          h('td', { class: 'iga-small' }, item.method),
          h('td', {}, h('div', { class: 'iga-small' }, item.reason), h('div', { class: 'iga-kv-inline' }, chip(item.source === 'mock-evidence' ? 'mock evidence' : item.source, 'slate'), code(item.clientId))))))))
        : empty('شاهد ورودی ثبت نشده است.'));

    panel.append(h('div', { class: 'iga-grid iga-grid--wide' }, controlSection, dataSection), logSection);
  }

  function renderDecisionResult(container, record) {
    clear(container);
    const { request, result } = record;
    const permit = result.decision === 'Permit';
    container.append(h('div', { class: 'iga-decision ' + (permit ? 'iga-decision--permit' : 'iga-decision--deny') },
      h('h4', {}, chip(permit ? 'Permit · اجازه' : 'Deny · منع', permit ? 'teal' : 'amber'), code(result.reason)),
      h('p', {}, result.explanation),
      h('dl', { class: 'iga-detail-list' },
        h('div', {}, h('dt', {}, 'هویت'), h('dd', {}, code(request.subject))),
        h('div', {}, h('dt', {}, 'برنامه'), h('dd', {}, appChip(findApp(request.appKey) || { displayName: request.appKey, color: 'slate' }))),
        h('div', {}, h('dt', {}, 'سازمان'), h('dd', {}, request.tenantId ? tenantName(request.tenantId) : 'همهٔ سازمان‌های مجاز')),
        h('div', {}, h('dt', {}, 'مجوز بررسی‌شده'), h('dd', {}, request.permission ? code(request.permission) : 'هر مجوزی از برنامه')),
        h('div', {}, h('dt', {}, 'زمان ارزیابی'), h('dd', {}, fmtDate(result.evaluatedAt))),
        h('div', {}, h('dt', {}, 'حالت'), h('dd', {}, 'شبیه‌سازی PDP؛ بدون تغییر وضعیت'))),
      result.matchedGrants?.length ? h('div', {},
        h('h4', { style: null }, 'منابع مؤثر پوشش‌دهنده (' + num(result.matchedGrants.length) + ')'),
        h('ul', {}, result.matchedGrants.map(grant => h('li', {}, (findApp(grant.appKey)?.displayName || grant.appKey) + ' · ' + grant.roleName + ' (', code(grant.roleKey), ') · ' + grant.tenantName + ' · ' + sourceLabel(grant) + ' · مجوزها: ' + (grant.permissions || []).join('، '))))) : null,
      permit ? h('p', { class: 'iga-small iga-muted' }, 'تعهدهای پاسخ: ' + ((result.obligations || []).join('، ') || '—') + '. این پاسخ شبیه‌سازی است و مجوز را در برنامهٔ مقصد اجرا نمی‌کند.') : null));
  }

  // ------------------------------------------------------------------ evidence

  function renderEvidence() {
    const panel = clear(byId('panel-evidence'));
    const data = d();
    const kinds = [...new Set((data.audit || []).map(x => x.kind))].sort();
    const kindSelect = h('select', { 'aria-label': 'فیلتر نوع رخداد', onchange: event => { state.auditKind = event.target.value; renderAuditTable(); } },
      h('option', { value: 'all' }, 'همهٔ رخدادها'), kinds.map(kind => new Option(kind, kind, false, kind === state.auditKind)));
    const searchInput = h('input', { type: 'search', placeholder: 'جست‌وجو در خلاصه، عامل یا شاهد', value: state.auditSearch, 'aria-label': 'جست‌وجو در شواهد ممیزی', oninput: event => { state.auditSearch = event.target.value; renderAuditTable(); } });
    const tableWrap = h('div', { id: 'iga-audit-table', 'aria-live': 'polite' });
    function renderAuditTable() {
      const query = state.auditSearch.trim().toLowerCase();
      const rows = (data.audit || []).filter(x => (state.auditKind === 'all' || x.kind === state.auditKind) && (!query || [x.summary, x.actor, x.evidence, x.subject].some(v => String(v || '').toLowerCase().includes(query))));
      clear(tableWrap);
      if (!rows.length) { tableWrap.append(empty('رویدادی با این فیلتر پیدا نشد.')); return; }
      tableWrap.append(h('p', { class: 'iga-search-count' }, num(rows.length) + ' رخداد از ' + num((data.audit || []).length) + ' رخداد اخیر'),
        h('div', { class: 'iga-table-wrap' }, h('table', { class: 'iga-table' },
          h('thead', {}, h('tr', {}, h('th', {}, 'زمان'), h('th', {}, 'رخداد'), h('th', {}, 'خلاصه'), h('th', {}, 'عامل'), h('th', {}, 'سازمان'), h('th', {}, 'شاهد'))),
          h('tbody', {}, rows.map(item => h('tr', {},
            h('td', { class: 'iga-small' }, fmtDate(item.at)),
            h('td', {}, chip(item.kind, KIND_TONES[item.kind] || 'slate'), h('div', {}, chip(item.source === 'seed-evidence' ? 'شاهد seed' : item.source, 'slate'))),
            h('td', {}, item.summary, item.subject ? h('div', { class: 'iga-small iga-muted' }, 'هویت: ', code(item.subject)) : null),
            h('td', {}, code(item.actor)),
            h('td', {}, item.tenantId ? tenantName(item.tenantId) : '—'),
            h('td', {}, h('span', { class: 'iga-small iga-muted' }, item.evidence))))))));
    }
    renderAuditTable();
    panel.append(section('شواهد ممیزی IGA', 'هر تعریف نقش، تخصیص مستقیم، اتصال سیت و رویدادseed با زمان، عامل، سازمان و شاهد ثبت می‌شود.', null,
      h('div', { class: 'iga-toolbar' }, field('نوع رخداد', kindSelect), field('جست‌وجو', searchInput)), tableWrap),
      section('منابع شاهد تعریف نقش‌ها و وضعیت SSO', 'این نقش‌ها از کد و مستندات برنامه‌های فن‌آسا استخراج شده‌اند؛ هر جا شاهد کافی نبوده، صریحاً «پیشنهادی» یا «نیازمند مهاجرت» علامت خورده است.', null,
        h('div', { class: 'iga-list' }, (data.evidenceSources || []).map(src => h('div', { class: 'iga-role-card' },
          h('div', { class: 'iga-role-card__head' }, h('h4', {}, src.title), chip('source evidence', 'slate')),
          code(src.path, 'iga-role-card__key'), h('p', {}, src.note))))),
      section('محدودهٔ شواهد و دادهٔ نمونه', 'برای جلوگیری از ادعای بیش از شاهد', null,
        h('p', { class: 'iga-small' }, 'چارت رسمی مصوب گروه توسعه سرمایه‌گذاری انتخاب در این workspace یافت نشد. چارت، سیت‌ها و انتصاب‌های این نسخه از نام مدیران و شرکت‌های موجود در seed سیمرغ و ساختار نمونه ساخته شده و در تب چارت با برچسب «چارت نمونه» نمایش داده می‌شود؛ پیش از استفادهٔ عملیاتی باید با سند رسمی منابع انسانی تطبیق و تأیید شود.'),
        h('p', { class: 'iga-small iga-muted' }, 'لاگ‌های ورود و تصمیم‌های این نسخه شواهد ماک‌اند. دایرکتوری SSO در حالت پیش‌فرض شبیه‌سازی است و اتصال واقعی Keycloak Admin API فقط با تنظیم Sso:Mode=keycloak-admin فعال می‌شود. هیچ گذرواژه، refresh token یا profile موازی در Fabric ذخیره نمی‌شود.')));
  }

  // ------------------------------------------------------------------ modal helpers

  function modalFocusable() {
    const dialog = root.querySelector('.iga-modal__dialog');
    if (!dialog) return [];
    return [...dialog.querySelectorAll('button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])')].filter(node => !node.disabled && !node.hidden && node.offsetParent !== null);
  }

  function openModal(title, content) {
    const modal = byId('iga-modal');
    state.modalReturnFocus = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    byId('iga-modal-title').textContent = title;
    clear(byId('iga-modal-body')).append(content);
    modal.hidden = false;
    document.body.classList.add('iga-modal-open');
    setTimeout(() => {
      const focusable = modalFocusable();
      if (focusable.length) focusable[0].focus();
      else root.querySelector('.iga-modal__dialog')?.focus();
    }, 0);
  }

  function closeModal() {
    const modal = byId('iga-modal');
    if (!modal || modal.hidden) return;
    modal.hidden = true;
    clear(byId('iga-modal-body'));
    document.body.classList.remove('iga-modal-open');
    if (state.modalReturnFocus && typeof state.modalReturnFocus.focus === 'function') state.modalReturnFocus.focus();
    state.modalReturnFocus = null;
  }

  function modalForm(title, fields, submitLabel, onSubmit, intro) {
    const error = errorBox();
    const submit = h('button', { type: 'submit', class: 'iga-btn iga-btn--primary' }, submitLabel);
    const cancel = h('button', { type: 'button', class: 'iga-btn iga-btn--secondary', onclick: () => closeModal() }, 'انصراف');
    const form = h('form', { class: 'iga-modal-form', novalidate: true },
      intro ? h('p', { class: 'iga-muted iga-small' }, intro) : null,
      ...fields, error,
      h('div', { class: 'iga-modal__actions' }, cancel, submit));
    form.addEventListener('submit', async event => {
      event.preventDefault();
      error.hidden = true;
      setBusy(submit, true, 'در حال ذخیره…');
      try { await onSubmit(form, submit); }
      catch (submitError) { showFormError(form, submitError); setBusy(submit, false); }
    });
    openModal(title, form);
    return form;
  }

  function openCreateUserModal() {
    const username = h('input', { name: 'username', dir: 'ltr', required: true, maxlength: 64, autocomplete: 'off', placeholder: 'مثلاً m.rezaei' });
    const displayName = h('input', { name: 'displayName', required: true, maxlength: 200, placeholder: 'نام و نام خانوادگی' });
    const email = h('input', { name: 'email', type: 'email', dir: 'ltr', required: true, maxlength: 254, placeholder: 'name@entekhab.local' });
    const password = h('input', { name: 'temporaryPassword', type: 'password', dir: 'ltr', required: true, minlength: 8, maxlength: 200, autocomplete: 'new-password', placeholder: 'حداقل ۸ نویسه' });
    const requireChange = h('input', { name: 'requirePasswordChange', type: 'checkbox', checked: true });
    const orgChecks = d().organizations.map(org => {
      const input = h('input', { type: 'checkbox', value: org.tenantId });
      return { org, input, node: check(h('span', {}, org.tenantName, ' · ', code(org.tenantKey)), input) };
    });
    const form = modalForm('تعریف کاربر در SSO', [
      field('نام کاربری (username)', username, 'با حروف کوچک انگلیسی، رقم، نقطه، خط تیره یا زیرخط؛ در SSO یکتا است.'),
      h('div', { class: 'iga-form-row' }, field('نام نمایشی', displayName), field('ایمیل', email)),
      field('رمز موقت', password, 'فقط برای ثبت در SSO استفاده می‌شود و در فابریک هویت ذخیره نمی‌شود.'),
      check('کاربر باید در اولین ورود رمز را تغییر دهد', requireChange),
      h('div', { class: 'iga-field' }, h('span', { class: 'iga-label' }, 'عضویت سازمانی (چند انتخاب مجاز است)'), h('div', { class: 'iga-checklist' }, orgChecks.map(x => x.node)), h('small', {}, 'می‌توانید کاربر را بدون سازمان هم تعریف کنید و بعداً از تب تخصیص دسترسی یا انتصاب سیت، عضویت را فعال کنید.')),
      h('p', { class: 'iga-note' }, d().directory?.mode === 'keycloak-admin' ? 'کاربر از Keycloak Admin API ساخته می‌شود؛ رمز موقت فقط به Keycloak ارسال می‌شود.' : d().directory?.mode === 'mock' ? 'دایرکتوری SSO در حالت شبیه‌سازی است؛ این کاربر فقط در همین محیط نمونه معتبر است.' : 'دایرکتوری SSO برای این محیط پیکربندی نشده است؛ ثبت کاربر با خطای سرور رد می‌شود.')
    ], 'ثبت در SSO و اتصال سازمان‌ها', async (formNode, button) => {
      const payload = {
        username: username.value.trim().toLowerCase(),
        displayName: displayName.value.trim(),
        email: email.value.trim().toLowerCase(),
        temporaryPassword: password.value,
        tenantIds: orgChecks.filter(x => x.input.checked).map(x => x.org.tenantId),
        requirePasswordChange: requireChange.checked
      };
      if (!payload.username || !payload.displayName || !payload.email || !payload.temporaryPassword) throw new Error('نام کاربری، نام نمایشی، ایمیل و رمز موقت الزامی است.');
      if (payload.temporaryPassword.length < 8) throw new Error('رمز موقت باید حداقل ۸ نویسه باشد.');
      const result = await post('/identities', payload);
      state.selectedPerson = result.identity.subject;
      password.value = '';
      closeModal();
      toast('کاربر در SSO تعریف شد و عضویت سازمان‌های انتخاب‌شده ثبت گردید.');
      await load();
      state.selectedPerson = result.identity.subject;
      renderPeople();
      setTab('people');
    });
    return form;
  }

  function openSsoModal(app) {
    const client = h('input', { name: 'clientId', dir: 'ltr', required: true, maxlength: 100, value: app.ssoClientId || '', placeholder: 'fanasa-app-web' });
    const evidence = h('input', { name: 'evidence', required: true, maxlength: 500, value: app.ssoStatus === 'enforced' ? app.ssoEvidence : '', placeholder: 'نشانی کد/سند OIDC، کلاینت Keycloak و نتیجهٔ آزمون ورود' });
    const reason = h('input', { name: 'reason', required: true, maxlength: 1000, placeholder: 'مثلاً: تکمیل مهاجرت SSO و تأیید تیم محصول' });
    modalForm('ثبت شاهد اتصال SSO · ' + app.displayName, [
      h('p', { class: 'iga-note iga-note--warn' }, 'این اقدام وضعیت برنامه را «SSO اجباری» می‌کند. فقط زمانی انجام دهید که کلاینت OIDC در Keycloak مرکزی با callback و logout دقیق پیکربندی شده و ورود واقعی آزمون شده باشد.'),
      field('شناسهٔ کلاینت OIDC', client, 'حتماً با Client ID در realm فن‌آسا یکسان باشد.'),
      field('شاهد اتصال', evidence, 'مسیر کد/سند و نتیجهٔ آزمون ورود را ثبت کنید.'),
      field('دلیل تغییر', reason)
    ], 'ثبت اتصال SSO', async () => {
      if (!client.value.trim() || !evidence.value.trim() || !reason.value.trim()) throw new Error('کلاینت، شاهد و دلیل الزامی است.');
      await post('/apps/' + encodeURIComponent(app.key) + '/sso', { ssoClientId: client.value.trim(), evidence: evidence.value.trim(), reason: reason.value.trim() });
      closeModal(); toast('وضعیت SSO برنامه به‌روزرسانی شد.'); await load();
    }, 'برنامه پس از این ثبت در ارزیابی دیتاپلین فقط از طریق SSO مجاز خواهد بود.');
  }

  function openRoleModal(app, role) {
    const editing = Boolean(role);
    const slug = h('input', { name: 'slug', dir: 'ltr', required: true, maxlength: 60, value: role?.slug || '', disabled: editing, placeholder: 'workspace-viewer' });
    const preview = h('code', { class: 'iga-role-card__key', dir: 'ltr' }, app.key + '.' + (role?.slug || '…'));
    slug.addEventListener('input', () => { preview.textContent = app.key + '.' + (slug.value.trim() || '…'); });
    const displayName = h('input', { name: 'displayName', required: true, maxlength: 200, value: role?.displayName || '' });
    const sourceRoleKey = h('input', { name: 'sourceRoleKey', dir: 'ltr', maxlength: 100, value: role?.sourceRoleKey || '', placeholder: 'کلید نقش در محصول مبدأ (اختیاری)' });
    const description = h('textarea', { name: 'description', required: true, maxlength: 1000, rows: 3 }, role?.description || '');
    const permissions = h('textarea', { name: 'permissions', dir: 'ltr', rows: 4, placeholder: 'هر خط یک کلید مجوز؛ مثلاً dabir.reports.view' }, (role?.permissions || []).join('\n'));
    const evidence = h('input', { name: 'evidence', required: true, maxlength: 500, value: role?.evidence || '', placeholder: 'مسیر فایل یا سند تعریف نقش' });
    const status = h('select', { name: 'status' }, ['active', 'draft', 'retired'].map(value => new Option(ROLE_STATUS[value], value, false, (role?.status || 'active') === value)));
    const reason = h('input', { name: 'reason', required: true, maxlength: 1000, value: editing ? 'به‌روزرسانی تعریف نقش' : 'تعریف نقش تازه در کاتالوگ IGA' });
    modalForm(editing ? 'ویرایش نقش · ' + role.roleKey : 'افزودن نقش به برنامهٔ ' + app.displayName, [
      h('p', { class: 'iga-small' }, 'کلید استاندارد نقش: ', preview, ' — الگوی ثابت ', code('{app-key}.{role-slug}'), '؛ بخش برنامه ثابت است و بخش نقش با حروف کوچک انگلیسی، رقم و خط تیره ساخته می‌شود.'),
      h('div', { class: 'iga-form-row' }, field('بخش نقش (slug)', slug, editing ? 'در ویرایش، کلید نقش تغییر نمی‌کند؛ برای کلید تازه نقش جدید بسازید.' : 'مثال: workspace-viewer'), field('نام نمایشی', displayName)),
      h('div', { class: 'iga-form-row' }, field('کلید نقش در محصول مبدأ', sourceRoleKey, 'برای ردگیری نقش اصلی در کد محصول'), field('وضعیت نقش', status)),
      field('توضیح', description),
      field('مجوزها (هر خط یک کلید)', permissions, 'کلیدها بدون فاصله؛ می‌توانید با ویرگول هم جدا کنید.'),
      field('شاهد تعریف نقش', evidence, 'فایل کد، سند محصول یا تصمیم تأییدشده'),
      field('دلیل تغییر', reason)
    ], editing ? 'ذخیرهٔ نسخهٔ تازه' : 'تعریف نقش', async () => {
      const roleSlug = (editing ? role.slug : slug.value.trim().toLowerCase());
      if (!/^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$/.test(roleSlug)) throw new Error('بخش نقش باید با حرف کوچک انگلیسی شروع شود و فقط حروف کوچک، رقم و خط تیره داشته باشد.');
      const permissionList = permissions.value.split(/[\n,]+/).map(x => x.trim()).filter(Boolean);
      if (!displayName.value.trim() || !description.value.trim() || !evidence.value.trim() || !reason.value.trim()) throw new Error('نام، توضیح، شاهد و دلیل الزامی است.');
      const saved = await post('/roles', { appKey: app.key, slug: roleSlug, sourceRoleKey: sourceRoleKey.value.trim(), displayName: displayName.value.trim(), description: description.value.trim(), permissions: permissionList, evidence: evidence.value.trim(), status: status.value, reason: reason.value.trim() });
      state.selectedApp = app.key;
      closeModal(); toast(editing ? 'نسخهٔ تازهٔ نقش ثبت شد.' : 'نقش تازه با کلید ' + saved.roleKey + ' تعریف شد.'); await load();
    });
  }

  function openCreateSeatModal(org) {
    const units = flattenUnits(org.units);
    const unitSelect = h('select', { name: 'unitId', required: true }, units.map(u => new Option('— '.repeat(u.depth) + u.name + ' (' + u.code + ')', u.id)));
    const name = h('input', { name: 'name', required: true, maxlength: 200, placeholder: 'مثلاً کارشناس ارشد امنیت' });
    const code = h('input', { name: 'code', dir: 'ltr', required: true, maxlength: 80, placeholder: 'SEC-OFFICER' });
    const capacity = h('input', { name: 'capacity', type: 'number', min: 1, max: 10000, value: 1, required: true });
    const reason = h('input', { name: 'reason', required: true, maxlength: 1000, placeholder: 'مرجع ایجاد سیت در چارت' });
    modalForm('افزودن سیت به ' + org.tenantName, [
      h('p', { class: 'iga-small iga-muted' }, 'سیت یک جایگاه در واحد سازمانی است. پس از ساخت می‌توانید نقش‌های برنامه را به آن متصل و فرد منصوب کنید.'),
      field('واحد سازمانی', unitSelect), h('div', { class: 'iga-form-row' }, field('نام سیت', name), field('کد ثابت سیت', code)),
      field('ظرفیت هم‌زمان', capacity, 'حداکثر تعداد افرادی که می‌توانند هم‌زمان در این سیت باشند.'),
      field('دلیل ایجاد', reason)
    ], 'ایجاد سیت', async () => {
      if (!name.value.trim() || !code.value.trim() || !reason.value.trim()) throw new Error('نام، کد و دلیل ایجاد سیت الزامی است.');
      const cap = Number(capacity.value);
      if (!Number.isInteger(cap) || cap < 1 || cap > 10000) throw new Error('ظرفیت باید عددی صحیح بین ۱ تا ۱۰۰۰۰ باشد.');
      await post('/orgs/' + org.tenantId + '/seats', { unitId: unitSelect.value, name: name.value.trim(), code: code.value.trim(), capacity: cap, reason: reason.value.trim() });
      closeModal(); toast('سیت تازه ساخته شد.'); await load();
      const updatedOrg = findOrg(org.tenantId);
      const created = allSeats(updatedOrg).find(s => s.code.toLowerCase() === code.value.trim().toLowerCase());
      if (created) state.selectedSeat = created.positionId;
      state.selectedOrg = org.tenantId; renderOrg(); setTab('org');
    });
  }

  function openBindModal(org, seat) {
    const appSelect = h('select', { name: 'appKey', required: true }, appOptions(state.selectedApp));
    const roleSelect = h('select', { name: 'roleKey', required: true });
    function fillRoles() {
      const app = findApp(appSelect.value);
      const roles = appRoles(appSelect.value).filter(r => r.status === 'active');
      clear(roleSelect).append(...(roles.length ? roles.map(role => new Option(role.displayName + ' — ' + role.roleKey, role.roleKey)) : [new Option('نقشی برای این برنامه وجود ندارد', '')]));
    }
    appSelect.addEventListener('change', fillRoles); fillRoles();
    const scope = h('select', { name: 'scope' }, [new Option('سازمان (همین سازمان)', 'organization'), new Option('واحد سازمانی (آماده برای توسعه)', 'unit')]);
    const validFrom = h('input', { name: 'validFrom', type: 'datetime-local' });
    const validTo = h('input', { name: 'validTo', type: 'datetime-local' });
    const reason = h('input', { name: 'reason', required: true, maxlength: 1000, placeholder: 'مبنای اتصال نقش به این سیت' });
    modalForm('افزودن نقش برنامه به سیت · ' + seat.name, [
      h('p', { class: 'iga-small iga-muted' }, 'نقش انتخاب‌شده از این پس به هر فردی که در این سیت منصوب باشد به‌صورت خودکار داده می‌شود. اتصال به‌تنهایی به کسی که در سیت نیست دسترسی نمی‌دهد.'),
      h('div', { class: 'iga-form-row' }, field('برنامه', appSelect), field('نقش', roleSelect)),
      h('div', { class: 'iga-form-row' }, field('دامنه', scope), field('دلیل اتصال', reason)),
      h('div', { class: 'iga-form-row' }, field('شروع اعتبار (اختیاری)', validFrom), field('پایان اعتبار (اختیاری)', validTo), h('small', { class: 'iga-muted iga-small' }, 'خالی یعنی بدون محدودیت زمانی؛ ارزیابی با ساعت سرور انجام می‌شود.'))
    ], 'ثبت اتصال نقش', async () => {
      if (!roleSelect.value) throw new Error('نقش انتخاب‌شده معتبر نیست.');
      if (!reason.value.trim()) throw new Error('دلیل اتصال الزامی است.');
      const from = validFrom.value ? isoFromLocal(validFrom.value) : null;
      const to = validTo.value ? isoFromLocal(validTo.value) : null;
      if ((validFrom.value && !from) || (validTo.value && !to)) throw new Error('بازهٔ اعتبار معتبر نیست.');
      if (to && new Date(to) <= new Date()) throw new Error('پایان اعتبار باید در آینده باشد.');
      await post('/orgs/' + org.tenantId + '/seats/' + seat.positionId + '/bindings', { appKey: appSelect.value, roleKey: roleSelect.value, scope: scope.value, validFrom: from, validTo: to, reason: reason.value.trim() });
      closeModal(); toast('نقش به سیت متصل شد؛ دارندگان فعلی این سیت در ارزیابی بعدی آن را می‌گیرند.'); await load(); state.selectedSeat = seat.positionId; renderOrg();
    });
  }

  function openRevokeBindingModal(org, binding) {
    const reason = h('input', { name: 'reason', required: true, maxlength: 1000, placeholder: 'دلیل برداشتن اتصال' });
    modalForm('برداشتن اتصال نقش از سیت', [
      h('p', {}, 'اتصال ', code(binding.roleKey), ' از سیت برداشته می‌شود. متصدیان فعلی این نقش را از دست می‌دهند، مگر آنکه منبع دیگری (سیت دیگر یا تخصیص مستقیم) آن را پوشش دهد.'),
      field('دلیل تغییر', reason)
    ], 'برداشتن اتصال', async () => {
      if (!reason.value.trim()) throw new Error('دلیل تغییر الزامی است.');
      await post('/orgs/' + org.tenantId + '/seat-bindings/' + binding.id + '/revoke', { reason: reason.value.trim() });
      closeModal(); toast('اتصال نقش از سیت برداشته شد.'); await load(); state.selectedSeat = binding.positionId; renderOrg();
    });
  }

  function openAssignSeatModal(org, seat) {
    const subject = h('select', { name: 'subject', required: true }, identityOptions(state.selectedPerson));
    const from = h('input', { name: 'from', type: 'datetime-local', step: 1, value: toLocalInput(new Date(), true) });
    const to = h('input', { name: 'to', type: 'datetime-local' });
    const reason = h('input', { name: 'reason', required: true, maxlength: 1000, placeholder: 'مبنای انتصاب در سیت' });
    modalForm('انتصاب فرد به سیت · ' + seat.name, [
      h('p', { class: 'iga-small iga-muted' }, 'با انتصاب، عضویت فرد در سازمان در صورت نیاز فعال می‌شود و همهٔ نقش‌های فعال متصل به این سیت به‌صورت خودکار تا پایان انتصاب محاسبه می‌شوند.'),
      field('فرد', subject),
      h('div', { class: 'iga-form-row' }, field('شروع انتصاب', from), field('پایان انتصاب (اختیاری)', to)),
      field('دلیل انتصاب', reason)
    ], 'ثبت انتصاب', async () => {
      if (!subject.value) throw new Error('فرد را انتخاب کنید.');
      const fromIso = from.value ? isoFromLocal(from.value) : null;
      const toIso = to.value ? isoFromLocal(to.value) : null;
      if (from.value && !fromIso) throw new Error('زمان شروع معتبر نیست.');
      if (toIso && new Date(toIso) <= new Date(fromIso || Date.now())) throw new Error('پایان انتصاب باید بعد از شروع باشد.');
      if (!reason.value.trim()) throw new Error('دلیل انتصاب الزامی است.');
      await post('/orgs/' + org.tenantId + '/seats/' + seat.positionId + '/assign', { subject: subject.value, from: fromIso, to: toIso, reason: reason.value.trim() });
      closeModal(); toast('انتصاب ثبت شد؛ نقش‌های سیت به‌صورت خودکار به دسترسی فرد اضافه شد.'); state.selectedOrg = org.tenantId; state.selectedSeat = seat.positionId; await load(); renderOrg();
    });
  }

  function openEndSeatModal(org, seat, occupant) {
    let endDefault = new Date();
    const fromMs = new Date(occupant.from).getTime();
    if (Number.isFinite(fromMs) && endDefault.getTime() <= fromMs) endDefault = new Date(fromMs + 1000);
    const when = h('input', { name: 'to', type: 'datetime-local', step: 1, value: toLocalInput(endDefault, true) });
    const reason = h('input', { name: 'reason', required: true, maxlength: 1000, placeholder: 'دلیل پایان انتصاب (انتقال، استعفا، پایان مأموریت…)' });
    modalForm('پایان انتصاب · ' + occupant.displayName, [
      h('p', {}, 'با پایان انتصاب، نقش‌هایی که فقط از این سیت می‌آمدند در ارزیابی بعدی حذف می‌شوند. تخصیص‌های مستقیم و سایر سیت‌ها دست‌نخورده می‌مانند.'),
      field('زمان پایان', when, 'زمان پایان باید بعد از شروع انتصاب باشد.'), field('دلیل پایان', reason)
    ], 'پایان انتصاب', async () => {
      let iso = when.value ? isoFromLocal(when.value) : null;
      if (!iso) throw new Error('زمان پایان معتبر نیست.');
      const occupantFromMs = new Date(occupant.from).getTime();
      if (Number.isFinite(occupantFromMs) && new Date(iso).getTime() <= occupantFromMs) iso = new Date(occupantFromMs + 1000).toISOString();
      if (!reason.value.trim()) throw new Error('دلیل پایان الزامی است.');
      await post('/orgs/' + org.tenantId + '/appointments/' + occupant.appointmentId + '/end', { to: iso, reason: reason.value.trim() });
      closeModal(); toast('انتصاب پایان یافت؛ نقش‌های وابسته به این سیت دیگر محاسبه نمی‌شوند.'); state.selectedOrg = org.tenantId; state.selectedSeat = seat.positionId; await load(); renderOrg();
    });
  }

  function openRevokeDirectModal(assignment) {
    const reason = h('input', { name: 'reason', required: true, maxlength: 1000, placeholder: 'دلیل لغو تخصیص مستقیم' });
    modalForm('لغو تخصیص مستقیم', [
      h('p', {}, 'تخصیص مستقیم ', code(assignment.roleKey), ' از ', code(assignment.subject), ' در سازمان «' + tenantName(assignment.tenantId) + '» لغو می‌شود. اگر نقش از سیت دیگری بیاید، آن مسیر حفظ می‌شود.'),
      field('دلیل لغو', reason)
    ], 'لغو تخصیص', async () => {
      if (!reason.value.trim()) throw new Error('دلیل لغو الزامی است.');
      await post('/assignments/direct/' + assignment.id + '/revoke', { reason: reason.value.trim() });
      closeModal(); toast('تخصیص مستقیم لغو شد.'); await load(); renderAccess();
    });
  }

  // ------------------------------------------------------------------ static events and init

  function bindStatic() {
    for (const button of root.querySelectorAll('[role="tab"]')) {
      button.addEventListener('click', () => setTab(button.dataset.tab));
      button.addEventListener('keydown', event => {
        const index = TABS.indexOf(button.dataset.tab);
        let next = null;
        if (event.key === 'ArrowLeft') next = TABS[(index + 1) % TABS.length];
        else if (event.key === 'ArrowRight') next = TABS[(index - 1 + TABS.length) % TABS.length];
        else if (event.key === 'Home') next = TABS[0];
        else if (event.key === 'End') next = TABS[TABS.length - 1];
        if (next) { event.preventDefault(); setTab(next, true); }
      });
    }
    root.querySelectorAll('[data-close-modal]').forEach(node => node.addEventListener('click', event => { event.preventDefault(); closeModal(); }));
    document.addEventListener('keydown', event => {
      const modal = byId('iga-modal');
      if (!modal || modal.hidden) return;
      if (event.key === 'Escape') { event.preventDefault(); closeModal(); return; }
      if (event.key === 'Tab') {
        const focusable = modalFocusable();
        if (!focusable.length) return;
        const first = focusable[0], last = focusable[focusable.length - 1];
        if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
        else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
      }
    });
    byId('iga-open-create-user')?.addEventListener('click', () => openCreateUserModal());
    byId('iga-quick-decide')?.addEventListener('click', () => {
      setTab('plane');
      const target = byId('iga-plane-subject');
      const free = byId('iga-plane-subject-free');
      const focusTarget = target?.options.length ? target : free;
      if (focusTarget) focusTarget.focus({ preventScroll: false });
    });
  }

  function init() {
    bindStatic();
    const hash = (location.hash || '').replace(/^#/, '');
    if (TABS.includes(hash)) state.tab = hash;
    setTab(state.tab, false, true);
    load();
  }

  init();
})();
