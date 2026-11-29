// AgentRisk.js — risk classification and sensitive-label detection.

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentRisk: __agent not found'); return; }

    // Letter boundaries so "Author"/"Barcode" are not masked; Persian words need no boundaries.
    const SENSITIVE_LABEL_RE = /((?<![a-z])(password|token|secret|code|key|auth)(?![a-z])|رمز|عبور|کارت|شناسه)/i;

    function isSensitiveLabel(label) { return SENSITIVE_LABEL_RE.test(label || ''); }

    function classifyRisk(label) {
        const t = A.cleanText(label).toLowerCase();
        if (/\b(delete|remove|void)\b/.test(t) || t.includes('حذف')) {
            return 'destructive';
        }
        if (/\b(yes|confirm)\b/.test(t) || t === 'بله') return 'confirm';
        if (/\b(save|submit|add|create|update|ok)\b/.test(t) ||
            ['ذخیره', 'ثبت', 'افزودن', 'تایید', 'به‌روزرسانی', 'به روز رسانی'].some(k => t.includes(k))) {
            return 'save';
        }
        if (/\b(cancel|close|back|refresh|reload|search|filter|view|details|next|prev|previous)\b/.test(t) ||
            ['انصراف', 'بستن', 'بازگشت', 'جستجو', 'فیلتر', 'تازه‌سازی', 'بعدی', 'قبلی'].some(k => t.includes(k))) {
            return 'read';
        }
        return 'ask';
    }

    Object.assign(A, { classifyRisk, isSensitiveLabel });

})();
