// AgentActions.js — click_action, waitForDialogDisappear.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentActions: __agent not found'); return; }

    function waitForDialogDisappear(maxMs) {
        return new Promise(resolve => {
            const start = Date.now();
            function check() {
                const dialogs = Array.from(document.querySelectorAll('.mud-dialog[role="dialog"]'))
                    .filter(el => A.isVisible(el));
                if (dialogs.length === 0) {
                    resolve();
                    return;
                }
                if (Date.now() - start >= maxMs) {
                    resolve();
                    return;
                }
                setTimeout(check, 100);
            }
            setTimeout(check, 200);
        });
    }

    async function clickAction(id) {
        const el = A.resolveElement(id);
        if (!el || !document.contains(el)) {
            return JSON.stringify({ ok: false, error: 'Action id not found: ' + id });
        }
        if (el.disabled || el.classList.contains('mud-disabled')) {
            return JSON.stringify({ ok: false, error: 'Action is disabled: ' + id });
        }
        const label = A.cleanText(el.innerText || el.getAttribute('title') || id);
        const isInsideDialog = !!el.closest('.mud-dialog[role="dialog"]');
        const isSave = A.classifyRisk(label, el.tagName === 'A' ? 'link' : 'button', A.isFormOpen(A.getActiveRoot())) === 'save';
        A.spotlightElement(el);
        el.click();
        if (isInsideDialog && isSave) {
            // After clicking a save button inside a dialog, wait for the dialog to
            // fully disappear (MudBlazor keeps the dialog DOM element during its exit
            // animation; settle alone can miss it).
            await waitForDialogDisappear(4000);
        } else {
            await A.waitForSettle(1500);
        }
        return JSON.stringify({ ok: true, id, clicked: label });
    }

    Object.assign(A, { clickAction });

})();
