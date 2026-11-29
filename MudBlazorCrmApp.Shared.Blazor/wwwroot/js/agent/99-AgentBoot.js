// 99-AgentBoot.js — assembles the final window.crmAgentDriver from all __agent modules.
// Modules have already been loaded by agentDriver.js. This file adds the fingerprint
// wrapper and exposes the public API.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) {
        console.error('AgentBoot: __agent is undefined. Ensure 01-AgentCore.js loaded first.');
        return;
    }

    const api = {
        captureSnapshot:        A.captureSnapshot,
        captureVisibleText:     A.captureVisibleText,
        capturePicture:         A.capturePicture,
        setField:               A.setField,
        openCombo:              A.openCombo,
        pickOption:             A.pickOption,
        closeCombo:             A.closeCombo,
        clickAction:            A.clickAction,
        selectTab:              A.selectTab,
        selectGridRow:          A.selectGridRow,
        readGridHeaders:        A.readGridHeaders,
        clearFilters:           A.clearFilters,
        restoreFilters:         A.restoreFilters,
        sortGrid:               A.sortGrid,
        rightClick:             A.rightClick,
        scanMenus:              A.scanMenus,
        scanContextMenu:        A.scanContextMenu,
        scanTabs:               A.scanTabs,
        scrollGrid:             A.scrollGrid,
        selectTreeNode:         A.selectTreeNode,
        searchSettings:         A.searchSettings,
        uploadFileToInput:      A.uploadFileToInput,
        startVoiceInput:        A.startVoiceInput,
        stopVoiceInput:         A.stopVoiceInput,
        getNavRoutes:           A.getNavRoutes,
        waitForSettle:          A.waitForSettle,
        enablePanelDrag:        A.enablePanelDrag,
        copyText:               A.copyText,
        savePanelState:         A.savePanelState,
        loadPanelState:         A.loadPanelState,
        clearPanelState:        A.clearPanelState,
        mergePanelState:        A.mergePanelState,
        growComposerBox:        A.growComposerBox,
        isPhone:               A.isPhone,
        applyDockMode:         A.applyDockMode,
        bindDockEdge:          A.bindDockEdge,
        swapDashboardCards:     A.swapDashboardCards,
        bindFileDrop:          A.bindFileDrop,
    };

    // Fingerprint wrapper: append screen fingerprint to every JSON tool result.
    // NOTE: every public method becomes async at this boundary, so in-page callers of
    // window.crmAgentDriver.* must await the returned Promise. Internal modules use the
    // unwrapped A.* functions directly.
    for (const key of Object.keys(api)) {
        const fn = api[key];
        if (typeof fn !== 'function') continue;
        api[key] = async (...callArgs) => {
            const res = await fn(...callArgs);
            if (typeof res !== 'string') return res;
            try {
                const parsed = JSON.parse(res);
                if (parsed && typeof parsed === 'object' && !Array.isArray(parsed) && parsed.fingerprint === undefined)
                    parsed.fingerprint = A.screenFingerprint();
                return JSON.stringify(parsed);
            } catch { return res; }
        };
    }

    let lastPhone = A.isPhone();
    window.addEventListener('resize', () => {
        A.measureAppbar();
        const docked = document.body.classList.contains('agent-dock-right') || document.body.classList.contains('agent-dock-top');
        if (docked) A.applyDockMode(true);
        const phone = A.isPhone();
        if (phone !== lastPhone && window.__agentPanelRef) {
            lastPhone = phone;
            window.__agentPanelRef.invokeMethodAsync('OnLayoutVariantChanged', phone).catch(() => { /* circuit gone */ });
        }
    });

    window.crmAgentDriver = api;

})();
