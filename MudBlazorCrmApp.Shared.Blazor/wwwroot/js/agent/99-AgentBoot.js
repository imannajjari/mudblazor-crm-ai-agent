// 99-AgentBoot.js — imports every driver module, then assembles window.crmAgentDriver from them.
// The import order below IS the registration order; AgentJsGraphContractTests fails when a file in
// js/agent is not imported here.

import './01-AgentCore.js';
import './02-AgentRisk.js';
import './03-AgentSnapshot.js';
import './04-AgentFields.js';
import './05-AgentActions.js';
import './06-AgentGrid.js';
import './07-AgentNav.js';
import './08-AgentFilters.js';
import './09-AgentFileUpload.js';
import './10-AgentVoice.js';
import './11-AgentUI.js';
import './12-AgentState.js';

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) {
        console.error('AgentBoot: __agent is undefined - 01-AgentCore.js did not execute.');
        return;
    }

    const api = {
        captureSnapshot:        A.captureSnapshot,
        captureVisibleText:     A.captureVisibleText,
        capturePicture:         A.capturePicture,
        getToastTexts:          A.getToastTexts,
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
        setDocumentDirection:   A.setDocumentDirection,
        isPhone:               A.isPhone,
        applyDockMode:         A.applyDockMode,
        bindDockEdge:          A.bindDockEdge,
        swapDashboardCards:     A.swapDashboardCards,
        scrollAgentLogToBottom: A.scrollAgentLogToBottom,
        bindFileDrop:          A.bindFileDrop,
        // Probed by AgentPanel before any other JS interop: separates "driver not loaded" from
        // "storage unavailable", so a broken driver is reported instead of half-working silently.
        isReady:                () => true,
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

    // A feature module that failed to execute leaves its api entries undefined. Publishing a half
    // driver would let the panel report actions it cannot perform, so refuse to expose it instead.
    const required = ['captureSnapshot', 'clickAction', 'setField', 'scanMenus', 'loadPanelState', 'startVoiceInput', 'stopVoiceInput'];
    const missing = required.filter((k) => typeof api[k] !== 'function');
    if (missing.length) {
        console.error('AgentBoot: driver has no ' + missing.join(', ') + ' - crmAgentDriver stays undefined.');
        return;
    }

    let lastPhone = A.isPhone();
    window.addEventListener('resize', () => {
        A.measureAppbar();
        const docked = document.body.classList.contains('agent-dock-left') || document.body.classList.contains('agent-dock-top');
        if (docked) A.applyDockMode(true);
        const phone = A.isPhone();
        if (phone !== lastPhone && window.__agentPanelRef) {
            lastPhone = phone;
            window.__agentPanelRef.invokeMethodAsync('OnLayoutVariantChanged', phone).catch(() => { /* circuit gone */ });
        }
    });

    window.crmAgentDriver = api;

})();
