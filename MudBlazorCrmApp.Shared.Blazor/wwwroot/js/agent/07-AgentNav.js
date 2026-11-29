// AgentNav.js — navigation, menus, search settings.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentNav: __agent not found'); return; }

    function scanMenus() {
        const routes = A.getNavRouteList();
        const groups = Array.from(document.querySelectorAll('.mud-nav-group button.mud-nav-link, .mud-nav-group-header'))
            .map(el => A.cleanText(el.innerText))
            .filter(Boolean);
        return JSON.stringify({ ok: true, routes, groups, openMenuItems: A.getOpenComboOptions() });
    }

    function scanContextMenu() {
        const items = A.getOpenComboOptions();
        return JSON.stringify({ ok: items.length > 0, items });
    }

    function searchSettings(query) {
        const q = A.cleanText(String(query || '')).toLowerCase();
        if (!q) return JSON.stringify({ ok: false, error: 'Search query is required.' });
        const root = A.getActiveRoot();
        const routes = A.getNavRouteList().filter(r =>
            r.text.toLowerCase().includes(q) || r.href.toLowerCase().includes(q));
        const tabs = Array.from(root.querySelectorAll('.mud-tab')).filter(A.isVisible)
            .map(t => A.cleanText(t.innerText)).filter(t => t.toLowerCase().includes(q));
        const labels = Array.from(root.querySelectorAll('.mud-input-label, button, a.mud-button-root')).filter(A.isVisible)
            .map(el => A.cleanText(el.innerText || el.getAttribute('aria-label') || ''))
            .filter(t => t && t.toLowerCase().includes(q));
        return JSON.stringify({ ok: true, query, routes: routes.slice(0, 15), tabs, elements: [...new Set(labels)].slice(0, 20) });
    }

    Object.assign(A, { scanMenus, scanContextMenu, searchSettings });

})();
