window.htmxReader = (() => {
    const settingsKey = "htmx_reader_settings_v1";
    const progressPrefix = "htmx_reader_progress_";

    const state = {
        mangaId: 0,
        currentPage: 1,
        totalPages: 1,
        title: "",
        pageImageUrlPrefix: "",
        canSyncProgress: true,
        navToken: 0,
        progressSyncTimer: null,
        lastProgressReportAt: 0,
        wheelTicks: 0,
        wheelDirection: 0,
        wheelCooldownUntil: 0,
        isNavigating: false,
        touchStartX: 0,
        touchStartY: 0,
        settings: {
            rtl: false,
            invertZones: false,
            wheelEnabled: true,
            wheelThreshold: 3,
            fitMode: "contain",
            background: "black",
            uiOpacity: 88
        }
    };

    const dom = {};
    const pageCache = new Map(); // page -> { url?: string, promise?: Promise<string | null> }

    function $(id) {
        return document.getElementById(id);
    }

    function readSettings() {
        try {
            const raw = localStorage.getItem(settingsKey);
            if (!raw) return;
            const parsed = JSON.parse(raw);
            if (parsed && typeof parsed === "object") {
                state.settings = { ...state.settings, ...parsed };
                state.settings.wheelThreshold = clampInt(state.settings.wheelThreshold, 1, 20, 3);
            }
        } catch {
            // no-op
        }
    }

    function persistSettings() {
        localStorage.setItem(settingsKey, JSON.stringify(state.settings));
    }

    function persistProgress() {
        localStorage.setItem(`${progressPrefix}${state.mangaId}`, String(state.currentPage));
    }

    function applySettings() {
        dom.main.classList.remove("fit-width", "fit-height", "original");
        if (state.settings.fitMode === "fit-width") dom.main.classList.add("fit-width");
        if (state.settings.fitMode === "fit-height") dom.main.classList.add("fit-height");
        if (state.settings.fitMode === "original") dom.main.classList.add("original");

        dom.shell.classList.remove("bg-theme", "bg-white", "bg-black");
        dom.shell.classList.add(`bg-${state.settings.background}`);

        const label = state.settings.rtl ? "RTL" : "LTR";
        dom.directionBtn.textContent = label;
        dom.directionBtn.title = state.settings.rtl
            ? "Reading direction: Right to Left"
            : "Reading direction: Left to Right";

        const opacity = clampInt(state.settings.uiOpacity, 20, 100, 88);
        document.documentElement.style.setProperty("--reader-ui-opacity", opacity + "%");
        if (dom.settingUiOpacityLabel) dom.settingUiOpacityLabel.textContent = String(opacity);
    }

    function syncSettingsUi() {
        dom.settingRtl.checked = !!state.settings.rtl;
        dom.settingInvertZones.checked = !!state.settings.invertZones;
        dom.settingWheelEnable.checked = !!state.settings.wheelEnabled;
        dom.settingWheelThreshold.value = String(state.settings.wheelThreshold);
        dom.settingWheelThreshold.disabled = !state.settings.wheelEnabled;
        dom.settingFitMode.value = state.settings.fitMode;
        dom.settingBackground.value = state.settings.background;
        dom.settingUiOpacity.value = String(state.settings.uiOpacity ?? 88);
    }

    function wireSettingsUi() {
        dom.settingRtl.addEventListener("change", () => {
            state.settings.rtl = dom.settingRtl.checked;
            applySettings();
            persistSettings();
        });
        dom.settingInvertZones.addEventListener("change", () => {
            state.settings.invertZones = dom.settingInvertZones.checked;
            persistSettings();
        });
        dom.settingWheelEnable.addEventListener("change", () => {
            state.settings.wheelEnabled = dom.settingWheelEnable.checked;
            dom.settingWheelThreshold.disabled = !state.settings.wheelEnabled;
            persistSettings();
        });
        dom.settingWheelThreshold.addEventListener("change", () => {
            state.settings.wheelThreshold = clampInt(dom.settingWheelThreshold.value, 1, 20, 3);
            dom.settingWheelThreshold.value = String(state.settings.wheelThreshold);
            persistSettings();
        });
        dom.settingFitMode.addEventListener("change", () => {
            state.settings.fitMode = dom.settingFitMode.value;
            applySettings();
            persistSettings();
        });
        dom.settingBackground.addEventListener("change", () => {
            state.settings.background = dom.settingBackground.value;
            applySettings();
            persistSettings();
        });
        dom.settingUiOpacity.addEventListener("input", () => {
            state.settings.uiOpacity = clampInt(dom.settingUiOpacity.value, 20, 100, 88);
            applySettings();
            persistSettings();
        });

        dom.settingsBtn.addEventListener("click", () => {
            if (typeof dom.settingsDialog.showModal === "function") {
                dom.settingsDialog.showModal();
            } else {
                dom.settingsDialog.setAttribute("open", "");
            }
        });
        dom.settingsClose.addEventListener("click", () => dom.settingsDialog.close());
    }

    function wireNavigation() {
        dom.slider.addEventListener("input", () => {
            dom.counterBottom.textContent = `${dom.slider.value} / ${state.totalPages}`;
        });
        dom.slider.addEventListener("change", () => navigateTo(clampInt(dom.slider.value, 1, state.totalPages, 1)));

        dom.directionBtn.addEventListener("click", () => {
            state.settings.rtl = !state.settings.rtl;
            dom.settingRtl.checked = state.settings.rtl;
            applySettings();
            persistSettings();
        });

        dom.zoneMid.addEventListener("click", toggleUi);
        dom.zoneLeft.addEventListener("click", () => handleZoneClick(false));
        dom.zoneRight.addEventListener("click", () => handleZoneClick(true));

        window.addEventListener("keydown", onKeyDown);
        dom.main.addEventListener("wheel", onWheel, { passive: false });
        dom.main.addEventListener("touchstart", onTouchStart, { passive: true });
        dom.main.addEventListener("touchend", onTouchEnd, { passive: true });
        window.addEventListener("popstate", onPopState);
    }

    function onPopState() {
        const page = parsePageFromPath() ?? state.currentPage;
        setPage(page, false);
    }

    function onWheel(e) {
        if (!state.settings.wheelEnabled) {
            resetWheelCounter();
            return;
        }
        if (e.ctrlKey || e.metaKey) return;
        if (state.isNavigating) return;
        if (Date.now() < state.wheelCooldownUntil) return;

        const dy = e.deltaY || 0;
        if (dy === 0) return;

        const direction = dy > 0 ? 1 : -1;
        const atTop = dom.main.scrollTop <= 2;
        const atBottom = dom.main.scrollTop + dom.main.clientHeight >= dom.main.scrollHeight - 2;
        const atBoundary = direction > 0 ? atBottom : atTop;
        if (!atBoundary) {
            resetWheelCounter();
            return;
        }

        if (state.wheelDirection !== direction) {
            state.wheelDirection = direction;
            state.wheelTicks = 0;
        }

        state.wheelTicks += 1;
        if (state.wheelTicks < state.settings.wheelThreshold) return;

        e.preventDefault();
        state.wheelCooldownUntil = Date.now() + 80;
        resetWheelCounter();
        navigateBy(direction > 0 ? 1 : -1);
        dom.main.scrollTop = direction > 0 ? 0 : dom.main.scrollHeight;
    }

    function onTouchStart(e) {
        if (!e.changedTouches || e.changedTouches.length === 0) return;
        state.touchStartX = e.changedTouches[0].clientX;
        state.touchStartY = e.changedTouches[0].clientY;
    }

    function onTouchEnd(e) {
        if (!e.changedTouches || e.changedTouches.length === 0) return;
        const dx = e.changedTouches[0].clientX - state.touchStartX;
        const dy = e.changedTouches[0].clientY - state.touchStartY;
        if (Math.abs(dx) < 40 || Math.abs(dx) < Math.abs(dy)) return;

        const swipedRight = dx > 0;
        const visualRightActionIsNext = state.settings.rtl;
        const isNext = swipedRight ? !visualRightActionIsNext : visualRightActionIsNext;
        navigateBy(isNext ? 1 : -1);
    }

    function resetWheelCounter() {
        state.wheelTicks = 0;
        state.wheelDirection = 0;
    }

    function onKeyDown(e) {
        if (e.key === "f" || e.key === "F") {
            toggleFullscreen();
            return;
        }
        if (e.key === "Escape") {
            window.location.href = detailsPathForCurrentHost();
            return;
        }

        const nextKey = e.key === "ArrowRight" || e.key === "d" || e.key === "D" || e.key === " ";
        const prevKey = e.key === "ArrowLeft" || e.key === "a" || e.key === "A";
        if (!nextKey && !prevKey) return;

        e.preventDefault();
        if (nextKey) {
            state.settings.rtl ? navigateBy(-1) : navigateBy(1);
        } else {
            state.settings.rtl ? navigateBy(1) : navigateBy(-1);
        }
    }

    function handleZoneClick(clickedRight) {
        let isNext = clickedRight;
        if (state.settings.rtl) isNext = !isNext;
        if (state.settings.invertZones) isNext = !isNext;
        navigateBy(isNext ? 1 : -1);
    }

    function toggleUi() {
        dom.topbar.classList.toggle("hidden");
        dom.bottombar.classList.toggle("hidden");
    }

    function updateUiCounters() {
        dom.counterTop.textContent = `Page ${state.currentPage} of ${state.totalPages}`;
        dom.counterBottom.textContent = `${state.currentPage} / ${state.totalPages}`;
        dom.slider.max = String(state.totalPages);
        dom.slider.value = String(state.currentPage);
    }

    function setPage(page, pushHistory) {
        const nextPage = clampInt(page, 1, state.totalPages, state.currentPage);
        if (nextPage === state.currentPage) return;
        state.isNavigating = true;
        state.currentPage = nextPage;

        loadCurrentPageImage(nextPage);
        updateUiCounters();
        preloadAround(nextPage);
        persistProgress();
        scheduleProgressSync();

        if (pushHistory) {
            history.pushState({ page: nextPage }, "", currentPathWithPage(nextPage));
        }
    }

    function navigateTo(page) {
        setPage(page, true);
    }

    function navigateBy(delta) {
        navigateTo(state.currentPage + delta);
    }

    function imageUrl(page) {
        return `${state.pageImageUrlPrefix}${page}`;
    }

    async function ensurePageUrl(page) {
        const existing = pageCache.get(page);
        if (existing?.url) return existing.url;
        if (existing?.promise) return existing.promise;

        const promise = fetch(imageUrl(page), {
            method: "GET",
            credentials: "same-origin"
        })
            .then(async response => {
                if (!response.ok) return null;
                const blob = await response.blob();
                const objUrl = URL.createObjectURL(blob);
                pageCache.set(page, { url: objUrl });
                return objUrl;
            })
            .catch(() => null)
            .finally(() => {
                const current = pageCache.get(page);
                if (!current) return;
                if (current.promise && !current.url) pageCache.delete(page);
                else if (current.url) pageCache.set(page, { url: current.url });
            });

        pageCache.set(page, { promise });
        return promise;
    }

    function loadCurrentPageImage(page) {
        const token = ++state.navToken;
        const existing = pageCache.get(page);

        if (existing?.url) {
            dom.img.src = existing.url;
            dom.img.alt = `Page ${page}`;
            showLoading(false);
            return;
        }

        showLoading(true);
        ensurePageUrl(page).then(url => {
            if (token !== state.navToken) return;
            dom.img.src = url || imageUrl(page);
            dom.img.alt = `Page ${page}`;
            if (!url) {
                // Fallback path relies on image load/error events for loader hiding.
                return;
            }
            showLoading(false);
        });
    }

    function preloadAround(center) {
        // Forward-biased: readers flip forward more than backward
        const backWindow = 2;
        const forwardWindow = 6;
        for (let p = center - backWindow; p <= center + forwardWindow; p++) {
            if (p < 1 || p > state.totalPages || p === center) continue;
            ensurePageUrl(p);
        }

        // Keep a wider zone to avoid re-fetching on small backward navigation
        for (const [page, entry] of [...pageCache.entries()]) {
            if (Math.abs(page - center) <= 10) continue;
            if (entry.url) URL.revokeObjectURL(entry.url);
            pageCache.delete(page);
        }
    }

    function clearPageCache() {
        for (const [, entry] of pageCache.entries()) {
            if (entry.url) URL.revokeObjectURL(entry.url);
        }
        pageCache.clear();
    }

    function scheduleProgressSync() {
        if (!state.canSyncProgress) return;
        if (state.progressSyncTimer) {
            window.clearTimeout(state.progressSyncTimer);
        }

        state.progressSyncTimer = window.setTimeout(() => {
            syncProgress(false);
        }, 900);
    }

    async function syncProgress(useKeepAlive) {
        if (!state.canSyncProgress) return;
        if (state.progressSyncTimer) {
            window.clearTimeout(state.progressSyncTimer);
            state.progressSyncTimer = null;
        }

        const now = Date.now();
        const secondsSinceLast = state.lastProgressReportAt > 0
            ? Math.max(1, Math.floor((now - state.lastProgressReportAt) / 1000))
            : null;
        state.lastProgressReportAt = now;

        const payload = JSON.stringify({
            currentPage: state.currentPage,
            sessionDurationSeconds: secondsSinceLast
        });
        const endpoint = `${window.location.pathname}?handler=SyncProgress`;

        try {
            const response = await fetch(endpoint, {
                method: "PUT",
                headers: { "Content-Type": "application/json" },
                body: payload,
                credentials: "same-origin",
                keepalive: useKeepAlive
            });

            if (response.status === 401 || response.status === 403) {
                // Anonymous/expired session: stop future progress sync attempts.
                state.canSyncProgress = false;
            }
        } catch {
            // Best effort only, keep reader interaction fast.
        }
    }

    function showLoading(loading) {
        dom.loader.classList.toggle("hidden", !loading);
    }

    function wireImageEvents() {
        dom.img.addEventListener("load", () => {
            state.isNavigating = false;
            showLoading(false);
        });
        dom.img.addEventListener("error", () => {
            state.isNavigating = false;
            showLoading(false);
        });
    }

    function currentPathWithPage(page) {
        return window.location.pathname.replace(/\/\d+$/, `/${page}`);
    }

    function detailsPathForCurrentHost() {
        const segments = window.location.pathname.split("/").filter(Boolean);
        const readIndex = segments.findIndex(s => s.toLowerCase() === "read");
        const basePrefix = readIndex > 0 ? `/${segments.slice(0, readIndex).join("/")}` : "";
        return `${basePrefix}/manga/detail/${state.mangaId}`;
    }

    function parsePageFromPath() {
        const m = window.location.pathname.match(/\/(\d+)$/);
        return m ? parseInt(m[1], 10) : null;
    }

    function toggleFullscreen() {
        if (!document.fullscreenElement) {
            document.documentElement.requestFullscreen();
        } else {
            document.exitFullscreen();
        }
    }

    function clampInt(value, min, max, fallback) {
        const parsed = parseInt(String(value), 10);
        if (Number.isNaN(parsed)) return fallback;
        return Math.min(max, Math.max(min, parsed));
    }

    function promptResumeFromSaved() {
        const raw = localStorage.getItem(`${progressPrefix}${state.mangaId}`);
        if (!raw) return;
        const saved = clampInt(raw, 1, state.totalPages, state.currentPage);
        if (saved <= 1 || saved === state.currentPage || state.currentPage !== 1) return;

        if (window.confirm(`Resume from page ${saved}?`)) {
            navigateTo(saved);
        }
    }

    function captureDom() {
        dom.shell = document.querySelector(".reader-shell");
        dom.topbar = document.querySelector(".reader-topbar");
        dom.bottombar = $("reader-bottombar");
        dom.main = $("reader-main");
        dom.img = $("reader-image");
        dom.loader = $("reader-loader");
        dom.counterTop = $("reader-counter-top");
        dom.counterBottom = $("reader-counter-bottom");
        dom.slider = $("reader-page-slider");
        dom.directionBtn = $("reader-direction-btn");
        dom.zoneLeft = $("zone-left");
        dom.zoneMid = $("zone-mid");
        dom.zoneRight = $("zone-right");
        dom.settingsBtn = $("reader-settings-btn");
        dom.fullscreenBtn = $("reader-fullscreen-btn");
        dom.settingsDialog = $("reader-settings");
        dom.settingsClose = $("reader-settings-close");
        dom.settingRtl = $("setting-rtl");
        dom.settingInvertZones = $("setting-invert-zones");
        dom.settingWheelEnable = $("setting-wheel-enable");
        dom.settingWheelThreshold = $("setting-wheel-threshold");
        dom.settingFitMode = $("setting-fit-mode");
        dom.settingBackground = $("setting-background");
        dom.settingUiOpacity = $("setting-ui-opacity");
        dom.settingUiOpacityLabel = $("setting-ui-opacity-label");
    }

    function init(config) {
        state.mangaId = config.mangaId;
        state.currentPage = config.page;
        state.totalPages = config.totalPages;
        state.title = config.title || "Manga Reader";
        state.pageImageUrlPrefix = typeof config.pageImageUrlPrefix === "string" && config.pageImageUrlPrefix.length > 0
            ? config.pageImageUrlPrefix
            : `${window.location.origin}/api/Manga/${config.mangaId}/page/`;
        state.canSyncProgress = config.canSyncProgress !== false;

        captureDom();
        readSettings();
        applySettings();
        syncSettingsUi();
        wireSettingsUi();
        wireNavigation();
        wireImageEvents();
        updateUiCounters();
        preloadAround(state.currentPage);
        promptResumeFromSaved();
        persistProgress();
        state.lastProgressReportAt = Date.now();
        if (state.canSyncProgress) {
            syncProgress(false);
        }

        dom.fullscreenBtn.addEventListener("click", toggleFullscreen);
        window.addEventListener("beforeunload", () => {
            if (state.canSyncProgress) syncProgress(true);
            clearPageCache();
        });
        document.addEventListener("visibilitychange", () => {
            if (document.visibilityState === "hidden") {
                if (state.canSyncProgress) syncProgress(true);
            }
        });
    }

    return { init };
})();
