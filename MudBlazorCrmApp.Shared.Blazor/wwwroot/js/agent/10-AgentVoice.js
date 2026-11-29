// AgentVoice.js — speech-to-text voice input.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentVoice: __agent not found'); return; }

    function startVoiceInput(dotNetRef) {
        const SpeechRec = window.SpeechRecognition || window.webkitSpeechRecognition;
        if (!SpeechRec) {
            return JSON.stringify({ supported: false, error: 'Speech recognition is not supported in this browser.' });
        }
        const gen = ++A._state.voiceGeneration;
        try {
            if (A._state.activeRecognition) {
                try { A._state.activeRecognition.abort(); } catch { /* ignore */ }
            }
            const rec = new SpeechRec();
            rec.lang = 'fa-IR';
            // Reference useVoiceInput: the phrase being spoken is handed over as it grows
            // (isFinal=false), then again as final; the panel replaces the interim tail.
            rec.continuous = true;
            rec.interimResults = true;
            rec.maxAlternatives = 1;
            const safeInvoke = (method, ...args) => {
                if (dotNetRef && gen === A._state.voiceGeneration) {
                    dotNetRef.invokeMethodAsync(method, ...args).catch(() => { /* panel disposed */ });
                }
            };
            rec.onresult = (ev) => {
                let interim = '';
                if (ev && ev.results) {
                    for (let i = ev.resultIndex; i < ev.results.length; i++) {
                        const r = ev.results[i];
                        const text = (r[0] && r[0].transcript || '').trim();
                        if (!r.isFinal) interim = text;
                        else if (text) safeInvoke('OnVoiceResult', text, true);
                    }
                }
                if (interim) safeInvoke('OnVoiceResult', interim, false);
            };
            rec.onerror = (ev) => safeInvoke('OnVoiceError', ev?.error || 'voice_error');
            rec.onend = () => {
                if (gen === A._state.voiceGeneration) A._state.activeRecognition = null;
                safeInvoke('OnVoiceEnded', gen);
            };
            A._state.activeRecognition = rec;
            rec.start();
            return JSON.stringify({ supported: true, started: true, gen });
        } catch (err) {
            return JSON.stringify({ supported: true, started: false, error: err?.message || 'Voice start failed.' });
        }
    }

    function stopVoiceInput() {
        A._state.voiceGeneration++;
        try { if (A._state.activeRecognition) A._state.activeRecognition.abort(); } catch { /* ignore */ }
        A._state.activeRecognition = null;
        return JSON.stringify({ ok: true });
    }

    Object.assign(A, { startVoiceInput, stopVoiceInput });

})();
