// AgentFields.js — set_field, open_combo, pick_option, close_combo handlers.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentFields: __agent not found'); return; }

    // Spotlight may not be loaded yet (agent/ modules are loaded in order), so
    // use a safe fallback that defers to A.spotlightElement when available.
    function spot(el) {
        if (!el) return;
        if (typeof A.spotlightElement === 'function') {
            A.spotlightElement(el);
        } else {
            try { el.scrollIntoView({ block: 'nearest', behavior: 'smooth' }); } catch { /* ignore */ }
        }
    }

    async function setField(id, value) {
        const el = A.resolveElement(id);
        if (!el || !document.contains(el)) {
            return JSON.stringify({ ok: false, error: 'Field id not found in current view: ' + id });
        }

        const input = el.matches('input, textarea') ? el : el.querySelector('input.mud-input-slot, textarea.mud-input-slot');
        if (!input) {
            return JSON.stringify({ ok: false, error: 'Input element not found for id: ' + id });
        }
        const isDate = !!el.closest('.mud-picker') || !!input.closest('.mud-picker');
        const isAuto = el.classList?.contains('mud-autocomplete') || !!input.closest('.mud-autocomplete');
        // A MudSelect's input is always readonly: its value is chosen from the list, so it is picked here.
        const isSelect = !!el.closest?.('.mud-select') || el.classList?.contains('mud-select');
        if (input.disabled || (!isDate && !isSelect && input.readOnly)) {
            return JSON.stringify({ ok: false, error: 'Field is disabled or read-only: ' + id });
        }
        if (isSelect) return pickFromSelect(id, value);

        if (input.type === 'checkbox') {
            const norm = A.cleanText(String(value ?? '')).toLowerCase();
            const truthy = ['true', '1', 'yes', 'on', 'بله'].includes(norm);
            const falsy = ['false', '0', 'no', 'off', 'خیر'].includes(norm);
            if (!truthy && !falsy) {
                return JSON.stringify({ ok: false, error: `Invalid checkbox value '${value}'. Use true or false.` });
            }
            spot(input);
            if (input.checked !== truthy) {
                input.click();
                await A.waitForSettle(300);
            }
            return JSON.stringify({ ok: true, id, fieldValue: input.checked ? 'true' : 'false' });
        }

        const strVal = value == null ? '' : String(value);
        if (input.maxLength > 0 && strVal.length > input.maxLength) {
            return JSON.stringify({ ok: false, error: `Value exceeds maxLength (${input.maxLength}).` });
        }

        const isPassword = (input.type || '').toLowerCase() === 'password'
            || A.isSensitiveLabel(id) || A.isSensitiveLabel(input.name || '') || A.isSensitiveLabel(input.getAttribute('aria-label') || '');
        spot(input);
        input.focus();
        A.setNativeInputValue(input, strVal);

        if (isDate) {
            input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
            await new Promise(r => requestAnimationFrame(r));
            input.blur();
            await A.waitForSettle(400);
            return JSON.stringify({ ok: true, id, fieldValue: isPassword ? (input.value ? '(hidden)' : '') : input.value });
        }

        if (isAuto) {
            await A.waitForSettle(400);
            const items = Array.from(document.querySelectorAll('.mud-popover-open .mud-list-item')).filter(A.isVisible);
            const q = A.cleanText(strVal).toLowerCase();
            const match = items.find(i => A.cleanText(i.innerText).toLowerCase() === q)
                || items.find(i => A.cleanText(i.innerText).toLowerCase().includes(q));
            if (match) {
                match.click();
                await A.waitForSettle(400);
            } else {
                input.blur();
                await A.waitForSettle(300);
            }
            return JSON.stringify({ ok: true, id, fieldValue: isPassword ? (input.value ? '(hidden)' : '') : input.value });
        }

        await new Promise(r => requestAnimationFrame(r));
        input.blur();

        await A.waitForSettle(400);
        return JSON.stringify({ ok: true, id, fieldValue: isPassword ? (input.value ? '(hidden)' : '') : input.value });
    }

    async function openCombo(id) {
        const el = A.resolveElement(id);
        if (!el || !document.contains(el)) {
            return JSON.stringify({ ok: false, error: 'Combo id not found: ' + id });
        }
        // A multi-select stays open after a pick, and a second click on its input closes it again:
        // when this field's list is still open, its options are read instead of clicking.
        const alreadyOpen = A._state.openCombo === el ? A.getOpenComboOptions() : [];
        if (alreadyOpen.length) return JSON.stringify({ ok: true, id, lookupOptions: alreadyOpen });
        const target = el.querySelector('.mud-input-slot') || el;
        pressLikeUser(target);
        const options = await waitForComboOptions(2500);
        A._state.openCombo = el;
        return JSON.stringify({ ok: true, id, lookupOptions: options });
    }

    // MudSelect opens on the press of a real mouse (mousedown, then click); a bare click() does not open it.
    function pressLikeUser(el) {
        const opts = { bubbles: true, cancelable: true, view: window, button: 0 };
        el.dispatchEvent(new PointerEvent('pointerdown', opts));
        el.dispatchEvent(new MouseEvent('mousedown', opts));
        el.dispatchEvent(new PointerEvent('pointerup', opts));
        el.dispatchEvent(new MouseEvent('mouseup', opts));
        el.dispatchEvent(new MouseEvent('click', opts));
    }

    async function waitForComboOptions(maxMs) {
        const end = Date.now() + maxMs;
        let options = A.getOpenComboOptions();
        while (!options.length && Date.now() < end) {
            await new Promise(r => setTimeout(r, 100));
            options = A.getOpenComboOptions();
        }
        return options;
    }

    // set_field on a select: open its list, pick the one text, close a list that a multi-select keeps open.
    async function pickFromSelect(id, value) {
        const opened = JSON.parse(await openCombo(id));
        if (!opened.lookupOptions?.length) {
            return JSON.stringify({ ok: false, error: 'The dropdown did not open or shows no options: ' + id });
        }
        const picked = JSON.parse(await pickOption(String(value ?? ''), false));
        if (A.getOpenComboOptions().length) await closeCombo();
        const el = A.resolveElement(id);
        const input = el?.querySelector('input.mud-input-slot') ?? el;
        return JSON.stringify({
            ok: !!picked.ok,
            id,
            fieldValue: input?.value ?? '',
            ...(picked.ok ? {} : { error: picked.error })
        });
    }

    // In a MudSelect multi-select the ticked state is only the checkbox icon of the list item (the check mark path);
    // 'mud-selected-item' is the keyboard-active row and says nothing about ticks.
    function isTicked(item) {
        return !!item.querySelector('.mud-list-item-icon svg path[d*="l-5-5"]');
    }

    async function pickOption(optionTextOrIndex, multiSelect, extraOptions) {
        const popovers = Array.from(document.querySelectorAll('.mud-popover-open')).filter(A.isVisible);
        const getVisibleItems = () => {
            const list = [];
            popovers.forEach(p => {
                p.querySelectorAll('.mud-list-item').forEach(item => {
                    if (A.isVisible(item)) list.push(item);
                });
            });
            return list;
        };

        const items = getVisibleItems();
        if (items.length === 0) {
            return JSON.stringify({ ok: false, error: 'No open combo options found. Call open_combo first.' });
        }

        const targets = Array.isArray(extraOptions) && extraOptions.length > 0
            ? extraOptions
            : [optionTextOrIndex];
        const picked = [];

        for (const rawTarget of targets) {
            const currentItems = getVisibleItems();
            const q = A.cleanText(String(rawTarget ?? '')).toLowerCase();
            if (!q) continue;
            let match = currentItems.find(i => A.cleanText(i.innerText).toLowerCase() === q);
            if (!match && (typeof rawTarget === 'number' || /^\d+$/.test(String(rawTarget)))) {
                const idx = Number(rawTarget) - 1;
                if (idx >= 0 && idx < currentItems.length) match = currentItems[idx];
            }
            if (!match) match = currentItems.find(i => A.cleanText(i.innerText).toLowerCase().includes(q));
            if (!match) {
                return JSON.stringify({ ok: false, error: 'Option not found: ' + rawTarget, picked });
            }
            picked.push(A.cleanText(match.innerText));
            // A multi-select toggles on click: an option that is already ticked is left alone.
            const alreadyTicked = multiSelect && isTicked(match);
            if (alreadyTicked) continue;
            match.click();
            await A.waitForSettle(350);
        }

        if (picked.length === 0) {
            return JSON.stringify({ ok: false, error: 'Option text or index is required.' });
        }
        if (multiSelect) {
            document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
            await A.waitForSettle(300);
        } else {
            await A.waitForSettle(150);
        }
        return JSON.stringify({ ok: true, picked: picked.length === 1 ? picked[0] : picked });
    }

    async function closeCombo() {
        A._state.openCombo = null;
        document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
        await A.waitForSettle(300);
        return JSON.stringify({ ok: true });
    }

    Object.assign(A, { setField, openCombo, pickOption, closeCombo });

})();
