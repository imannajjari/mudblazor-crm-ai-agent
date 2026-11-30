// AgentRisk.js — risk classification and sensitive-label detection.
//
// Risk values (consumed by AgentPermissionGate on the C# side):
//   destructive  delete/remove/void            always prompts, needs a named target
//   confirm      yes/confirm                   always prompts
//   outbound     sends or moves data out of    always prompts, even in Auto mode
//                the CRM (send, upload, export, share, import, invite)
//   save         save/add/create/update/ok     prompts unless Auto
//   write        other state changes           prompts unless Auto
//                (archive, close case, reset ...)
//   read         navigation/inspection only    never prompts
//   ask          unknown label                 prompts in every mode (fail closed)
// Only exact dismiss labels (Cancel, Close, Back ...) are "read"; "Close Case" or "Cancel Sale"
// change a record and are "write".

(function () {
    "use strict";

    const A = window.__agent;
    if (!A) { console.error('AgentRisk: __agent not found'); return; }

    // Letter boundaries so "Author"/"Barcode" are not masked; Persian words need no boundaries.
    const SENSITIVE_LABEL_RE = /((?<![a-z])(password|token|secret|code|key|auth)(?![a-z])|رمز|عبور|کارت|شناسه)/i;

    function isSensitiveLabel(label) { return SENSITIVE_LABEL_RE.test(label || ''); }

    const DESTRUCTIVE_RE = /\b(delete|remove|void)\b/;
    const CONFIRM_RE = /\b(yes|confirm)\b/;
    const OUTBOUND_RE = /\b(send|upload|download|export|import|share|publish|invite)\b/;
    // Words that are only an outbound action on a BUTTON; in a link label ("گزارش پرداخت‌ها",
    // "Payments") they merely name a page, so links skip this list.
    const BUTTON_OUTBOUND_RE = /\b(reply|pay|refund)\b/;
    const SAVE_RE = /\b(save|submit|add|create|update|ok)\b/;
    const WRITE_RE = /\b(archive|deactivate|activate|reactivate|resolve|approve|reject|convert|merge|restore|reopen|enable|disable|escalate|assign|complete|mark|reset|clear|close|cancel)\b/;
    const READ_RE = /\b(refresh|reload|search|filter|view|details|next|prev|previous|back|print|edit|open|show|hide|expand|collapse|more|menu|columns|settings|sort|select)\b/;
    const DISMISS_EXACT = new Set(['cancel', 'close', 'back', 'dismiss', 'no', 'انصراف', 'بستن', 'بازگشت', 'لغو', 'خیر']);

    const FA_DESTRUCTIVE = ['حذف'];
    const FA_OUTBOUND = ['ارسال', 'آپلود', 'بارگذاری', 'دانلود', 'خروجی', 'صدور', 'اشتراک‌گذاری', 'اشتراک گذاری', 'دعوت', 'ورود اطلاعات'];
    const FA_BUTTON_OUTBOUND = ['پاسخ', 'پرداخت', 'بازپرداخت'];
    const FA_SAVE = ['ذخیره', 'ثبت', 'افزودن', 'تایید', 'به‌روزرسانی', 'به روز رسانی'];
    const FA_WRITE = ['بایگانی', 'غیرفعال', 'فعال‌سازی', 'فعال سازی', 'بازنشانی', 'پاک', 'لغو', 'بستن', 'تکمیل', 'حل شد', 'رد کردن', 'تخصیص', 'ادغام', 'تبدیل', 'خواندن همه'];
    // "ثبت" (save) is a substring of "ثبت‌نام" (register): that is an account action, not a save.
    const FA_REGISTER = ['ثبت‌نام', 'ثبت نام'];
    const FA_READ = ['جستجو', 'فیلتر', 'تازه‌سازی', 'بعدی', 'قبلی', 'ویرایش', 'نمایش', 'جزئیات', 'تنظیمات', 'باز کردن'];

    const hasAny = (t, words) => words.some(k => t.includes(k));

    // kind: 'link' | 'button' (optional). A link with an unknown label is plain navigation, so it is
    // "read"; a button with an unknown label stays "ask". Delete/outbound/write words always win.
    function classifyRisk(label, kind) {
        const t = A.cleanText(label).toLowerCase();
        if (DESTRUCTIVE_RE.test(t) || hasAny(t, FA_DESTRUCTIVE)) return 'destructive';
        if (CONFIRM_RE.test(t) || t === 'بله') return 'confirm';
        if (OUTBOUND_RE.test(t) || hasAny(t, FA_OUTBOUND)) return 'outbound';
        if (kind !== 'link' && (BUTTON_OUTBOUND_RE.test(t) || hasAny(t, FA_BUTTON_OUTBOUND))) return 'outbound';
        if (hasAny(t, FA_REGISTER)) return 'ask';
        if (SAVE_RE.test(t) || hasAny(t, FA_SAVE)) return 'save';
        if (DISMISS_EXACT.has(t)) return 'read';
        if (WRITE_RE.test(t) || hasAny(t, FA_WRITE)) return 'write';
        if (READ_RE.test(t) || hasAny(t, FA_READ)) return 'read';
        return kind === 'link' ? 'read' : 'ask';
    }

    Object.assign(A, { classifyRisk, isSensitiveLabel });

})();
