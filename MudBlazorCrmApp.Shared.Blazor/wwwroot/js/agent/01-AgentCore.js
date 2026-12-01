// AgentCore.js — shared state and utility functions used by every other module.
// Deliberate side effect: window.fetch is wrapped once to count in-flight requests, which is how
// waitForSettle knows the page has calmed down after a click (no request in flight, no spinner, no DOM change for a quiet window).
// A MutationObserver is also installed once for that quiet-window check.

(function () {
    "use strict";

    // ── Shared mutable state ──────────────────────────────────────────────
    const state = {
        elementMap: new Map(),
        activeRequests: 0,
        lastSavedFilters: [],
        activeRecognition: null,
        voiceGeneration: 0,
        lastMutationAt: Date.now(),
    };

    // Hook fetch once to track in-flight HTTP requests for save settle
    if (!window.__crmAgentFetchHooked) {
        window.__crmAgentFetchHooked = true;
        const origFetch = window.fetch;
        window.fetch = function () {
            state.activeRequests++;
            try {
                return origFetch.apply(this, arguments).finally(() => {
                    state.activeRequests = Math.max(0, state.activeRequests - 1);
                });
            } catch (e) {
                state.activeRequests = Math.max(0, state.activeRequests - 1);
                throw e;
            }
        };
    }

    // ── Helpers ───────────────────────────────────────────────────────────
    function isExcluded(el) {
        return !!(el && el.closest && el.closest('[data-agent-panel="true"]'));
    }

    function isVisible(el) {
        if (!el || isExcluded(el)) return false;
        const style = window.getComputedStyle(el);
        if (style.display === 'none' || style.visibility === 'hidden' || style.opacity === '0') return false;
        const rect = el.getBoundingClientRect();
        return rect.width > 0 && rect.height > 0;
    }

    function cleanText(text) {
        return (text || '').replace(/\s+/g, ' ').trim();
    }

    // Semantic ids: derived from what the user sees, so a re-render keeps the same id
    // for the same control instead of shifting every positional f1/a1 after it.
    function slugify(text, max) {
        const s = cleanText(text).replace(/\u200c/g, '').toLowerCase()
            .replace(/[^\p{L}\p{N}]+/gu, '_')
            .replace(/^_+|_+$/g, '');
        return s.slice(0, max || 40).replace(/_+$/, '');
    }

    function claimId(base, used) {
        let id = base;
        for (let n = 2; used.has(id); n++) id = base + '_' + n;
        used.add(id);
        return id;
    }

    // The map is rebuilt by every snapshot, so an id in it is the one the model was shown.
    // A Persian label keeps its half-spaces (ZWNJ) and spaces in the id the model sees, but the model
    // often writes the id again without them; the second lookup ignores those characters.
    const idKey = s => String(s).replace(/[\u200c\s_]/g, '').toLowerCase();
    function resolveElement(id) {
        let el = state.elementMap.get(id);
        if (!el) {
            const key = idKey(id);
            const matches = [];
            for (const [shown, candidate] of state.elementMap) {
                if (idKey(shown) === key) matches.push(candidate);
            }
            if (matches.length === 1) el = matches[0];
        }
        return el && document.contains(el) ? el : null;
    }

    function getActiveRoot() {
        const dialogs = Array.from(document.querySelectorAll('.mud-dialog[role="dialog"]')).filter(isVisible);
        return (dialogs.length > 0 ? dialogs[dialogs.length - 1] : null)
            || document.querySelector('.mud-main-content')
            || document.body;
    }

    function sanitizeUrl(rawUrl) {
        try {
            const u = new URL(rawUrl, window.location.origin);
            const masked = new URLSearchParams();
            for (const [k, v] of u.searchParams.entries()) {
                masked.append(k, /^(token|code|secret|password|key|auth)$/i.test(k) ? '***' : v);
            }
            const qs = masked.toString();
            return u.pathname + (qs ? '?' + qs : '');
        } catch {
            return window.location.pathname;
        }
    }

    // A page is settled when nothing is in flight and the DOM has had no child or text change for a short quiet window.
    // Mutations inside the agent panel and attribute-only changes (animations, focus rings) do not count.
    if (!window.__crmAgentMutationHooked && typeof MutationObserver === 'function') {
        window.__crmAgentMutationHooked = true;
        new MutationObserver(records => {
            for (const r of records) {
                const el = r.target.nodeType === 1 ? r.target : r.target.parentElement;
                if (el && !isExcluded(el)) { state.lastMutationAt = Date.now(); return; }
            }
        }).observe(document.documentElement, { childList: true, subtree: true, characterData: true });
    }

    const QUIET_MS = 200;

    function waitForSettle(maxMs) {
        const limit = maxMs || 1500;
        return new Promise(resolve => {
            const start = Date.now();
            function check() {
                const busy = state.activeRequests > 0
                    || Array.from(document.querySelectorAll('.mud-progress-linear, .mud-progress-circular'))
                        .some(el => !isExcluded(el) && isVisible(el));
                if (!busy && Date.now() - start >= 250 && Date.now() - state.lastMutationAt >= QUIET_MS) {
                    resolve();
                    return;
                }
                if (Date.now() - start >= limit) {
                    resolve();
                    return;
                }
                setTimeout(check, 100);
            }
            setTimeout(check, 150);
        });
    }

    function djb2(s) {
        let h = 5381;
        for (let i = 0; i < s.length; i++) h = (((h << 5) + h) + s.charCodeAt(i)) | 0;
        return h >>> 0;
    }

    function setNativeInputValue(input, strVal) {
        const nativeSetter = Object.getOwnPropertyDescriptor(
            input.tagName === 'TEXTAREA' ? window.HTMLTextAreaElement.prototype : window.HTMLInputElement.prototype,
            'value'
        )?.set;
        if (nativeSetter) nativeSetter.call(input, strVal);
        else input.value = strVal;
        input.dispatchEvent(new InputEvent('input', { bubbles: true, data: strVal }));
        input.dispatchEvent(new Event('change', { bubbles: true }));
    }

    // ── Expose via __agent ────────────────────────────────────────────────
    window.__agent = window.__agent || {};
    Object.assign(window.__agent, {
        // state (mutable shared state — accessed by reference)
        _state: state,
        // pure / utility
        isExcluded,
        isVisible,
        cleanText,
        slugify,
        claimId,
        resolveElement,
        getActiveRoot,
        sanitizeUrl,
        waitForSettle,
        djb2,
        setNativeInputValue,
    });

})();
