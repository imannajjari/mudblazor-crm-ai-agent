// AgentSnapshot.js — screen snapshot, visible text capture, picture capture, screen fingerprint.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentSnapshot: __agent not found'); return; }

    const { elementMap } = A._state;

    // ── getOpenComboOptions ────────────────────────────────────────────────
    function getOpenComboOptions() {
        const popovers = Array.from(document.querySelectorAll('.mud-popover-open'))
            .filter(p => A.isVisible(p) && p.querySelector('.mud-list-item'));
        const options = [];
        popovers.forEach(p => {
            Array.from(p.querySelectorAll('.mud-list-item'))
                .filter(A.isVisible)
                .forEach(item => {
                    options.push({ index: options.length + 1, text: A.cleanText(item.innerText) });
                });
        });
        return options.slice(0, 30);
    }

    // ── detectDeleteBlocker ────────────────────────────────────────────────
    // Scans only page-resident blockers (alerts/dialogs/validation), NOT toasts: a transient
    // toast names no target here, and feeding it into blocksDelete refused later deletes of
    // OTHER records (review M2, 2026-11-30). Post-delete toasts are handled agent-side in
    // UiToolHandlers, where the targetName is known and the blocker is stored per target.
    function detectDeleteBlocker(root) {
        const candidates = Array.from(root.querySelectorAll('.mud-alert, .mud-dialog-content, .mud-error-text'))
            .filter(A.isVisible)
            .map(el => A.cleanText(el.innerText))
            .filter(Boolean);
        const blockerPattern = /\b(in use|cannot delete|cannot be deleted|referenced by|has related)\b|در حال استفاده|قابل حذف نیست|امکان حذف/i;
        const match = candidates.find(t => blockerPattern.test(t));
        return match ? { blocksDelete: true, inUseSummary: match.slice(0, 240) } : { blocksDelete: false, inUseSummary: null };
    }

    // ── collectTabs ────────────────────────────────────────────────────────
    function collectTabs(root, used, knownIds) {
        const tabs = [];
        root.querySelectorAll('.mud-tab').forEach(el => {
            if (!A.isVisible(el)) return;
            const title = A.cleanText(el.innerText);
            const id = knownIds.get(el) || A.claimId('tab_' + (A.slugify(title) || 'tab'), used);
            elementMap.set(id, el);
            tabs.push({
                id,
                title,
                active: el.classList.contains('mud-tab-active'),
                hasError: !!el.querySelector('.mud-error-text'),
                disabled: el.classList.contains('mud-disabled')
            });
        });
        return tabs;
    }

    // ── captureSnapshot ────────────────────────────────────────────────────
    function captureSnapshot(maxRowsParam, includeNavRoutes) {
        elementMap.clear();
        const maxRows = Math.min(50, Math.max(1, Number(maxRowsParam) || 15));
        const used = new Set();
        const dialogs = Array.from(document.querySelectorAll('.mud-dialog[role="dialog"]')).filter(A.isVisible);
        const topDialog = dialogs.length > 0 ? dialogs[dialogs.length - 1] : null;
        const root = topDialog || document.querySelector('.mud-main-content') || document.body;

        const headingEl = (topDialog ? topDialog.querySelector('.mud-dialog-title') : null)
            || root.querySelector('h1, h2, h3, .mud-typography-h3, .mud-typography-h4');

        const tabs = collectTabs(root, used, new Map());

        // Fields (inputs, selects, autocompletes, date pickers)
        const fields = [];
        let fieldIdx = 1;
        root.querySelectorAll('.mud-input-control').forEach(ctrl => {
            if (!A.isVisible(ctrl)) return;
            const input = ctrl.querySelector('input.mud-input-slot, textarea.mud-input-slot');
            if (!input) return;
            const labelEl = ctrl.querySelector('label.mud-input-label');
            const label = A.cleanText(labelEl ? labelEl.innerText : (input.getAttribute('placeholder') || input.getAttribute('aria-label') || ''));
            const fallback = () => 'field_' + (fieldIdx++);
            const id = A.claimId(A.slugify(input.getAttribute('name') || '') || A.slugify(label) || fallback(), used);
            const isSelect = !!ctrl.closest('.mud-select');
            const isAuto = !!ctrl.closest('.mud-autocomplete');
            const isDate = !!ctrl.closest('.mud-picker');
            elementMap.set(id, isSelect ? ctrl.closest('.mud-select') : (isAuto ? ctrl.closest('.mud-autocomplete') : input));
            const kind = isSelect ? 'select' : (isAuto ? 'autocomplete' : (isDate ? 'date' : (input.tagName === 'TEXTAREA' ? 'textarea' : (input.type || 'text'))));
            const isPassword = (input.type || '').toLowerCase() === 'password'
                || A.isSensitiveLabel(label) || A.isSensitiveLabel(input.getAttribute('name') || '') || A.isSensitiveLabel(id);
            fields.push({
                id,
                label: label || id,
                kind,
                value: isPassword ? (input.value ? '(hidden)' : '') : (input.value || ''),
                maxLength: input.maxLength > 0 ? input.maxLength : null,
                required: input.hasAttribute('required') || ctrl.classList.contains('mud-input-required') || input.getAttribute('aria-required') === 'true' || label.includes('*'),
                invalid: ctrl.classList.contains('mud-input-error') || input.getAttribute('aria-invalid') === 'true',
                disabled: (isSelect || isDate) ? (ctrl.classList.contains('mud-disabled') || input.disabled) : (input.disabled || input.readOnly)
            });
        });

        // Checkboxes and Switches
        root.querySelectorAll('.mud-checkbox, .mud-switch').forEach(ctrl => {
            if (!A.isVisible(ctrl)) return;
            const input = ctrl.querySelector('input[type="checkbox"]');
            if (!input) return;
            const label = A.cleanText(ctrl.innerText || input.getAttribute('aria-label') || '');
            const fallback = () => 'field_' + (fieldIdx++);
            const id = A.claimId(A.slugify(input.getAttribute('name') || '') || A.slugify(label) || fallback(), used);
            elementMap.set(id, input);
            fields.push({
                id,
                label: label || id,
                kind: 'checkbox',
                value: input.checked ? 'true' : 'false',
                maxLength: null,
                required: input.hasAttribute('required') || input.getAttribute('aria-required') === 'true',
                invalid: false,
                disabled: input.disabled || ctrl.classList.contains('mud-disabled')
            });
        });

        // File inputs (exclude panel's own hidden attachment input)
        const fileInputs = [];
        let fileIdx = 1;
        root.querySelectorAll('input[type="file"]').forEach(input => {
            if (A.isExcluded(input)) return;
            const labelEl = input.id ? root.querySelector(`label[for="${input.id}"]`) : null;
            const label = A.cleanText((labelEl ? labelEl.innerText : '') || input.getAttribute('aria-label') || input.getAttribute('name') || input.id || 'File');
            const id = A.claimId('file_' + (A.slugify(label) || 'input' + (fileIdx++)), used);
            elementMap.set(id, input);
            fileInputs.push({
                id,
                label,
                accept: input.getAttribute('accept') || '',
                multiple: !!input.multiple,
                disabled: !!input.disabled
            });
        });

        // Grids
        const grids = [];
        let gridIdx = 1;
        root.querySelectorAll('.mud-table-root').forEach(table => {
            if (!A.isVisible(table)) return;
            const container = table.closest('.mud-table') || table.parentElement;
            const headers = Array.from(table.querySelectorAll('thead th'))
                .map(th => A.cleanText(th.innerText))
                .filter(Boolean);

            const sensitiveCol = headers.map(h => A.isSensitiveLabel(h));
            const allRows = Array.from(table.querySelectorAll('tbody tr'));
            const rows = allRows.slice(0, maxRows).map((tr, rIdx) => {
                const rawCells = Array.from(tr.querySelectorAll('td')).map(td => A.cleanText(td.innerText));
                const cells = rawCells.map((c, cIdx) => sensitiveCol[cIdx] && c ? '***' : c);
                const key = A.slugify(rawCells.find(Boolean) || '', 30) || 'r' + (rIdx + 1);
                const rowId = A.claimId('g' + gridIdx + '_' + key, used);
                elementMap.set(rowId, tr);
                return { rowId, cells };
            });

            // The first caption is the 'Rows per page' label; the range and total ('1-3 of 3') is the last one.
            const captions = container ? Array.from(container.querySelectorAll('.mud-table-pagination-caption')) : [];
            const footerEl = captions.length ? captions[captions.length - 1] : null;
            grids.push({
                id: 'g' + (gridIdx++),
                headers,
                rows,
                rowsShown: rows.length,
                rowsCut: allRows.length > maxRows,
                footerCount: footerEl ? A.cleanText(footerEl.innerText) : null
            });
        });

        // Actions
        const actions = [];
        const formOpen = A.isFormOpen(root);
        root.querySelectorAll('button, a.mud-button-root').forEach(btn => {
            if (!A.isVisible(btn)) return;
            if (btn.closest('.mud-tab')) return;
            const text = A.cleanText(btn.innerText || btn.getAttribute('title') || btn.getAttribute('aria-label') || '');
            if (!text) return;
            const prefix = btn.tagName === 'A' ? 'link_' : 'btn_';
            const id = A.claimId((btn.id || '').trim() || prefix + (A.slugify(text) || 'action'), used);
            elementMap.set(id, btn);
            actions.push({
                id,
                text,
                kind: btn.tagName === 'A' ? 'link' : 'button',
                risk: A.classifyRisk(text, btn.tagName === 'A' ? 'link' : 'button', formOpen),
                disabled: btn.disabled || btn.classList.contains('mud-disabled')
            });
        });

        // Open combo options (if any popover is open)
        const lookupOptions = getOpenComboOptions();

        // Errors & Toasts
        const errors = Array.from(root.querySelectorAll('.mud-input-error .mud-input-helper-text, .validation-message'))
            .filter(A.isVisible)
            .map(el => A.cleanText(el.innerText))
            .filter(Boolean);

        const toasts = Array.from(document.querySelectorAll('.mud-snackbar .mud-snackbar-content-message'))
            .filter(A.isVisible)
            .map(el => A.cleanText(el.innerText))
            .filter(Boolean);

        const blocker = detectDeleteBlocker(root);

        return JSON.stringify({
            url: A.sanitizeUrl(window.location.href),
            title: A.cleanText(headingEl ? headingEl.innerText : document.title),
            inDialog: !!topDialog,
            dialogText: topDialog ? A.cleanText(topDialog.querySelector('.mud-dialog-content')?.innerText || '') : '',
            blocksDelete: blocker.blocksDelete,
            inUseSummary: blocker.inUseSummary,
            tabs,
            fields: fields.slice(0, 40),
            fileInputs: fileInputs.slice(0, 10),
            grids,
            actions: actions.slice(0, 40),
            lookupOptions,
            errors,
            toasts,
            viewportWidth: window.innerWidth,
            ...(includeNavRoutes ? { navRoutes: getNavRouteList() } : {})
        });
    }

    // ── getToastTexts ──────────────────────────────────────────────────────
    // Cheap visible-snackbar probe: UiToolHandlers polls this after a destructive click
    // instead of waiting a fixed beat, so a slow API response is still seen (review N3).
    // Must return a JSON STRING: every driver fn reached through InvokeDriverStringAsync is
    // deserialized as string, so a raw array would throw (review M1-new, 2026-11-30).
    function getToastTexts() {
        return JSON.stringify(
            Array.from(document.querySelectorAll('.mud-snackbar .mud-snackbar-content-message'))
                .filter(A.isVisible)
                .map(el => A.cleanText(el.innerText))
                .filter(Boolean));
    }

    // ── captureVisibleText ────────────────────────────────────────────────
    function captureVisibleText() {
        const root = A.getActiveRoot();
        const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
            acceptNode(node) {
                const parent = node.parentElement;
                if (!parent || !node.nodeValue || !node.nodeValue.trim()) return NodeFilter.FILTER_REJECT;
                if (parent.closest('[data-agent-panel="true"], script, style, noscript')) return NodeFilter.FILTER_REJECT;
                if (!A.isVisible(parent)) return NodeFilter.FILTER_REJECT;
                return NodeFilter.FILTER_ACCEPT;
            }
        });
        const chunks = [];
        let total = 0;
        let n;
        const sensColCache = new WeakMap();
        const sensitiveCell = (td) => {
            const table = td.closest('table');
            const tr = td.parentElement;
            if (!table || !tr) return false;
            let flags = sensColCache.get(table);
            if (!flags) {
                flags = Array.from(table.querySelectorAll('thead th')).map(th => A.isSensitiveLabel(A.cleanText(th.innerText)));
                sensColCache.set(table, flags);
            }
            return flags[Array.prototype.indexOf.call(tr.children, td)] === true;
        };
        while ((n = walker.nextNode())) {
            const s = A.cleanText(n.nodeValue);
            if (!s) continue;
            const td = n.parentElement.closest('td');
            chunks.push(td && sensitiveCell(td) ? '***' : s);
            total += s.length + 1;
            if (total >= 30000) break;
        }
        return chunks.join('\n').slice(0, 30000);
    }

    // ── getNavRouteList ───────────────────────────────────────────────────
    function getNavRouteList() {
        const blockedPrefixes = ['/logout', '/account', '/login', '/register', '/user', '/auditlog', '/import', '/emailtemplate'];
        const links = Array.from(document.querySelectorAll('.mud-navmenu a.mud-nav-link, a.mud-nav-link'));
        const seen = new Set();
        const routes = [];
        links.forEach(a => {
            const href = a.getAttribute('href');
            const text = A.cleanText(a.textContent || a.innerText);
            if (!href || href.startsWith('http') || href === '#') return;
            const normHref = href.startsWith('/') ? href : '/' + href;
            const low = normHref.split('?')[0].split('#')[0].replace(/\/+$/, '').toLowerCase() || '/';
            if (blockedPrefixes.some(p => low === p || low.startsWith(p + '/'))) return;
            const key = normHref + '|' + text;
            if (seen.has(key)) return;
            seen.add(key);
            routes.push({ href: normHref, text });
        });
        return routes;
    }

    function getNavRoutes() {
        return JSON.stringify(getNavRouteList());
    }

    // ── capturePicture ────────────────────────────────────────────────────
    function capturePicture() {
        try {
            const root = A.getActiveRoot();
            const rect = root.getBoundingClientRect();
            const w = Math.min(1024, Math.max(200, Math.round(rect.width)));
            const h = Math.min(768, Math.max(200, Math.round(rect.height)));
            const clone = root.cloneNode(true);
            clone.querySelectorAll('[data-agent-panel="true"], script, style, input[type="password"]').forEach(el => el.remove());
            clone.querySelectorAll('.mud-input-control').forEach(ctrl => {
                const lbl = A.cleanText(ctrl.querySelector('label')?.innerText || '');
                if (A.isSensitiveLabel(lbl)) {
                    ctrl.querySelectorAll('input, textarea').forEach(inp => inp.remove());
                }
            });
            clone.querySelectorAll('table').forEach(table => {
                const ths = table.querySelectorAll('thead th');
                table.querySelectorAll('tbody tr').forEach(tr => {
                    Array.from(tr.children).forEach((td, i) => {
                        if (i < ths.length && A.isSensitiveLabel(A.cleanText(ths[i].innerText))) td.textContent = '***';
                    });
                });
            });
            const serialized = new XMLSerializer().serializeToString(clone);
            const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}"><foreignObject width="100%" height="100%">${serialized}</foreignObject></svg>`;
            const img = new Image();
            return new Promise(resolve => {
                const timer = setTimeout(() => resolve(''), 1200);
                img.onload = () => {
                    clearTimeout(timer);
                    try {
                        const canvas = document.createElement('canvas');
                        canvas.width = w;
                        canvas.height = h;
                        const ctx = canvas.getContext('2d');
                        ctx.fillStyle = '#ffffff';
                        ctx.fillRect(0, 0, w, h);
                        ctx.drawImage(img, 0, 0);
                        const dataUrl = canvas.toDataURL('image/png');
                        resolve(dataUrl.replace(/^data:image\/png;base64,/, ''));
                    } catch { resolve(''); }
                };
                img.onerror = () => { clearTimeout(timer); resolve(''); };
                img.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg);
            });
        } catch { return Promise.resolve(''); }
    }

    // ── screenFingerprint ──────────────────────────────────────────────────
    function screenFingerprint() {
        try {
            const dialogs = Array.from(document.querySelectorAll('.mud-dialog[role="dialog"]')).filter(A.isVisible);
            const topDialog = dialogs.length > 0 ? dialogs[dialogs.length - 1] : null;
            const scope = topDialog || document.querySelector('.mud-main-content') || document.body;
            const titleEl = (topDialog && topDialog.querySelector('.mud-dialog-title'))
                || document.querySelector('h1, h2, h3, .mud-typography-h3, .mud-typography-h4');
            const title = A.cleanText(titleEl ? titleEl.innerText : '');
            const parts = [];
            scope.querySelectorAll('input, select, textarea').forEach(el => {
                if (el.closest('[data-agent-panel], .agent-panel')) return;
                const id = (el.id || el.name || el.getAttribute('aria-label') || '').trim();
                if (!id) return;
                const type = (el.type || '').toLowerCase();
                let v;
                if (type === 'checkbox') v = String(!!el.checked);
                else if (type === 'password' || A.isSensitiveLabel(id)) v = '';
                else v = String(el.value || '').slice(0, 32);
                parts.push(id + '=' + v);
            });
            // Grid content identity: pagination or data changes must move the fingerprint
            // even when no input changed (otherwise legit "next page" loops get blocked).
            scope.querySelectorAll('table').forEach((table, tIdx) => {
                if (tIdx >= 2 || !A.isVisible(table)) return;
                Array.from(table.querySelectorAll('tbody tr')).slice(0, 6).forEach((tr, rIdx) => {
                    const first = Array.from(tr.querySelectorAll('td')).map(td => A.cleanText(td.innerText)).find(Boolean) || '';
                    parts.push('r' + tIdx + '_' + rIdx + '=' + first.slice(0, 32));
                });
            });
            const head = A.djb2((topDialog ? 'd:' : 'p:') + (window.location.pathname || '') + '|' + title).toString(36);
            const body = A.djb2(parts.join('&')).toString(36);
            return head + ':' + body;
        } catch { return 'fp:na'; }
    }

    Object.assign(A, {
        captureSnapshot,
        captureVisibleText,
        capturePicture,
        getToastTexts,
        screenFingerprint,
        getNavRouteList,
        getNavRoutes,
        getOpenComboOptions,
        collectTabs,
    });

})();
