// AgentFileUpload.js — file upload to input, drag-and-drop file binding.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentFileUpload: __agent not found'); return; }

    async function uploadFileToInput(id, fileName, base64, contentType) {
        const el = A.resolveElement(id);
        const input = el && el.matches && el.matches('input[type="file"]') ? el : el?.querySelector?.('input[type="file"]');
        if (!input || !document.contains(input)) {
            return JSON.stringify({ ok: false, error: 'File input id not found in current snapshot: ' + id });
        }
        if (input.disabled) return JSON.stringify({ ok: false, error: 'The file input is disabled: ' + id });
        if (A.isExcluded(input)) return JSON.stringify({ ok: false, error: 'The agent panel\'s own file input cannot be used: ' + id });
        let bin;
        try { bin = atob(base64 || ''); }
        catch { return JSON.stringify({ ok: false, error: 'Invalid base64 file content.' }); }
        const arr = new Uint8Array(bin.length);
        for (let i = 0; i < bin.length; i++) arr[i] = bin.charCodeAt(i);
        const file = new File([arr], fileName || 'upload.bin', { type: contentType || 'application/octet-stream' });
        const dt = new DataTransfer();
        dt.items.add(file);
        input.files = dt.files;
        input.dispatchEvent(new Event('change', { bubbles: true }));
        await A.waitForSettle(600);
        return JSON.stringify({ ok: true, fileName: file.name });
    }

    function bindFileDrop(dotNetRef) {
        window.__agentPanelRef = dotNetRef; // layout variant flips report back through it
        const panel = document.querySelector('[data-testid="agent-panel"]');
        if (!panel || panel.dataset.dropBound === '1') return;
        panel.dataset.dropBound = '1';
        panel.addEventListener('dragover', (e) => {
            if (e.dataTransfer && Array.from(e.dataTransfer.types || []).includes('Files')) {
                e.preventDefault();
                panel.classList.add('agent-panel--dragover');
            }
        });
        panel.addEventListener('dragleave', () => panel.classList.remove('agent-panel--dragover'));
        panel.addEventListener('drop', async (e) => {
            panel.classList.remove('agent-panel--dragover');
            if (!e.dataTransfer || !e.dataTransfer.files || e.dataTransfer.files.length === 0) return;
            e.preventDefault();
            const files = Array.from(e.dataTransfer.files).slice(0, 5);
            for (const f of files) {
                if (f.size === 0 || f.size > 10 * 1024 * 1024) {
                    await dotNetRef.invokeMethodAsync('OnFileDropError', f.name, f.size).catch(() => {});
                    continue;
                }
                try {
                    const buf = await f.arrayBuffer();
                    const bytes = new Uint8Array(buf);
                    const chunks = [];
                    for (let i = 0; i < bytes.length; i += 8192) {
                        chunks.push(String.fromCharCode(...bytes.subarray(i, i + 8192)));
                    }
                    await dotNetRef.invokeMethodAsync('OnFileDropped', f.name, btoa(chunks.join('')));
                } catch {
                    await dotNetRef.invokeMethodAsync('OnFileDropError', f.name, f.size).catch(() => {});
                }
            }
        });
    }

    Object.assign(A, { uploadFileToInput, bindFileDrop });

})();
