// AgentGrid.js — grid, tab, tree, sort operations.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentGrid: __agent not found'); return; }

    async function selectTab(id) {
        const el = A.resolveElement(id);
        if (!el || !document.contains(el)) {
            return JSON.stringify({ ok: false, error: 'Tab id not found in current view: ' + id });
        }
        A.spotlightElement(el);
        el.click();
        await A.waitForSettle(600);
        return JSON.stringify({ ok: true, id });
    }

    async function selectGridRow(rowId) {
        const el = A.resolveElement(rowId);
        if (!el || !document.contains(el)) {
            return JSON.stringify({ ok: false, error: 'Grid row id not found: ' + rowId });
        }
        A.spotlightElement(el);
        el.click();
        await A.waitForSettle(400);
        return JSON.stringify({ ok: true, rowId });
    }

    function readGridHeaders(find) {
        const root = A.getActiveRoot();
        const tables = Array.from(root.querySelectorAll('.mud-table-root')).filter(A.isVisible);
        const headers = tables.flatMap(t => Array.from(t.querySelectorAll('thead th')).map(th => A.cleanText(th.innerText)).filter(Boolean));
        if (find) {
            const q = String(find).toLowerCase();
            const matches = headers.filter(h => h.toLowerCase().includes(q));
            return JSON.stringify({ ok: true, find, found: matches.length > 0, matches, headers });
        }
        return JSON.stringify({ ok: true, headers });
    }

    async function sortGrid(column, direction) {
        const root = A.getActiveRoot();
        const q = A.cleanText(column).toLowerCase();
        if (!q) return JSON.stringify({ ok: false, error: 'Column name is required.' });
        const ths = Array.from(root.querySelectorAll('.mud-table-root thead th')).filter(A.isVisible);
        const target = ths.find(th => A.cleanText(th.innerText).toLowerCase() === q)
            || ths.find(th => A.cleanText(th.innerText).toLowerCase().includes(q));
        if (!target) return JSON.stringify({ ok: false, error: 'Column not found: ' + column });

        const clickTarget = target.querySelector('.mud-table-sort-label') || target;
        A.spotlightElement(clickTarget);
        const expected = direction ? (String(direction).toLowerCase() === 'desc' ? 'descending' : 'ascending') : null;
        const maxClicks = expected ? 3 : 1;
        for (let i = 0; i < maxClicks; i++) {
            clickTarget.click();
            await A.waitForSettle(500);
            const current = (target.getAttribute('aria-sort') || '').toLowerCase();
            if (!expected || current === expected) {
                return JSON.stringify({ ok: true, column: A.cleanText(target.innerText), direction: current || 'toggled' });
            }
        }
        return JSON.stringify({ ok: false, error: 'Failed to reach requested sort direction: ' + direction });
    }

    async function scrollGrid(direction) {
        const root = A.getActiveRoot();
        const container = Array.from(root.querySelectorAll('.mud-table-container')).find(A.isVisible)
            || Array.from(root.querySelectorAll('.mud-table-root')).find(A.isVisible)?.parentElement;
        if (!container) return JSON.stringify({ ok: false, error: 'No visible grid container found.' });

        const step = Math.max(200, container.clientHeight * 0.8);
        if (direction === 'top') container.scrollTop = 0;
        else if (direction === 'bottom') container.scrollTop = container.scrollHeight;
        else if (direction === 'up') container.scrollTop = Math.max(0, container.scrollTop - step);
        else container.scrollTop = Math.min(container.scrollHeight, container.scrollTop + step);

        await A.waitForSettle(250);
        return JSON.stringify({ ok: true, direction, scrollTop: container.scrollTop, scrollHeight: container.scrollHeight });
    }

    async function selectTreeNode(label) {
        const q = A.cleanText(String(label || '')).toLowerCase();
        if (!q) return JSON.stringify({ ok: false, error: 'Tree node label is required.' });
        const root = A.getActiveRoot();
        const contents = Array.from(root.querySelectorAll('.mud-treeview-item-content')).filter(A.isVisible);
        const nodes = contents.length > 0 ? contents : Array.from(root.querySelectorAll('.mud-treeview-item')).filter(A.isVisible);
        const match = nodes.find(n => A.cleanText(n.innerText).toLowerCase() === q)
            || nodes.find(n => A.cleanText(n.innerText).toLowerCase().includes(q));
        if (!match) return JSON.stringify({ ok: false, error: 'Tree node not found: ' + label });
        A.spotlightElement(match);
        match.click();
        await A.waitForSettle(400);
        return JSON.stringify({ ok: true, selected: A.cleanText(match.innerText) });
    }

    function scanTabs() {
        const { elementMap } = A._state;
        const knownIds = new Map([...elementMap].map(([id, el]) => [el, id]));
        // Re-use collectTabs from snapshot module
        const tabs = A.collectTabs(A.getActiveRoot(), new Set(elementMap.keys()), knownIds);
        return JSON.stringify({ ok: true, tabs });
    }

    Object.assign(A, { selectTab, selectGridRow, readGridHeaders, sortGrid, scrollGrid, selectTreeNode, scanTabs });

})();
