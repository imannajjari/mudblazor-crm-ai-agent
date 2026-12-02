// AgentUI.js — panel drag/resize, right-click context, spotlight, copy.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentUI: __agent not found'); return; }

    function spotlightElement(el) {
        if (!el || typeof el.scrollIntoView !== 'function') return;
        try {
            el.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
            const prevOutline = el.style.outline;
            const prevShadow = el.style.boxShadow;
            el.style.outline = '3px solid #594AE2';
            el.style.boxShadow = '0 0 12px rgba(89, 74, 226, 0.55)';
            setTimeout(() => {
                el.style.outline = prevOutline;
                el.style.boxShadow = prevShadow;
            }, 900);
        } catch { /* ignore visual highlight errors */ }
    }

    function enablePanelResize(panel) {
        if (!panel) return;
        const clamp = (val, min, max) => Math.min(max, Math.max(min, val));
        panel.querySelectorAll('.agent-resize-handle').forEach(handle => {
            if (handle.dataset.resizeBound === '1') return;
            handle.dataset.resizeBound = '1';
            const dir = handle.dataset.resizeDir || '';
            handle.addEventListener('pointerdown', (e) => {
                if (e.button !== 0) return;
                if (panel.classList.contains('agent-docked')) { A.handleDockResize(e, panel, dir); return; }
                e.preventDefault();
                e.stopPropagation();
                const rect = panel.getBoundingClientRect();
                const startX = e.clientX;
                const startY = e.clientY;
                const startLeft = rect.left;
                const startTop = rect.top;
                const startRight = rect.right;
                const startBottom = rect.bottom;
                const startWidth = rect.width;
                const startHeight = rect.height;

                panel.style.left = startLeft + 'px';
                panel.style.top = startTop + 'px';
                panel.style.right = 'auto';
                panel.style.bottom = 'auto';
                panel.style.width = startWidth + 'px';
                panel.style.height = startHeight + 'px';

                try { handle.setPointerCapture(e.pointerId); } catch { /* ignore */ }

                function onMove(ev) {
                    const dx = ev.clientX - startX;
                    const dy = ev.clientY - startY;
                    const minW = Math.min(340, window.innerWidth * 0.94);
                    const maxW = window.innerWidth * 0.94;
                    const minH = Math.min(420, window.innerHeight * 0.90);
                    const maxH = window.innerHeight * 0.90;

                    if (dir.includes('e')) {
                        const w = clamp(startWidth + dx, minW, Math.min(maxW, window.innerWidth - startLeft));
                        panel.style.width = w + 'px';
                    }
                    if (dir.includes('w')) {
                        const newLeft = clamp(startLeft + dx, Math.max(0, startRight - maxW), startRight - minW);
                        panel.style.left = newLeft + 'px';
                        panel.style.width = (startRight - newLeft) + 'px';
                    }
                    if (dir.includes('s')) {
                        const h = clamp(startHeight + dy, minH, Math.min(maxH, window.innerHeight - startTop));
                        panel.style.height = h + 'px';
                    }
                    if (dir.includes('n')) {
                        const newTop = clamp(startTop + dy, Math.max(0, startBottom - maxH), startBottom - minH);
                        panel.style.top = newTop + 'px';
                        panel.style.height = (startBottom - newTop) + 'px';
                    }
                }
                function onUp(ev) {
                    try { handle.releasePointerCapture(ev.pointerId); } catch { /* ignore */ }
                    handle.removeEventListener('pointermove', onMove);
                    handle.removeEventListener('pointerup', onUp);
                    handle.removeEventListener('pointercancel', onUp);
                    window.removeEventListener('blur', onUp);
                }
                handle.addEventListener('pointermove', onMove);
                handle.addEventListener('pointerup', onUp);
                handle.addEventListener('pointercancel', onUp);
                window.addEventListener('blur', onUp);
            });
        });
    }

    function enablePanelDrag() {
        const panel = document.querySelector('[data-testid="agent-panel"]');
        enablePanelResize(panel);
        const handle = document.querySelector('[data-testid="agent-drag-handle"]');
        if (!panel || !handle || handle.dataset.dragBound === '1') return;
        handle.dataset.dragBound = '1';

        handle.addEventListener('pointerdown', (e) => {
            if (e.button !== 0 || e.target.closest('button, input, select, a, .agent-resize-handle')) return;
            if (panel.classList.contains('agent-docked')) return; // docked mode pins the panel
            e.preventDefault();
            const rect = panel.getBoundingClientRect();
            const startLeft = rect.left;
            const startTop = rect.top;
            const startX = e.clientX;
            const startY = e.clientY;
            panel.style.left = startLeft + 'px';
            panel.style.top = startTop + 'px';
            panel.style.right = 'auto';
            panel.style.bottom = 'auto';

            try { handle.setPointerCapture(e.pointerId); } catch { /* ignore */ }

            function onMove(ev) {
                const box = panel.getBoundingClientRect();
                const maxLeft = Math.max(0, window.innerWidth - box.width);
                const maxTop = Math.max(0, window.innerHeight - box.height);
                const nextLeft = Math.min(maxLeft, Math.max(0, startLeft + (ev.clientX - startX)));
                const nextTop = Math.min(maxTop, Math.max(0, startTop + (ev.clientY - startY)));
                panel.style.left = nextLeft + 'px';
                panel.style.top = nextTop + 'px';
            }
            function onUp(ev) {
                try { handle.releasePointerCapture(ev.pointerId); } catch { /* ignore */ }
                handle.removeEventListener('pointermove', onMove);
                handle.removeEventListener('pointerup', onUp);
                handle.removeEventListener('pointercancel', onUp);
                window.removeEventListener('blur', onUp);
            }
            handle.addEventListener('pointermove', onMove);
            handle.addEventListener('pointerup', onUp);
            handle.addEventListener('pointercancel', onUp);
            window.addEventListener('blur', onUp);
        });
    }

    async function rightClick(id) {
        const el = A.resolveElement(id);
        if (!el || !document.contains(el)) {
            return JSON.stringify({ ok: false, error: 'Element id not found: ' + id });
        }
        A.spotlightElement(el);
        const rect = el.getBoundingClientRect();
        el.dispatchEvent(new MouseEvent('contextmenu', {
            bubbles: true,
            cancelable: true,
            button: 2,
            clientX: rect.left + rect.width / 2,
            clientY: rect.top + rect.height / 2
        }));
        await A.waitForSettle(400);
        return JSON.stringify({ ok: true, id, menuOptions: A.getOpenComboOptions() });
    }

    async function copyText(text) {
        try {
            if (navigator.clipboard && navigator.clipboard.writeText) {
                await navigator.clipboard.writeText(String(text || ''));
                return true;
            }
        } catch { /* fallback */ }
        const ta = document.createElement('textarea');
        ta.value = String(text || '');
        ta.style.position = 'fixed';
        ta.style.opacity = '0';
        document.body.appendChild(ta);
        ta.select();
        let ok = false;
        try { ok = document.execCommand('copy'); } catch { ok = false; }
        ta.remove();
        return ok;
    }

    function swapDashboardCards(card, otherCard) {
        const swap = window.__crmDashboardSwapCards;
        if (typeof swap !== 'function')
            return JSON.stringify({ ok: false, reason: 'No dashboard grid is active on the current screen. Use go_to_page to open the CRM dashboard first.' });
        return swap(card, otherCard);
    }

    // Auto-scroll the agent chat log to the bottom on new entries.
    function scrollAgentLogToBottom() {
        try {
            const log = document.querySelector('.agent-panel__log');
            if (!log) return;
            log.scrollTop = log.scrollHeight;
        } catch { /* ignore scroll errors */ }
    }

    Object.assign(A, {
        spotlightElement,
        enablePanelResize,
        enablePanelDrag,
        rightClick,
        copyText,
        swapDashboardCards,
        scrollAgentLogToBottom,
    });

})();
