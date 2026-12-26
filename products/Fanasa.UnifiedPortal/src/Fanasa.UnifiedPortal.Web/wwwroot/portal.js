(() => {
    const panel = document.getElementById('workspace');
    const form = document.getElementById('organization-form');
    if (!form) return;
    const select = document.getElementById('organization-select');
    const submit = document.getElementById('organization-submit');
    const refresh = document.getElementById('workspace-refresh');
    const status = document.getElementById('workspace-status');
    const grid = document.getElementById('product-grid');
    const empty = document.getElementById('workspace-empty');
    const emptyTitle = document.getElementById('empty-title');
    const emptyDescription = document.getElementById('empty-description');
    const productCount = document.getElementById('product-count');
    const login = document.getElementById('workspace-login');
    // With a single organisation the page shows plain context instead of a dropdown.
    const contextName = document.getElementById('organization-context-name');
    const productSearch = document.getElementById('product-search');
    const productSearchControls = document.getElementById('product-search-controls');
    const productSearchStatus = document.getElementById('product-search-status');
    const normalizeProductName = value => value.toLocaleLowerCase('fa').replace(/[يى]/g, 'ی').replace(/ك/g, 'ک').replace(/[\s\u200c]+/g, '');
    const filterProducts = () => {
        if (!productSearch || !productSearchControls || !productSearchStatus) return;
        const cards = [...grid.querySelectorAll('.product-card')];
        const query = normalizeProductName(productSearch.value);
        for (const card of cards) {
            const name = card.querySelector('h3')?.textContent || '';
            card.hidden = !normalizeProductName(name).includes(query);
        }
        for (const section of grid.querySelectorAll('.product-domain')) {
            section.hidden = !section.querySelector('.product-card:not([hidden])');
        }
        productSearchControls.hidden = cards.length === 0;
        productSearchStatus.hidden = cards.length === 0 || cards.some(card => !card.hidden);
    };
    productSearch?.addEventListener('input', filterProducts);
    let requestId = 0;
    let controller;
    // Three sequential server calls can each take 15 seconds. Bound the whole
    // browser request (including its body) without cutting off a normal server timeout.
    const workspaceTimeoutMs = 50000;
    const abortable = (operation, signal) => new Promise((resolve, reject) => {
        const aborted = () => reject(new Error('workspace-aborted'));
        const cleanup = () => signal.removeEventListener('abort', aborted);
        Promise.resolve(operation).then(value => {
            cleanup();
            if (signal.aborted) aborted(); else resolve(value);
        }, error => { cleanup(); reject(error); });
        if (signal.aborted) aborted();
        else signal.addEventListener('abort', aborted, { once: true });
    });
    const textElement = (tag, className, text) => {
        const element = document.createElement(tag);
        element.className = className;
        element.textContent = text;
        return element;
    };
    const safeUrl = value => {
        try {
            const url = new URL(value);
            return ['http:', 'https:'].includes(url.protocol) && !url.username && !url.password ? url.href : null;
        } catch { return null; }
    };
    const centerMarkAsset = value => {
        let key = String(value ?? '');
        if (key.startsWith('fanasa.')) key = key.slice('fanasa.'.length);
        if (key === 'cloud') key = 'fanasa-cloud';
        return /^[a-z0-9-]+$/.test(key) ? key : null;
    };
    const render = data => {
        globalThis.FanasaPortalNavigation?.setOrganization(data.status === 'Ready' ? data.activeOrganizationId : null);
        if (select) {
            select.replaceChildren(new Option(data.presentation.organizationPlaceholder, ''));
            data.organizations.forEach(organization => select.add(new Option(organization.name, organization.id, false, organization.id === data.activeOrganizationId)));
        } else if (contextName) {
            contextName.textContent = data.activeOrganizationName || data.presentation.organizationPlaceholder;
        }
        grid.replaceChildren();
        const domains = new Map();
        for (const product of data.products) {
            const domain = product.domain || 'کسب‌وکار';
            if (!domains.has(domain)) domains.set(domain, []);
            domains.get(domain).push(product);
        }
        for (const [domain, products] of [...domains].sort(([a], [b]) => Number(a === 'زیرساخت') - Number(b === 'زیرساخت'))) {
            const section = textElement('section', 'product-domain', '');
            const cards = textElement('div', 'product-grid', '');
            section.append(textElement('h2', '', domain), cards);
            grid.append(section);
            for (const product of products) {
                const card = textElement('article', 'product-card', '');
                const mark = textElement('span', 'product-mark', '');
                mark.setAttribute('aria-hidden', 'true');
                const asset = centerMarkAsset(product.center);
                if (asset) {
                    const image = document.createElement('img');
                    image.src = '/brand/center-' + asset + '-mark-color.svg';
                    image.alt = '';
                    image.width = 36;
                    image.height = 36;
                    image.loading = 'lazy';
                    mark.append(image);
                } else mark.textContent = '◈';
                card.append(mark);
                const details = textElement('div', 'product-details', '');
                details.append(textElement('h3', '', product.displayName));
                card.append(details);
                const url = safeUrl(product.url);
                if (url) {
                    const action = product.isStage ? 'ورود به Stage' : 'ورود به سامانه';
                    const link = textElement('a', 'product-open', action + ' ↗');
                    link.href = url;
                    link.target = '_blank';
                    link.rel = 'noopener noreferrer';
                    link.setAttribute('aria-label', 'ورود به ' + product.displayName);
                    card.append(link);
                    const uat = safeUrl(product.uatUrl);
                    if (uat && uat.startsWith('https://') && new URL(uat).hostname === 'uat.' + new URL(url).hostname) {
                        const acceptance = textElement('a', 'product-open product-uat', 'UAT ↗');
                        acceptance.href = uat;
                        acceptance.target = '_blank';
                        acceptance.rel = 'noopener noreferrer';
                        acceptance.setAttribute('aria-label', 'ورود به محیط پذیرش ' + product.displayName);
                        card.append(acceptance);
                    }
                } else card.append(textElement('span', 'unavailable-link', 'در دسترس نیست'));
                cards.append(card);
            }
        }
        panel.dataset.status = data.status;
        status.textContent = data.message;
        status.classList.toggle('is-error', ['NotConfigured', 'Forbidden', 'Unavailable'].includes(data.status));
        empty.hidden = data.products.length > 0;
        grid.hidden = data.products.length === 0;
        emptyTitle.textContent = data.presentation.emptyTitle;
        emptyDescription.textContent = '';
        filterProducts();
        login.hidden = !data.presentation.needsSignIn;
        productCount.textContent = data.presentation.countLabel;
        const url = new URL(location.href);
        if (data.activeOrganizationId) url.searchParams.set('tenantId', data.activeOrganizationId);
        else url.searchParams.delete('tenantId');
        history.replaceState(null, '', url);
    };
    const load = async () => {
        const id = ++requestId;
        controller?.abort();
        controller = new AbortController();
        const requestController = controller;
        let timedOut = false;
        const timeout = setTimeout(() => {
            timedOut = true;
            requestController.abort();
        }, workspaceTimeoutMs);
        const requested = select ? select.value : (new URL(location.href).searchParams.get('tenantId') || '');
        globalThis.FanasaPortalNavigation?.setOrganization(null);
        panel.setAttribute('aria-busy', 'true');
        refresh.disabled = true;
        if (select) submit.disabled = select.disabled = true;
        status.textContent = 'در حال دریافت سازمان‌ها و سامانه‌ها…';
        status.classList.remove('is-error');
        // Clear the old tenant's links immediately; never show stale access after a switch.
        grid.replaceChildren();
        if (productSearch) productSearch.value = '';
        filterProducts();
        grid.hidden = true;
        empty.hidden = true;
        productCount.textContent = 'در حال دریافت…';
        try {
            const url = new URL(location.pathname, location.origin);
            url.searchParams.set('handler', 'Workspace');
            if (requested) url.searchParams.set('tenantId', requested);
            const response = await abortable(fetch(url, { credentials: 'same-origin', cache: 'no-store', signal: requestController.signal }), requestController.signal);
            if (!response.ok || !response.headers.get('content-type')?.includes('application/json')) throw new Error('workspace');
            const data = await abortable(response.json(), requestController.signal);
            if (requestController.signal.aborted) throw new Error('workspace-aborted');
            if (id === requestId) render(data);
        } catch (error) {
            if (id !== requestId) return;
            status.textContent = timedOut ? 'دریافت اطلاعات بیش از حد طول کشید. دوباره تلاش کنید.' : 'ارتباط برقرار نشد. دوباره تلاش کنید.';
            panel.dataset.status = 'Unavailable';
            status.classList.add('is-error');
            empty.hidden = false;
            emptyTitle.textContent = 'اطلاعات فضای کار دریافت نشد';
            emptyDescription.textContent = 'با تازه‌سازی فهرست دوباره تلاش کنید.';
            login.hidden = true;
            productCount.textContent = 'دریافت ناموفق';
        } finally {
            clearTimeout(timeout);
            if (id === requestId) {
                panel.removeAttribute('aria-busy');
                refresh.disabled = false;
                if (select) {
                    select.disabled = select.options.length <= 1;
                    submit.disabled = select.disabled;
                }
            }
        }
    };
    form.addEventListener('submit', event => { event.preventDefault(); load(); });
    if (select) select.addEventListener('change', load);
    refresh.addEventListener('click', load);
    filterProducts();
})();
