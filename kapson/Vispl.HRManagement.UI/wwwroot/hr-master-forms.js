/**
 * VISPL HRMS — Master Forms Fast Keyboard & Focus Engine
 *
 * Provides desktop-ERP-speed keyboard execution on all HR & Admin master forms:
 *  - Auto-focuses the first visible, enabled, editable field as soon as a modal/form opens or resets.
 *  - Enter moves to the next editable field (skipping disabled/readonly controls); on the last field,
 *    flushes Blazor bindings and triggers Save.
 *  - Shift+Enter moves to the previous editable field.
 *  - Tab / Shift+Tab traps focus cleanly inside open modals (never escapes behind the backdrop).
 *  - Ctrl+Enter (or Cmd+Enter) saves immediately from any field; Ctrl+Shift+Enter triggers Save & New.
 *  - Escape closes the active modal (unless currently saving) and restores focus to the trigger button.
 *  - Alt+N opens the page's "+ Add ..." form when no modal is open.
 */
window.hrForms = (function () {
    'use strict';

    const MODAL_SELECTOR = '.hr-modal[role="dialog"], .hr-modal[role="alertdialog"], .hr-order-modal[role="dialog"]';
    const FORM_SCOPE_SELECTOR = MODAL_SELECTOR + ', [data-master-form="true"]';
    const EDITABLE_FIELD_SELECTOR = [
        'input:not([type="hidden"]):not([type="button"]):not([type="submit"]):not([type="reset"]):not([disabled]):not([readonly])',
        'select:not([disabled])',
        'textarea:not([disabled]):not([readonly])'
    ].join(', ');

    const FOCUSABLE_MODAL_SELECTOR = [
        EDITABLE_FIELD_SELECTOR,
        'button:not([disabled]):not([tabindex="-1"])',
        'a[href]:not([tabindex="-1"])',
        '[tabindex]:not([tabindex="-1"]):not([disabled])'
    ].join(', ');

    let lastTriggerElement = null;
    const focusedContainers = new WeakSet();

    function isVisible(el) {
        if (!el || !el.isConnected) return false;
        if (el.tabIndex < 0) return false;
        if (el.hasAttribute('disabled') || el.hasAttribute('readonly')) return false;
        const style = window.getComputedStyle(el);
        if (style.display === 'none' || style.visibility === 'hidden') return false;
        const rect = el.getBoundingClientRect();
        return rect.width > 0 || rect.height > 0;
    }

    function isButtonVisible(el) {
        if (!el || !el.isConnected || el.disabled) return false;
        if (el.getAttribute('tabindex') === '-1') return false;
        const style = window.getComputedStyle(el);
        if (style.display === 'none' || style.visibility === 'hidden') return false;
        const rect = el.getBoundingClientRect();
        return rect.width > 0 || rect.height > 0;
    }

    function getEditableFields(container) {
        if (!container) return [];
        return Array.from(container.querySelectorAll(EDITABLE_FIELD_SELECTOR)).filter(isVisible);
    }

    function getFocusableInModal(modal) {
        if (!modal) return [];
        return Array.from(modal.querySelectorAll(FOCUSABLE_MODAL_SELECTOR)).filter(function (el) {
            if (!el.isConnected || el.disabled) return false;
            if (el.getAttribute('tabindex') === '-1') return false;
            if (el.hasAttribute('readonly')) return false;
            const style = window.getComputedStyle(el);
            if (style.display === 'none' || style.visibility === 'hidden') return false;
            const rect = el.getBoundingClientRect();
            return rect.width > 0 || rect.height > 0;
        });
    }

    function resolveContainer(selector) {
        if (selector instanceof Element) return selector;
        if (typeof selector === 'string' && selector.trim().length > 0) {
            return document.querySelector(selector);
        }
        const modals = document.querySelectorAll(MODAL_SELECTOR);
        if (modals.length > 0) return modals[modals.length - 1];
        return document.querySelector('[data-master-form="true"]');
    }

    function focusElement(el, selectText) {
        if (!el || !el.isConnected) return false;
        try {
            el.focus({ preventScroll: false });
            el.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'smooth' });
            if (selectText && el.tagName === 'INPUT') {
                const t = (el.type || 'text').toLowerCase();
                if (t === 'text' || t === 'search' || t === 'email' || t === 'tel' || t === 'url' || t === 'number') {
                    if (typeof el.select === 'function' && el.value && el.value.length > 0) {
                        el.select();
                    }
                }
            }
            return document.activeElement === el;
        } catch (_) {
            return false;
        }
    }

    function pickFirstField(container) {
        if (!container) return null;
        const explicit = container.querySelector('[data-autofocus="true"]');
        if (explicit && isVisible(explicit)) return explicit;

        const fields = getEditableFields(container);
        if (fields.length > 0) return fields[0];

        // Destructive alertdialogs (e.g. Delete popup): safely focus the Cancel/No button first
        // so accidental Enter/Space never confirms a deletion.
        if (container.getAttribute && container.getAttribute('role') === 'alertdialog') {
            const safeCancel = container.querySelector('[data-master-cancel]:not([disabled])');
            if (isButtonVisible(safeCancel)) return safeCancel;
        }

        // Confirmation dialogs with no inputs: focus the primary/confirm or cancel action.
        const fallbackBtn = container.querySelector('[data-master-save]:not([disabled]), button.danger:not([disabled]), button[type="submit"]:not([disabled]), .hr-modal-actions button:not([disabled])');
        return isButtonVisible(fallbackBtn) ? fallbackBtn : null;
    }

    function focusFirst(selector, selectText) {
        const run = function () {
            const container = resolveContainer(selector);
            if (!container) return false;
            const target = pickFirstField(container);
            return target ? focusElement(target, !!selectText) : false;
        };

        // Run on next paint and retry shortly after in case Blazor Server finishes patching DOM attributes.
        window.requestAnimationFrame(function () {
            if (!run()) {
                window.setTimeout(run, 60);
            }
        });
    }

    function focusFirstInvalid(selector) {
        const run = function () {
            const container = resolveContainer(selector);
            if (!container) return false;
            const invalid = container.querySelector(
                '[aria-invalid="true"]:not([disabled]):not([readonly]), .hr-field-invalid:not([disabled]):not([readonly]), .invalid:not([disabled]):not([readonly])'
            );
            if (invalid && isVisible(invalid)) {
                return focusElement(invalid, true);
            }
            return false;
        };

        window.requestAnimationFrame(function () {
            if (!run()) {
                window.setTimeout(run, 60);
            }
        });
    }

    function findSaveButton(container, saveAndNew) {
        if (!container) return null;
        if (saveAndNew) {
            const saveNewBtn = container.querySelector('[data-master-save-new]:not([disabled])');
            if (isButtonVisible(saveNewBtn)) return saveNewBtn;
        }
        const candidates = [
            '[data-master-save]:not([disabled])',
            'button[type="submit"]:not([disabled])',
            '.hr-order-btn-save:not([disabled])',
            '.hr-modal-actions button.hr-button:not(.ghost):not(.danger):not([disabled])',
            '.admin-form-actions button[type="submit"]:not([disabled])'
        ];
        for (const sel of candidates) {
            const btn = container.querySelector(sel);
            if (isButtonVisible(btn)) return btn;
        }
        return null;
    }

    function findCancelButton(modal) {
        if (!modal) return null;
        const candidates = [
            '[data-master-cancel]:not([disabled])',
            '.hr-modal-actions button.ghost:not([disabled])',
            '.hr-order-btn-cancel:not([disabled])',
            '.hr-modal-close:not([disabled])'
        ];
        for (const sel of candidates) {
            const btn = modal.querySelector(sel);
            if (btn && btn.isConnected && !btn.disabled) return btn;
        }
        return null;
    }

    function flushValueAndClick(activeEl, button) {
        if (!button || button.disabled) return;
        if (activeEl && (activeEl.tagName === 'INPUT' || activeEl.tagName === 'SELECT' || activeEl.tagName === 'TEXTAREA')) {
            try {
                activeEl.dispatchEvent(new Event('input', { bubbles: true }));
                activeEl.dispatchEvent(new Event('change', { bubbles: true }));
            } catch (_) { }
        }
        // Brief delay allows Blazor Server SignalR to process the last field's change event before Save runs.
        window.setTimeout(function () {
            if (button && button.isConnected && !button.disabled) {
                button.click();
            }
        }, 45);
    }

    function handleKeyDown(e) {
        if (e.isComposing || e.keyCode === 229) return;

        const target = e.target instanceof Element ? e.target : null;
        const modals = document.querySelectorAll(MODAL_SELECTOR);
        const activeModal = modals.length > 0 ? modals[modals.length - 1] : null;
        const scope = (target && target.closest(FORM_SCOPE_SELECTOR)) || activeModal;

        // Alt+N opens "+ Add ..." when no modal is open.
        if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && e.key && e.key.toLowerCase() === 'n') {
            if (!activeModal) {
                const addBtn = document.querySelector('[data-master-add]:not([disabled])');
                if (isButtonVisible(addBtn)) {
                    e.preventDefault();
                    lastTriggerElement = addBtn;
                    addBtn.click();
                }
            }
            return;
        }

        // Escape closes open upward dropdown inside modal, then active modal, mega-menu, overflow popover, or search.
        if (e.key === 'Escape') {
            const upSelectBackdrop = document.querySelector('.hr-up-select-backdrop');
            if (upSelectBackdrop) {
                e.preventDefault();
                upSelectBackdrop.click();
                return;
            }
            if (activeModal) {
                const cancelBtn = findCancelButton(activeModal);
                if (cancelBtn) {
                    e.preventDefault();
                    cancelBtn.click();
                }
                return;
            }
            const megaClose = document.querySelector('.hr-mega-menu-close');
            if (megaClose) {
                e.preventDefault();
                megaClose.click();
                return;
            }
            const popoverBackdrop = document.querySelector('.hr-popover-backdrop');
            if (popoverBackdrop) {
                e.preventDefault();
                popoverBackdrop.click();
                return;
            }
            if (target && target.classList.contains('hr-crud-search')) {
                e.preventDefault();
                const inlineSearch = target.closest('.hr-inline-search');
                const closeSearch = inlineSearch && inlineSearch.querySelector('.hr-inline-search-close');
                if (closeSearch) {
                    closeSearch.click();
                } else {
                    target.blur();
                }
            }
            return;
        }

        if (!scope) return;

        // Modal Tab focus trap so Tab / Shift+Tab stays inside the dialog.
        if (e.key === 'Tab' && activeModal && scope === activeModal) {
            const focusables = getFocusableInModal(activeModal);
            if (focusables.length > 0) {
                const first = focusables[0];
                const last = focusables[focusables.length - 1];
                if (e.shiftKey && (document.activeElement === first || !activeModal.contains(document.activeElement))) {
                    e.preventDefault();
                    focusElement(last, false);
                } else if (!e.shiftKey && (document.activeElement === last || !activeModal.contains(document.activeElement))) {
                    e.preventDefault();
                    focusElement(first, false);
                }
            }
            return;
        }

        // Never trigger form save/next-field shortcuts inside destructive alertdialogs (Escape & Tab still work above).
        if (scope.getAttribute && scope.getAttribute('role') === 'alertdialog') return;

        // Ctrl+Enter / Cmd+Enter saves immediately; Ctrl+Shift+Enter triggers Save & New.
        if ((e.ctrlKey || e.metaKey) && e.key === 'Enter') {
            const btn = findSaveButton(scope, e.shiftKey);
            if (btn) {
                e.preventDefault();
                flushValueAndClick(target, btn);
            }
            return;
        }

        // Plain Enter / Shift+Enter inside a master form field advances/rewinds cleanly.
        if (e.key === 'Enter' && !e.ctrlKey && !e.metaKey && !e.altKey && target) {
            const tag = target.tagName;
            // Let buttons and links activate normally with Enter.
            if (tag === 'BUTTON' || tag === 'A') return;

            // Keep normal newline inside multiline <textarea> unless Shift+Enter is not intended;
            // users can Tab out or press Ctrl+Enter to save.
            if (tag === 'TEXTAREA') return;

            if (tag === 'INPUT' || tag === 'SELECT') {
                const inputType = tag === 'INPUT' ? (target.type || 'text').toLowerCase() : '';
                if (inputType === 'button' || inputType === 'submit' || inputType === 'reset') return;

                const fields = getEditableFields(scope);
                const idx = fields.indexOf(target);
                if (idx === -1) return;

                e.preventDefault();

                // Flush current value to Blazor before changing focus.
                try {
                    target.dispatchEvent(new Event('change', { bubbles: true }));
                } catch (_) { }

                if (e.shiftKey) {
                    if (idx > 0) {
                        focusElement(fields[idx - 1], true);
                    }
                    return;
                }

                if (idx < fields.length - 1) {
                    focusElement(fields[idx + 1], true);
                } else {
                    // On the final editable field, Enter submits via Save button!
                    const saveBtn = findSaveButton(scope, false);
                    if (saveBtn) {
                        flushValueAndClick(target, saveBtn);
                    }
                }
            }
        }
    }

    function scanNewNodes(mutations) {
        let modalOpened = null;
        let modalRemoved = false;
        let searchOpened = null;

        for (const m of mutations) {
            for (const node of m.addedNodes) {
                if (!(node instanceof Element)) continue;
                if (node.matches(MODAL_SELECTOR)) {
                    modalOpened = node;
                } else {
                    const nestedModal = node.querySelector && node.querySelector(MODAL_SELECTOR);
                    if (nestedModal) modalOpened = nestedModal;
                }

                if (node.matches('.hr-crud-search')) {
                    searchOpened = node;
                } else if (node.querySelector) {
                    const nestedSearch = node.querySelector('.hr-crud-search');
                    if (nestedSearch) searchOpened = nestedSearch;
                }
            }

            for (const node of m.removedNodes) {
                if (!(node instanceof Element)) continue;
                if (node.matches(MODAL_SELECTOR) || (node.querySelector && node.querySelector(MODAL_SELECTOR))) {
                    modalRemoved = true;
                }
            }
        }

        if (modalOpened && !focusedContainers.has(modalOpened)) {
            focusedContainers.add(modalOpened);
            if (document.activeElement && !modalOpened.contains(document.activeElement)) {
                lastTriggerElement = document.activeElement;
            }
            focusFirst(modalOpened, false);
        } else if (modalRemoved) {
            const remainingModals = document.querySelectorAll(MODAL_SELECTOR);
            if (remainingModals.length === 0 && lastTriggerElement && lastTriggerElement.isConnected) {
                const trigger = lastTriggerElement;
                lastTriggerElement = null;
                window.requestAnimationFrame(function () {
                    try { trigger.focus({ preventScroll: true }); } catch (_) { }
                });
            }
        } else if (searchOpened && !focusedContainers.has(searchOpened)) {
            focusedContainers.add(searchOpened);
            window.requestAnimationFrame(function () {
                focusElement(searchOpened, false);
            });
        }
    }

    function init() {
        document.addEventListener('keydown', handleKeyDown, true);

        const observer = new MutationObserver(scanNewNodes);
        if (document.body) {
            observer.observe(document.body, { childList: true, subtree: true });
        } else {
            document.addEventListener('DOMContentLoaded', function () {
                observer.observe(document.body, { childList: true, subtree: true });
            });
        }
    }

    init();

    return {
        focusFirst: focusFirst,
        focusFirstInvalid: focusFirstInvalid
    };
})();
