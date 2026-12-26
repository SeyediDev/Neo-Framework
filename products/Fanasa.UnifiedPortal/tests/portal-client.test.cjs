const { test: nodeTest } = require('node:test');
const test = (name, run) => nodeTest(name, { timeout: 5000 }, run);
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const navigation = require('../src/Fanasa.UnifiedPortal.Web/wwwroot/portal-navigation.js');
const navigationSource = fs.readFileSync(path.join(__dirname, '../src/Fanasa.UnifiedPortal.Web/wwwroot/portal-navigation.js'), 'utf8');

// Execute the shipped script without adding a browser/DOM package to the product.
// This models request and control state, not layout; real layout is checked separately.
const source = fs.readFileSync(path.join(__dirname, '../src/Fanasa.UnifiedPortal.Web/wwwroot/portal.js'), 'utf8');
class Element {
    constructor(tag = 'div') {
        this.tag = tag;
        this.children = [];
        this.listeners = {};
        this.attributes = {};
        this.dataset = {};
        this.value = '';
        this.disabled = false;
        this.hidden = false;
        this.textContent = '';
        const classes = new Set();
        this.classList = {
            add: name => classes.add(name), remove: name => classes.delete(name),
            contains: name => classes.has(name),
            toggle: (name, enabled) => enabled ? classes.add(name) : classes.delete(name)
        };
    }
    querySelectorAll(selector) {
        const descendants = this.children.flatMap(child => [child, ...child.querySelectorAll(selector)]);
        return descendants.filter(child => selector === 'h3' ? child.tag === 'h3'
            : child.className === selector.split(':')[0].slice(1) && (!selector.includes(':not') || !child.hidden));
    }
    querySelector(selector) { return this.querySelectorAll(selector)[0]; }
    addEventListener(name, callback) { this.listeners[name] = callback; }
    append(...children) { this.children.push(...children); }
    add(option) { this.append(option); if (option.selected) this.value = option.value; }
    replaceChildren(...children) { this.children = children; if (this.tag === 'select') this.value = children.find(x => x.selected)?.value || children[0]?.value || ''; }
    get options() { return this.children; }
    setAttribute(name, value) { this.attributes[name] = value; }
    removeAttribute(name) { delete this.attributes[name]; }
    focus() { this.focused = true; }
    dispatch(name, event = {}) { return this.listeners[name]({ preventDefault() {}, ...event }); }
}
class Option extends Element {
    constructor(text, value, defaultSelected = false, selected = false) {
        super('option'); this.textContent = text; this.value = value; this.selected = selected;
    }
}
function setup(options = {}) {
    const ids = ['center-search', 'center-search-clear', 'center-filter-reset', 'center-filter-summary',
        'visible-count', 'no-results', 'workspace', 'organization-form',
        'organization-select', 'organization-submit', 'workspace-refresh', 'workspace-status',
        'product-search', 'product-search-controls', 'product-search-status', 'product-grid', 'workspace-empty', 'empty-title', 'empty-description', 'product-count', 'workspace-login'];
    const elements = Object.fromEntries(ids.map(id => [id, new Element(id === 'organization-select' ? 'select' : 'div')]));
    if (options.anonymous) delete elements['organization-form'];
    elements['organization-select'].replaceChildren(new Option('انتخاب', ''), new Option('سازمان', 'tenant-a', false, true));
    elements['product-grid'].append(new Element('stale-link'));
    const requests = [];
    const ignoresAbort = options.ignoresAbort === true;
    const timers = new Map();
    let timerId = 0;
    const cards = (options.centers || []).map(center => {
        const card = new Element('article');
        card.dataset = { search: center.search, state: center.state };
        return card;
    });
    const buttons = ['all', 'active', 'upcoming'].map(filter => {
        const button = new Element('button');
        button.dataset.filter = filter;
        button.textContent = filter;
        return button;
    });
    const location = new URL(options.location || 'https://portal.test/?tenantId=tenant-a#workspace');
    const history = [];
    const navigationLinks = Object.fromEntries(['home', 'workspace', 'services', 'centers'].map(key => {
        const link = new Element('a'); link.dataset.portalLink = key; return [key, link];
    }));
    const windowEvents = {};
    const context = vm.createContext({
        document: {
            body: { dataset: { portalPage: 'home', portalOrganization: options.initialOrganization || '' } },
            getElementById: id => elements[id], querySelectorAll: selector =>
                selector === '.center-card' ? cards : selector === '[data-filter]' ? buttons
                    : selector === '[data-portal-link]' ? Object.values(navigationLinks)
                        : selector === '[data-portal-login]' ? [elements['workspace-login']] : [],
            createElement: tag => new Element(tag)
        }, Option, URL, AbortController, location, window: { addEventListener: (name, callback) => { windowEvents[name] = callback; } },
        history: { replaceState: (_, __, url) => history.push(String(url)) },
        setTimeout: (callback, delay) => { const id = ++timerId; timers.set(id, { callback, delay }); return id; },
        clearTimeout: id => timers.delete(id),
        fetch: (url, options) => new Promise((resolve, reject) => {
            const entry = { url: String(url), options, resolve, reject };
            requests.push(entry);
            if (!ignoresAbort) options.signal.addEventListener('abort', () => reject(Object.assign(new Error('aborted'), { name: 'AbortError' })), { once: true });
        })
    });
    vm.runInContext(navigationSource, context);
    vm.runInContext(source, context);
    return { elements, requests, timers, history, cards, buttons, navigationLinks,
        setHash: hash => { location.hash = hash; windowEvents.hashchange?.(); },
        start: () => elements['workspace-refresh'].dispatch('click'),
        expire: () => { const [id, timer] = timers.entries().next().value; timers.delete(id); timer.callback(); }
    };
}
const payload = (tenant = 'tenant-a') => ({
    status: 'Ready', organizations: [{ id: tenant, name: 'سازمان' }], activeOrganizationId: tenant,
    activeOrganizationName: 'سازمان', products: [], message: 'هنوز سامانه‌ای فعال نشده است',
    presentation: { organizationPlaceholder: 'انتخاب سازمان', emptyTitle: 'بدون سامانه', needsSignIn: false, countLabel: '۰ سامانه' }
});
function response(data, json = () => Promise.resolve(data)) {
    return { ok: true, headers: { get: () => 'application/json; charset=utf-8' }, json };
}

test('navigation retains the selected organization between documents and stays on the document for local sections', () => {
    const organization = '11111111-1111-4111-8111-111111111111';
    assert.deepEqual(navigation.routesFor(organization, 'home'), {
        home: '#top', workspace: '#workspace', centers: '#centers', services: '/Workspace?tenantId=' + organization
    });
    assert.deepEqual(navigation.routesFor(organization, 'workspace'), {
        home: '/?tenantId=' + organization, workspace: '/?tenantId=' + organization + '#workspace',
        centers: '/?tenantId=' + organization + '#centers', services: '#top'
    });
});

test('navigation accepts only a canonical nonempty organization identifier and never an arbitrary destination', () => {
    for (const value of [undefined, null, '', 'tenant-a', '00000000-0000-0000-0000-000000000000',
        'https://other.example/', '//other.example/', '11111111-1111-4111-8111-111111111111&handler=Secret',
        ' 11111111-1111-4111-8111-111111111111', {}]) {
        assert.equal(navigation.routesFor(value, 'home').services, '/Workspace');
        assert.equal(navigation.routesFor(value, 'workspace').workspace, '/#workspace');
    }
    assert.equal(navigation.routesFor('AAAAAAAA-AAAA-4AAA-8AAA-AAAAAAAAAAAA', 'home').services,
        '/Workspace?tenantId=aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa');
});

test('sign-in links retain only the known page, allowed section and canonical organization', () => {
    const org = 'AAAAAAAA-AAAA-4AAA-8AAA-AAAAAAAAAAAA';
    const target = value => new URL(value, 'https://portal.test').searchParams.get('returnUrl');
    for (const section of ['catalog', 'requests', 'services', 'usage', 'publish', 'review'])
        assert.equal(target(navigation.signInUrlFor(org, 'workspace', '#' + section)), '/Workspace?tenantId=' + org.toLowerCase() + '#' + section);
    assert.equal(target(navigation.signInUrlFor(org, 'home', '#centers')), '/?tenantId=' + org.toLowerCase() + '#centers');
    for (const value of ['https://outside.test', '//outside.test', 'javascript:alert(1)', 'usage&handler=Secret'])
        assert.equal(target(navigation.signInUrlFor(null, 'workspace', value)), '/Workspace#catalog');
    assert.equal(target(navigation.signInUrlFor('tenant-a', 'home', '#usage')), '/#workspace');
});

test('home recovery follows section changes and accepted organization while clearing old context during refresh', async () => {
    const orgA = '11111111-1111-4111-8111-111111111111', orgB = '22222222-2222-4222-8222-222222222222';
    const app = setup({ initialOrganization: orgA });
    const target = () => new URL(app.elements['workspace-login'].attributes.href, 'https://portal.test').searchParams.get('returnUrl');
    assert.equal(target(), '/?tenantId=' + orgA + '#workspace');
    app.setHash('#centers'); assert.equal(target(), '/?tenantId=' + orgA + '#centers');
    const pending = app.start(); assert.equal(target(), '/#centers');
    app.requests[0].resolve(response(payload(orgB))); await pending;
    assert.equal(target(), '/?tenantId=' + orgB + '#centers');
    const failed = app.start(); app.requests[1].reject(new Error('offline')); await failed;
    assert.equal(target(), '/#centers');
});

test('shipped home navigation clears its previous organization on refresh and follows only the accepted response', async () => {
    const orgA = '11111111-1111-4111-8111-111111111111', orgB = '22222222-2222-4222-8222-222222222222';
    const app = setup({ initialOrganization: orgA });
    assert.equal(app.navigationLinks.services.attributes.href, '/Workspace?tenantId=' + orgA);
    const pending = app.start();
    assert.equal(app.navigationLinks.services.attributes.href, '/Workspace');
    app.requests[0].resolve(response(payload(orgB))); await pending;
    assert.equal(app.navigationLinks.services.attributes.href, '/Workspace?tenantId=' + orgB);
    const denied = app.start();
    app.requests[1].resolve(response({ ...payload(orgA), status: 'Forbidden' })); await denied;
    assert.equal(app.navigationLinks.services.attributes.href, '/Workspace');
    const failed = app.start(); app.requests[2].reject(new Error('offline')); await failed;
    assert.equal(app.navigationLinks.services.attributes.href, '/Workspace');
});

test('a late organization response cannot change navigation after the newer selection has completed', async () => {
    const orgA = '11111111-1111-4111-8111-111111111111', orgB = '22222222-2222-4222-8222-222222222222';
    const app = setup({ initialOrganization: orgA, ignoresAbort: true });
    const old = app.start(), current = app.start();
    app.requests[1].resolve(response(payload(orgB))); await current;
    app.requests[0].resolve(response(payload(orgA))); await old;
    assert.equal(app.navigationLinks.services.attributes.href, '/Workspace?tenantId=' + orgB);
});

test('refresh is no-store and removes stale links while retaining the verified selection', async () => {
    const app = setup();
    const pending = app.start();
    assert.equal(app.elements['workspace'].attributes['aria-busy'], 'true');
    assert.equal(app.elements['workspace-refresh'].disabled, true);
    assert.equal(app.elements['product-grid'].children.length, 0);
    assert.equal(app.elements['organization-select'].value, 'tenant-a');
    assert.equal(app.requests[0].options.cache, 'no-store');
    assert.equal(app.requests[0].options.credentials, 'same-origin');
    assert.equal(new URL(app.requests[0].url).searchParams.get('tenantId'), 'tenant-a');
    app.requests[0].resolve(response(payload()));
    await pending;
    assert.equal(app.elements['workspace-refresh'].disabled, false);
    assert.equal(app.elements['organization-select'].disabled, false);
    assert.equal(app.elements['workspace'].attributes['aria-busy'], undefined);
    assert.equal(app.timers.size, 0);
    assert.match(app.history[0], /tenantId=tenant-a#workspace$/);
});

test('a hung request reaches a bounded error and retry controls recover', async () => {
    const app = setup();
    const pending = app.start();
    assert.equal([...app.timers.values()][0].delay, 50000);
    app.expire();
    await pending;
    assert.equal(app.requests[0].options.signal.aborted, true);
    assert.equal(app.elements['workspace'].dataset.status, 'Unavailable');
    assert.match(app.elements['workspace-status'].textContent, /بیش از حد/);
    assert.equal(app.elements['workspace-refresh'].disabled, false);
    assert.equal(app.elements['organization-select'].disabled, false);
    assert.equal(app.elements['workspace'].attributes['aria-busy'], undefined);
    assert.equal(app.elements['product-grid'].children.length, 0);
    const retry = app.start();
    app.requests[1].resolve(response(payload()));
    await retry;
    assert.equal(app.elements['workspace'].dataset.status, 'Ready');
    assert.equal(app.timers.size, 0);
});

test('a request that ignores abort still times out and its late rejection cannot disturb retry', async () => {
    const app = setup({ ignoresAbort: true }), pending = app.start();
    app.expire();
    await pending;
    assert.equal(app.elements['workspace'].dataset.status, 'Unavailable');
    assert.equal(app.elements['workspace-refresh'].disabled, false);
    assert.equal(app.timers.size, 0);
    const retry = app.start();
    app.requests[0].reject(new Error('late network failure'));
    app.requests[1].resolve(response(payload('tenant-b')));
    await retry;
    assert.equal(app.elements['workspace'].dataset.status, 'Ready');
    assert.equal(app.elements['organization-select'].value, 'tenant-b');
});

test('a stalled body that ignores abort releases controls and cannot render after timeout', async () => {
    const app = setup(), pending = app.start();
    let started, finish;
    const reading = new Promise(resolve => { started = resolve; });
    app.requests[0].resolve(response(null, () => new Promise(resolve => { finish = resolve; started(); })));
    await reading;
    app.expire();
    await pending;
    assert.equal(app.elements['workspace'].dataset.status, 'Unavailable');
    assert.equal(app.elements['workspace-refresh'].disabled, false);
    assert.equal(app.timers.size, 0);
    finish(payload());
    await Promise.resolve();
    assert.equal(app.elements['workspace'].dataset.status, 'Unavailable');
    assert.equal(app.history.length, 0);
});

test('switching organizations settles an unresponsive previous request without enabling current controls', async () => {
    const app = setup({ ignoresAbort: true }), first = app.start();
    app.elements['organization-select'].value = 'tenant-b';
    const second = app.start();
    await first;
    assert.equal(app.elements['workspace-refresh'].disabled, true);
    assert.equal(app.timers.size, 1);
    app.requests[1].resolve(response(payload('tenant-b')));
    await second;
    app.requests[0].resolve(response(payload()));
    await Promise.resolve();
    assert.equal(app.elements['organization-select'].value, 'tenant-b');
    assert.equal(app.elements['workspace-refresh'].disabled, false);
    assert.equal(app.timers.size, 0);
});

test('the deadline also aborts a stalled body after successful response headers', async () => {
    const app = setup();
    const pending = app.start();
    let bodyStarted;
    const readingBody = new Promise(resolve => { bodyStarted = resolve; });
    app.requests[0].resolve(response(null, () => new Promise((_, reject) => {
        app.requests[0].options.signal.addEventListener('abort', () => reject(Object.assign(new Error('body aborted'), { name: 'AbortError' })), { once: true });
        bodyStarted();
    })));
    await readingBody;
    app.expire();
    await pending;
    assert.equal(app.elements['workspace'].dataset.status, 'Unavailable');
    assert.match(app.elements['workspace-status'].textContent, /بیش از حد/);
    assert.equal(app.elements['workspace-refresh'].disabled, false);
});

test('a body that resolves after abort is never rendered', async () => {
    const app = setup();
    const pending = app.start();
    let resolveBody;
    let bodyStarted;
    const readingBody = new Promise(resolve => { bodyStarted = resolve; });
    app.requests[0].resolve(response(null, () => new Promise(resolve => { resolveBody = resolve; bodyStarted(); })));
    await readingBody;
    app.expire();
    resolveBody(payload());
    await pending;
    assert.equal(app.elements['workspace'].dataset.status, 'Unavailable');
    assert.equal(app.history.length, 0);
});

test('an old request cannot clear the busy state or overwrite a newer response', async () => {
    const app = setup();
    const first = app.start();
    app.elements['organization-select'].value = 'tenant-b';
    const second = app.elements['organization-select'].dispatch('change');
    await first;
    assert.equal(app.requests[0].options.signal.aborted, true);
    assert.equal(app.elements['workspace'].attributes['aria-busy'], 'true');
    assert.equal(app.elements['workspace-refresh'].disabled, true);
    assert.equal(app.timers.size, 1);
    app.requests[1].resolve(response(payload('tenant-b')));
    await second;
    assert.equal(app.elements['organization-select'].value, 'tenant-b');
    assert.equal(app.elements['workspace-refresh'].disabled, false);
    assert.equal(app.timers.size, 0);
    assert.equal(app.history.length, 1);
});

test('network failure is retryable, is not a successful zero, and clears its deadline', async () => {
    const app = setup();
    const pending = app.start();
    app.requests[0].reject(new Error('offline'));
    await pending;
    assert.equal(app.elements['workspace'].dataset.status, 'Unavailable');
    assert.equal(app.elements['product-count'].textContent, 'دریافت ناموفق');
    assert.equal(app.elements['workspace-refresh'].disabled, false);
    assert.equal(app.timers.size, 0);
});

test('a login HTML redirect is not parsed or displayed as a successful empty catalog', async () => {
    const app = setup();
    const pending = app.start();
    app.requests[0].resolve({ ok: true, headers: { get: () => 'text/html' }, json: () => { throw new Error('must not parse'); } });
    await pending;
    assert.equal(app.elements['workspace'].dataset.status, 'Unavailable');
    assert.equal(app.history.length, 0);
    assert.equal(app.timers.size, 0);
});

test('an expired session retains the server sign-in state without showing old links', async () => {
    const app = setup();
    const pending = app.start();
    app.requests[0].resolve(response({ ...payload(), status: 'SignInRequired', organizations: [], activeOrganizationId: null,
        presentation: { ...payload().presentation, needsSignIn: true, countLabel: 'ورود لازم است' } }));
    await pending;
    assert.equal(app.elements['workspace'].dataset.status, 'SignInRequired');
    assert.equal(app.elements['workspace-login'].hidden, false);
    assert.equal(app.elements['organization-select'].disabled, true);
    assert.equal(app.elements['product-grid'].children.length, 0);
    assert.equal(app.elements['workspace-refresh'].disabled, false);
});

test('workspace refresh retains unrelated URL state', async () => {
    const app = setup({ location: 'https://portal.test/Index?tenantId=tenant-a&view=compact#workspace' });
    const pending = app.start();
    const requestUrl = new URL(app.requests[0].url);
    assert.equal(requestUrl.pathname, '/Index');
    assert.equal(requestUrl.searchParams.get('handler'), 'Workspace');
    app.requests[0].resolve(response(payload()));
    await pending;
    const retainedUrl = new URL(app.history[0]);
    assert.equal(retainedUrl.pathname, '/Index');
    assert.equal(retainedUrl.searchParams.get('view'), 'compact');
    assert.equal(retainedUrl.searchParams.get('tenantId'), 'tenant-a');
    assert.equal(retainedUrl.hash, '#workspace');
});

test('only populated product domains render, with business first', async () => {
    const app = setup();
    const pending = app.start();
    const products = [
        { displayName: 'GitLab', domain: 'زیرساخت' },
        { displayName: 'دبیر', domain: 'کسب‌وکار' },
        { displayName: 'املاک', domain: 'کسب‌وکار' }
    ];
    app.requests[0].resolve(response({ ...payload(), products }));
    await pending;
    const sections = app.elements['product-grid'].children;
    assert.deepEqual(sections.map(section => section.children[0].textContent), ['کسب‌وکار', 'زیرساخت']);
    assert.deepEqual(sections.map(section => section.children[1].children.length), [2, 1]);
    const search = app.elements['product-search'];
    search.value = 'گیت';
    search.dispatch('input');
    assert.equal(app.elements['product-search-status'].hidden, false);
    search.value = 'gitlab';
    search.dispatch('input');
    assert.deepEqual(sections.map(section => section.hidden), [true, false]);
    search.value = '';
    search.dispatch('input');
    assert.deepEqual(sections.map(section => section.hidden), [false, false]);
});

test('unsafe product URLs are text-only and catalog names are rendered as text', async () => {
    const app = setup();
    const pending = app.start();
    const products = ['javascript:alert(1)', 'https://user:password@example.com', 'https://example.com/app'].map((url, index) => ({
        displayName: '<script>product ' + index + '</script>', url
    }));
    app.requests[0].resolve(response({ ...payload(), products }));
    await pending;
    const rendered = app.elements['product-grid'].children[0].children[1].children;
    assert.equal(rendered.length, 3);
    assert.deepEqual(rendered.map(card => card.children.at(-1).tag), ['span', 'span', 'a']);
    assert.equal(rendered[0].children[1].children[0].textContent, products[0].displayName);
    const link = rendered[2].children.at(-1);
    assert.equal(link.href, 'https://example.com/app');
    assert.equal(link.rel, 'noopener noreferrer');
});

test('separate acceptance link is available only on a matching product host', async () => {
    const app = setup();
    const pending = app.start();
    const product = { displayName: 'رویدادها', isStage: true, url: 'https://executive-events.app.fanasacloud.ir/',
        uatUrl: 'https://uat.executive-events.app.fanasacloud.ir/' };
    const products = [product, { ...product, uatUrl: 'https://other.example/' }];
    app.requests[0].resolve(response({ ...payload(), products }));
    await pending;
    const cards = app.elements['product-grid'].children[0].children[1].children;
    assert.equal(cards[0].children.at(-2).href, product.url);
    assert.equal(cards[0].children.at(-1).href, product.uatUrl);
    assert.equal(cards[1].children.at(-1).href, product.url);
});
