// AgentState.js — localStorage panel state.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentState: __agent not found'); return; }

    function savePanelState(key, value) {
        // Merge instead of replace: dock sizes (dockW/dockH) are persisted from JS
        // drag handlers and must survive Blazor saves that only send open/mode/draft/dock.
        try {
            let merged = String(value);
            try {
                const old = JSON.parse(localStorage.getItem(String(key)) || '{}');
                merged = JSON.stringify(Object.assign(old, JSON.parse(String(value))));
            } catch { /* non-JSON payload: store as-is */ }
            localStorage.setItem(String(key), merged);
        } catch { /* storage quota/disabled */ }
    }

    function mergePanelState(key, patch) {
        try {
            const cur = JSON.parse(localStorage.getItem(String(key)) || '{}');
            Object.assign(cur, patch);
            localStorage.setItem(String(key), JSON.stringify(cur));
        } catch { /* ignore */ }
    }

    function isPhone() {
        return window.innerWidth <= 1023;
    }

    function measureAppbar() {
        const bar = document.querySelector('.mud-appbar');
        const h = bar ? Math.round(bar.getBoundingClientRect().height) : 64;
        document.body.style.setProperty('--agent-appbar-h', h + 'px');
    }

    let stripObserver = null;
    function applyDockMode(docked) {
        measureAppbar();
        const phone = isPhone();
        document.body.classList.toggle('agent-dock-left', !!docked && !phone);
        document.body.classList.toggle('agent-dock-top', !!docked && phone);
        if (!docked) {
            if (stripObserver) { stripObserver.disconnect(); stripObserver = null; }
            return;
        }
        if (!document.body.style.getPropertyValue('--agent-dock-w')) {
            try {
                const s = JSON.parse(localStorage.getItem('crm_agent_panel_state') || '{}');
                const w = Number.isFinite(s.dockW) ? s.dockW : 380;
                document.body.style.setProperty('--agent-dock-w', Math.round(Math.min(Math.max(w, 320), window.innerWidth * 0.6)) + 'px');
            } catch { /* keep the CSS defaults */ }
        }
        const panel = document.querySelector('[data-testid="agent-panel"]');
        if (panel) panel.style.cssText = '';
        if (stripObserver) stripObserver.disconnect();
        stripObserver = null;
        if (phone && panel && typeof ResizeObserver !== 'undefined') {
            const place = () => document.body.style.setProperty('--agent-dock-h', Math.round(panel.getBoundingClientRect().height) + 'px');
            place();
            stripObserver = new ResizeObserver(place);
            stripObserver.observe(panel);
        }
    }

    function handleDockResize(e, panel, dir) {
        const isLtr = document.documentElement.dir === 'ltr';
        const expectedDir = isLtr ? 'w' : 'e';
        if (dir !== expectedDir || !document.body.classList.contains('agent-dock-left')) return;
        const target = e.currentTarget ?? e.target;
        e.preventDefault();
        e.stopPropagation();
        const startX = e.clientX;
        const rect = panel.getBoundingClientRect();
        const startW = rect.width;
        try { target.setPointerCapture(e.pointerId); } catch { /* ignore */ }
        function onMove(ev) {
            const delta = isLtr ? (startX - ev.clientX) : (ev.clientX - startX);
            const w = Math.min(window.innerWidth * 0.6, Math.max(320, startW + delta));
            document.body.style.setProperty('--agent-dock-w', Math.round(w) + 'px');
        }
        function onUp() {
            try { target.releasePointerCapture(e.pointerId); } catch { /* ignore */ }
            target.removeEventListener('pointermove', onMove);
            target.removeEventListener('pointerup', onUp);
            target.removeEventListener('pointercancel', onUp);
            window.removeEventListener('blur', onUp);
            const w = parseFloat(getComputedStyle(document.body).getPropertyValue('--agent-dock-w'));
            if (Number.isFinite(w)) mergePanelState('crm_agent_panel_state', { dockW: w });
        }
        target.addEventListener('pointermove', onMove);
        target.addEventListener('pointerup', onUp);
        target.addEventListener('pointercancel', onUp);
        window.addEventListener('blur', onUp);
    }

    function bindDockEdge() {
        const edge = document.querySelector('[data-testid="agent-edge"]');
        if (!edge || edge.dataset.edgeBound === '1') return;
        edge.dataset.edgeBound = '1';
        edge.addEventListener('pointerdown', (e) => {
            if (e.button !== 0 || !document.body.classList.contains('agent-dock-left')) return;
            const panel = document.querySelector('[data-testid="agent-panel"]');
            if (!panel) return;
            const isLtr = document.documentElement.dir === 'ltr';
            const startX = e.clientX;
            const startW = panel.getBoundingClientRect().width;
            try { edge.setPointerCapture(e.pointerId); } catch { /* ignore */ }
            const onMove = (ev) => {
                const delta = isLtr ? (startX - ev.clientX) : (ev.clientX - startX);
                const w = Math.min(window.innerWidth * 0.6, Math.max(320, startW + delta));
                document.body.style.setProperty('--agent-dock-w', Math.round(w) + 'px');
            };
            const onUp = () => {
                try { edge.releasePointerCapture(e.pointerId); } catch { /* ignore */ }
                edge.removeEventListener('pointermove', onMove);
                edge.removeEventListener('pointerup', onUp);
                edge.removeEventListener('pointercancel', onUp);
                window.removeEventListener('blur', onUp);
                const w = parseFloat(getComputedStyle(document.body).getPropertyValue('--agent-dock-w'));
                if (Number.isFinite(w)) mergePanelState('crm_agent_panel_state', { dockW: w });
            };
            edge.addEventListener('pointermove', onMove);
            edge.addEventListener('pointerup', onUp);
            edge.addEventListener('pointercancel', onUp);
            window.addEventListener('blur', onUp);
        });
    }

    function growComposerBox() {
        const box = document.querySelector('.agent-composer__input');
        if (!box) return;
        const atEnd = box.selectionStart === box.value.length;
        box.style.height = 'auto';
        box.style.height = box.scrollHeight + 'px';
        if (atEnd) box.scrollTop = box.scrollHeight;
    }

    function setDocumentDirection(lang, dir) {
        document.documentElement.lang = String(lang || 'fa');
        document.documentElement.dir = dir === 'ltr' ? 'ltr' : 'rtl';
    }

    function loadPanelState(key) {
        try { return localStorage.getItem(String(key)) || ''; } catch { return ''; }
    }

    function clearPanelState(key) {
        try { localStorage.removeItem(String(key)); } catch { /* ignore */ }
    }

    Object.assign(A, {
        savePanelState, loadPanelState, clearPanelState,
        mergePanelState, isPhone, measureAppbar, applyDockMode,
        handleDockResize, bindDockEdge, growComposerBox, setDocumentDirection,
    });

})();
