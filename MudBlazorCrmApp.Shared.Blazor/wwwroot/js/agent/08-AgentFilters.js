// AgentFilters.js — clear / restore filters.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentFilters: __agent not found'); return; }

    const { lastSavedFilters } = A._state;

    async function clearFilters() {
        const root = A.getActiveRoot();
        const inputs = Array.from(root.querySelectorAll('.mud-table-toolbar input, .mud-table-filter input, thead input'))
            .filter(el => A.isVisible(el) && !el.disabled && !el.readOnly && (el.value || '').length > 0);
        const saved = inputs.map(el => ({ el, value: el.value }));
        if (saved.length > 0) {
            lastSavedFilters.length = 0;
            saved.forEach(s => lastSavedFilters.push(s));
        }
        let cleared = 0;
        let succeeded = false;
        try {
            for (const { el } of saved) {
                A.setNativeInputValue(el, '');
                cleared++;
            }
            if (cleared > 0) await A.waitForSettle(600);
            succeeded = true;
            return JSON.stringify({ ok: true, cleared, canRestore: saved.length > 0 });
        } catch (err) {
            return JSON.stringify({ ok: false, error: err?.message || 'Failed to clear filters.' });
        } finally {
            if (!succeeded) {
                for (const { el, value } of saved) {
                    if (document.contains(el)) A.setNativeInputValue(el, value);
                }
            }
        }
    }

    async function restoreFilters() {
        let restored = 0;
        for (const { el, value } of lastSavedFilters) {
            if (document.contains(el) && !el.disabled) {
                A.setNativeInputValue(el, value);
                restored++;
            }
        }
        lastSavedFilters.length = 0; // consumed
        if (restored > 0) await A.waitForSettle(600);
        return JSON.stringify({ ok: true, restored });
    }

    Object.assign(A, { clearFilters, restoreFilters });

})();
