// AgentVoice.js — speech-to-text voice input.
// The session generation lives ONLY here: .NET never mirrors a copy of it. A session's callbacks
// are dropped once a newer session exists, and OnVoiceEnded reaches .NET only when capture really
// stopped (the auto-restart budget ran out), so the mic icon cannot drift away from what the
// recogniser is actually doing.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentVoice: __agent not found'); return; }

    // Chrome ends continuous recognition after silence or a long final segment. Restarting keeps
    // dictation alive instead of dropping the mic to idle in the middle of a sentence.
    const MAX_AUTO_RESTARTS = 5;

    function startVoiceInput(dotNetRef) {
        const SpeechRec = window.SpeechRecognition || window.webkitSpeechRecognition;
        if (!SpeechRec) {
            return JSON.stringify({ supported: false, error: 'Speech recognition is not supported in this browser.' });
        }
        const gen = ++A._state.voiceGeneration;
        let rec;
        try {
            if (A._state.activeRecognition) {
                try { A._state.activeRecognition.abort(); } catch { /* ignore */ }
            }
            rec = new SpeechRec();
            rec.lang = 'fa-IR';
            // Reference useVoiceInput: the phrase being spoken is handed over as it grows
            // (isFinal=false), then again as final; the panel replaces the interim tail.
            rec.continuous = true;
            rec.interimResults = true;
            rec.maxAlternatives = 1;

            let restarts = 0;
            const isCurrent = () => gen === A._state.voiceGeneration;
            const notify = (method, ...args) =>
                dotNetRef && dotNetRef.invokeMethodAsync(method, ...args).catch(() => { /* panel disposed */ });
            const safeInvoke = (method, ...args) => { if (isCurrent()) notify(method, ...args); };

            rec.onresult = (ev) => {
                restarts = 0; // speech is flowing again: refill the auto-restart budget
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
            rec.onerror = (ev) => {
                const kind = ev?.error || 'voice_error';
                if (kind === 'not-allowed' || kind === 'service-not-allowed') restarts = MAX_AUTO_RESTARTS;
                safeInvoke('OnVoiceError', kind);
            };
            rec.onend = () => {
                // A requested stop already advanced the generation: the panel set its own idle state
                // before calling stopVoiceInput, so nothing is reported here. Only this session may
                // clear the shared slot, otherwise a late onend orphans a live recogniser.
                if (!isCurrent()) {
                    if (A._state.activeRecognition === rec) A._state.activeRecognition = null;
                    return;
                }
                if (restarts++ < MAX_AUTO_RESTARTS) {
                    try { rec.start(); return; } catch { /* fall through and report a real end */ }
                }
                if (A._state.activeRecognition === rec) A._state.activeRecognition = null;
                notify('OnVoiceEnded');
            };

            rec.start();
            A._state.activeRecognition = rec;
            return JSON.stringify({ supported: true, started: true });
        } catch (err) {
            try { rec?.abort(); } catch { /* ignore */ }
            A._state.activeRecognition = null; // nothing usable is left: the previous session was aborted above, this one never started
            return JSON.stringify({ supported: true, started: false, error: err?.message || 'Voice start failed.' });
        }
    }

    function stopVoiceInput() {
        A._state.voiceGeneration++;
        const rec = A._state.activeRecognition;
        A._state.activeRecognition = null;
        try { if (rec) rec.abort(); } catch { /* ignore */ }
        return JSON.stringify({ ok: true });
    }

    Object.assign(A, { startVoiceInput, stopVoiceInput });

})();
