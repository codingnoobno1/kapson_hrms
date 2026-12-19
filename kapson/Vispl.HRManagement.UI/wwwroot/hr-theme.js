window.hrTheme = (function () {
    const STORAGE_KEY = 'vispl_hr_theme_v1';

    function applyVars(payload) {
        if (!payload || !payload.vars) return;
        const root = document.documentElement;
        for (const [k, v] of Object.entries(payload.vars)) {
            root.style.setProperty(k, v);
        }
        root.setAttribute('data-hr-theme', payload.key || 'classic-royal');
        root.setAttribute('data-hr-dark', payload.isDark ? 'true' : 'false');
    }

    return {
        apply: function (payload, persistCache) {
            applyVars(payload);
            if (persistCache) {
                try {
                    localStorage.setItem(STORAGE_KEY, JSON.stringify(payload));
                } catch (_) {
                    // Storage may be unavailable in private browsing.
                }
            }
        },
        clearCache: function () {
            try {
                localStorage.removeItem(STORAGE_KEY);
            } catch (_) { }
        }
    };
})();

window.hrNav = (function () {
    let escListener = null;

    return {
        bindEscape: function (dotNetRef) {
            this.unbindEscape();
            escListener = function (event) {
                if (event.key === 'Escape' && dotNetRef) {
                    dotNetRef.invokeMethodAsync('HandleEscapeKey').catch(function () { });
                }
            };
            document.addEventListener('keydown', escListener);
        },
        unbindEscape: function () {
            if (escListener) {
                document.removeEventListener('keydown', escListener);
                escListener = null;
            }
        }
    };
})();
