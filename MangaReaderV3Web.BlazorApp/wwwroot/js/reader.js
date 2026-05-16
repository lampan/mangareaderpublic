window.reader = {
    keyboardHandler: null,
    wheelHandler: null,
    wheelThrottle: false,
    touchStartX: 0,
    touchStartY: 0,
    touchEndX: 0,
    touchEndY: 0,
    scrollHandler: null,
    lastScrollY: 0,
    scrollThrottle: false,
    autoScrollInterval: null,
    autoScrollAnchor: null,
    autoScrollIcon: null,
    wheelBoundaryTicks: 0,
    wheelBoundaryDirection: 0,
    wheelCooldownUntil: 0,
    wheelNavInFlight: false,
    wheelTargets: [],
    getWheelEnabled: function () {
        if (this.settings.enableWheelPageTurn !== undefined) return !!this.settings.enableWheelPageTurn;
        if (this.settings.EnableWheelPageTurn !== undefined) return !!this.settings.EnableWheelPageTurn;
        return true;
    },
    getWheelThreshold: function () {
        const raw = this.settings.wheelPageTurnThreshold ?? this.settings.WheelPageTurnThreshold ?? 3;
        return Math.max(1, parseInt(raw, 10) || 3);
    },

    // To prevent global scrollbars from appearing
    setOverflow: function (hidden) {
        if (hidden) {
            document.documentElement.style.overflow = 'hidden';
            document.body.style.overflow = 'hidden';
            // Allow pinch-zoom and pan on touch devices, but prevent page scroll
            document.body.style.touchAction = 'pan-x pan-y pinch-zoom';
        } else {
            document.documentElement.style.overflow = '';
            document.body.style.overflow = '';
            document.body.style.touchAction = '';
        }
    },

    registerListeners: function (dotNetRef, settings) {
        this.dotNetRef = dotNetRef;
        this.settings = settings || {};
        this.setupFullscreen();
        this.setupDragScroll();
        this.setupAutoscroll();
        this.registerKeyboard(dotNetRef);
        this.registerWheel(dotNetRef);
        this.registerTouch(dotNetRef);
        this.setOverflow(true);
    },

    updateSettings: function (settings) {
        this.settings = settings || {};
        this.resetWheelBoundary();
    },

    unregisterListeners: function () {
        this.unregisterKeyboard();
        this.unregisterWheel();
        this.unregisterTouch();
        this.unobservePages();
        this.setOverflow(false);
        this.cleanupAutoscroll();

        window.removeEventListener('mousemove', this.move);
        window.removeEventListener('mouseup', this.stopDragging);
        window.removeEventListener('touchmove', this.move);
        window.removeEventListener('touchend', this.stopDragging);

        const container = document.querySelector('.reader-container');
        if (container) {
            container.removeEventListener('mousedown', this.startDragging);
            container.removeEventListener('touchstart', this.startDragging);
            if (this.dragStartHandler) {
                container.removeEventListener('dragstart', this.dragStartHandler);
                this.dragStartHandler = null;
            }
        }
    },

    // --- Keyboard ---
    registerKeyboard: function (dotNetHelper) {
        if (this.keyboardHandler) this.unregisterKeyboard();
        this.keyboardHandler = (e) => {
            dotNetHelper.invokeMethodAsync('OnKeyDown', e.key);
        };
        window.addEventListener('keydown', this.keyboardHandler);
    },

    unregisterKeyboard: function () {
        if (this.keyboardHandler) {
            window.removeEventListener('keydown', this.keyboardHandler);
            this.keyboardHandler = null;
        }
    },

    // --- Wheel (Mouse) ---
    registerWheel: function (dotNetHelper) {
        this.unregisterWheel();

        const scrollTarget = document.querySelector('.reader-main');
        if (!scrollTarget) return;

        const overlay = document.querySelector('.click-zones-container');
        const targets = [scrollTarget];
        if (overlay && overlay !== scrollTarget) {
            targets.push(overlay);
        }
        this.wheelTargets = targets;

        this.wheelHandler = (e) => {
            if (!this.getWheelEnabled()) {
                this.resetWheelBoundary();
                return;
            }

            // Ignore pinch-zoom / modified wheel gestures.
            if (e.ctrlKey || e.metaKey) return;
            if (this.wheelNavInFlight) return;
            if (Date.now() < this.wheelCooldownUntil) return;

            const deltaY = e.deltaY || 0;
            if (deltaY === 0) return;

            const direction = deltaY > 0 ? 1 : -1;
            const atBottom = scrollTarget.scrollTop + scrollTarget.clientHeight >= scrollTarget.scrollHeight - 2;
            const atTop = scrollTarget.scrollTop <= 2;
            const atBoundary = direction > 0 ? atBottom : atTop;

            if (!atBoundary) {
                this.resetWheelBoundary();
                return;
            }

            if (this.wheelBoundaryDirection !== direction) {
                this.wheelBoundaryDirection = direction;
                this.wheelBoundaryTicks = 0;
            }

            this.wheelBoundaryTicks += 1;
            const threshold = this.getWheelThreshold();
            if (this.wheelBoundaryTicks < threshold) {
                return;
            }

            e.preventDefault();
            this.resetWheelBoundary();
            this.wheelNavInFlight = true;
            if (direction > 0) {
                dotNetHelper.invokeMethodAsync('NavigateNext').finally(() => {
                    this.wheelNavInFlight = false;
                    this.wheelCooldownUntil = Date.now() + 80;
                });
            } else {
                dotNetHelper.invokeMethodAsync('NavigatePrev').finally(() => {
                    this.wheelNavInFlight = false;
                    this.wheelCooldownUntil = Date.now() + 80;
                });
            }
        };

        for (const target of this.wheelTargets) {
            target.addEventListener('wheel', this.wheelHandler, { passive: false });
        }
    },

    unregisterWheel: function () {
        if (this.wheelHandler) {
            for (const target of this.wheelTargets) {
                target.removeEventListener('wheel', this.wheelHandler);
            }
            this.wheelHandler = null;
        }
        this.wheelTargets = [];
        this.resetWheelBoundary();
    },

    resetWheelBoundary: function () {
        this.wheelBoundaryTicks = 0;
        this.wheelBoundaryDirection = 0;
        this.wheelCooldownUntil = 0;
        this.wheelNavInFlight = false;
    },

    // --- Touch (Swipe) ---
    isPinching: false,
    touchCount: 0,

    registerTouch: function (dotNetHelper) {
        this.touchStartHandler = (e) => {
            this.touchCount = e.touches.length;
            if (e.touches.length > 1) {
                this.isPinching = true;
                return;
            }
            this.isPinching = false;
            this.touchStartX = e.changedTouches[0].screenX;
            this.touchStartY = e.changedTouches[0].screenY;
        };

        this.touchEndHandler = (e) => {
            if (this.isPinching || this.touchCount > 1) {
                this.isPinching = false;
                return;
            }
            this.touchEndX = e.changedTouches[0].screenX;
            this.touchEndY = e.changedTouches[0].screenY;
            this.handleSwipe(dotNetHelper);
        };

        document.addEventListener('touchstart', this.touchStartHandler, { passive: true });
        document.addEventListener('touchend', this.touchEndHandler, { passive: true });
    },

    unregisterTouch: function () {
        if (this.touchStartHandler) {
            document.removeEventListener('touchstart', this.touchStartHandler);
            this.touchStartHandler = null;
        }
        if (this.touchEndHandler) {
            document.removeEventListener('touchend', this.touchEndHandler);
            this.touchEndHandler = null;
        }
    },

    handleSwipe: function (dotNetHelper) {
        // Don't trigger swipe if we were dragging/panning or pinching
        if (this.hasMoved || this.isPinching) return;

        // Don't trigger swipe when in fullscreen (allow panning instead)
        if (document.fullscreenElement) return;

        const xDiff = this.touchStartX - this.touchEndX;
        const yDiff = this.touchStartY - this.touchEndY;

        if (Math.abs(xDiff) > 50 && Math.abs(yDiff) < 100) {
            if (xDiff > 0) {
                dotNetHelper.invokeMethodAsync('NavigateNext');
            } else {
                dotNetHelper.invokeMethodAsync('NavigatePrev');
            }
        }
    },

    // --- Page Tracking (Intersection Observer) ---
    observer: null,

    observePages: function (dotNetHelper) {
        this.unobservePages();

        this.observer = new IntersectionObserver((entries) => {
            entries.forEach(entry => {
                if (entry.isIntersecting) {
                    const pageNum = parseInt(entry.target.getAttribute('data-page-index'));
                    if (!isNaN(pageNum)) {
                        dotNetHelper.invokeMethodAsync('UpdateActivePage', pageNum);
                    }
                }
            });
        }, {
            root: document.querySelector('.reader-main'),
            threshold: 0.5
        });

        const images = document.querySelectorAll('.webtoon-reader-strip .reader-page-image');
        images.forEach(img => this.observer.observe(img));
    },

    unobservePages: function () {
        if (this.observer) {
            this.observer.disconnect();
            this.observer = null;
        }
    },

    // --- Wake Lock ---
    wakeLock: null,

    requestWakeLock: async function () {
        try {
            if ('wakeLock' in navigator) {
                this.wakeLock = await navigator.wakeLock.request('screen');
                console.log('Wake Lock active');
                this.wakeLock.addEventListener('release', () => {
                    console.log('Wake Lock released');
                    this.wakeLock = null;
                });
                document.addEventListener('visibilitychange', this.handleVisibilityChange);
            }
        } catch (err) {
            console.error(`Wake Lock failed: ${err.name}, ${err.message}`);
        }
    },

    releaseWakeLock: async function () {
        if (this.wakeLock !== null) {
            await this.wakeLock.release();
            this.wakeLock = null;
        }
        document.removeEventListener('visibilitychange', this.handleVisibilityChange);
    },

    handleVisibilityChange: async function () {
        if (window.reader.wakeLock !== null && document.visibilityState === 'visible') {
            await window.reader.requestWakeLock();
        }
    },

    // --- Drag-to-Scroll ---
    isDragging: false,
    startX: 0,
    startY: 0,
    startScrollLeft: 0,
    startScrollTop: 0,
    dragThreshold: 5,
    hasMoved: false,

    setupDragScroll: function () {
        const container = document.querySelector('.reader-container');
        const scrollTarget = document.querySelector('.reader-main');
        if (!container || !scrollTarget) return;

        // Prevent native image dragging
        this.dragStartHandler = (e) => {
            e.preventDefault();
            return false;
        };
        container.addEventListener('dragstart', this.dragStartHandler);

        const startDragging = (e) => {
            if (e.type === 'mousedown' && e.button !== 0) return;

            const pageX = e.pageX || (e.touches ? e.touches[0].pageX : 0);
            const pageY = e.pageY || (e.touches ? e.touches[0].pageY : 0);
            this.isDragging = true;
            this.startX = pageX;
            this.startY = pageY;
            this.startScrollLeft = scrollTarget.scrollLeft;
            this.startScrollTop = scrollTarget.scrollTop;
            this.hasMoved = false;

            if (e.type === 'mousedown') {
                scrollTarget.style.cursor = 'grabbing';
                document.body.style.userSelect = 'none';
            }
        };

        const stopDragging = (e) => {
            if (!this.isDragging) return;
            this.isDragging = false;
            scrollTarget.style.cursor = 'default';
            document.body.style.userSelect = '';

            if (this.hasMoved) {
                const preventClick = (clickEvent) => {
                    clickEvent.stopImmediatePropagation();
                    clickEvent.preventDefault();
                    window.removeEventListener('click', preventClick, true);
                };
                window.addEventListener('click', preventClick, true);
                setTimeout(() => {
                    window.removeEventListener('click', preventClick, true);
                    this.hasMoved = false;
                }, 50);
            }
        };

        const move = (e) => {
            if (e.type === 'mousemove' && e.buttons === 0) {
                if (this.isDragging) stopDragging(e);
                return;
            }

            if (!this.isDragging) return;

            const pageX = e.pageX || (e.touches ? e.touches[0].pageX : 0);
            const pageY = e.pageY || (e.touches ? e.touches[0].pageY : 0);
            const walkX = (pageX - this.startX);
            const walkY = (pageY - this.startY);

            if (Math.abs(walkX) > this.dragThreshold || Math.abs(walkY) > this.dragThreshold) {
                this.hasMoved = true;
                scrollTarget.scrollLeft = this.startScrollLeft - walkX;
                scrollTarget.scrollTop = this.startScrollTop - walkY;
                if (e.cancelable && e.type !== 'touchmove') e.preventDefault();
            }
        };

        this.startDragging = startDragging; // Store refs for cleanup
        this.stopDragging = stopDragging;
        this.move = move;

        container.addEventListener('mousedown', startDragging);
        window.addEventListener('mousemove', move);
        window.addEventListener('mouseup', stopDragging);
        container.addEventListener('touchstart', startDragging, { passive: true });
        window.addEventListener('touchmove', move, { passive: false });
        window.addEventListener('touchend', stopDragging, { passive: true });
    },

    // --- Fullscreen API ---
    setupFullscreen: function () {
        document.addEventListener('fullscreenchange', () => {
            const isFullscreen = !!document.fullscreenElement;
            const readerMain = document.querySelector('.reader-main');

            // Manage touch gestures based on fullscreen state
            if (readerMain) {
                if (isFullscreen) {
                    readerMain.style.touchAction = 'pan-x pan-y pinch-zoom';
                    readerMain.style.overflow = 'auto';
                    readerMain.style.webkitOverflowScrolling = 'touch';
                } else {
                    readerMain.style.touchAction = '';
                    readerMain.style.overflow = '';
                    readerMain.style.webkitOverflowScrolling = '';
                }
            }

            if (this.dotNetRef) {
                this.dotNetRef.invokeMethodAsync('OnFullscreenChanged', isFullscreen);
            }
        });

        // Listen on the container to catch interactions from overlays (click zones) as well
        const container = document.querySelector('.reader-container');
        if (container) {
            let lastClickTime = 0;
            const threshold = 300; // Tighter double click timing (default is usually ~500ms)

            container.addEventListener('click', (e) => {
                if (!this.settings.doubleClickFullscreen) return;

                // Ignore if clicking a button or interactive element, or if within navigation zones (left/right)
                if (e.target.closest('button') ||
                    e.target.closest('a') ||
                    e.target.closest('.mud-button-root') ||
                    e.target.classList.contains('zone-left') ||
                    e.target.classList.contains('zone-right')) return;

                const currentTime = new Date().getTime();
                const clickDiff = currentTime - lastClickTime;

                if (clickDiff < threshold && clickDiff > 0) {
                    // Double click detected
                    this.toggleFullscreen(!document.fullscreenElement);
                    lastClickTime = 0; // Reset
                } else {
                    lastClickTime = currentTime;
                }
            });
        }
    },

    toggleFullscreen: function (requestedState) {
        const elem = document.querySelector('.reader-container') || document.documentElement;
        const readerMain = document.querySelector('.reader-main');

        if (requestedState && !document.fullscreenElement) {
            elem.requestFullscreen().catch(err => {
                console.error(`Error attempting to enable fullscreen: ${err.message}`);
            });
            // Enable touch gestures for pinch-zoom/pan in fullscreen
            if (readerMain) {
                readerMain.style.touchAction = 'pan-x pan-y pinch-zoom';
                readerMain.style.overflow = 'auto';
                readerMain.style.webkitOverflowScrolling = 'touch';
            }
        } else if (!requestedState && document.fullscreenElement) {
            document.exitFullscreen();
            // Reset touch handling when exiting fullscreen
            if (readerMain) {
                readerMain.style.touchAction = '';
                readerMain.style.overflow = '';
                readerMain.style.webkitOverflowScrolling = '';
            }
        }
    },

    // --- Middle-Click Autoscroll ---
    blockNativeScrollHandler: null,
    blockAuxclickHandler: null,

    setupAutoscroll: function () {
        const container = document.querySelector('.reader-main');
        if (!container) return;

        let isMiddleDown = false;
        let didMoveWhileDown = false;

        // Store reference for cleanup
        this.blockNativeScrollHandler = (e) => {
            if (e.button === 1) {
                e.preventDefault();
                return false;
            }
        };
        this.blockAuxclickHandler = this.blockNativeScrollHandler;

        window.addEventListener('mousedown', this.blockNativeScrollHandler, { passive: false, capture: true });
        window.addEventListener('auxclick', this.blockAuxclickHandler, { passive: false, capture: true });

        window.addEventListener('mousedown', (e) => {
            const isReaderClick = e.target.closest('.reader-main') || e.target.closest('.click-zones-container');
            if (!isReaderClick) return;

            if (e.button === 1) { // Middle click
                e.preventDefault();

                if (this.autoScrollInterval) {
                    this.stopAutoscroll();
                    return;
                }

                isMiddleDown = true;
                didMoveWhileDown = false;
                this.startAutoscroll(e, container);
            } else if (this.autoScrollInterval) {
                this.stopAutoscroll();
            }
        });

        window.addEventListener('mouseup', (e) => {
            if (e.button === 1 && isMiddleDown) {
                isMiddleDown = false;
                if (didMoveWhileDown) {
                    this.stopAutoscroll();
                }
            }
        });

        window.addEventListener('mousemove', (e) => {
            if (isMiddleDown) {
                const dx = e.clientX - (this.autoScrollAnchor ? this.autoScrollAnchor.x : 0);
                const dy = e.clientY - (this.autoScrollAnchor ? this.autoScrollAnchor.y : 0);
                if (Math.abs(dx) > 15 || Math.abs(dy) > 15) {
                    didMoveWhileDown = true;
                }
            }
        });

        window.addEventListener('keydown', (e) => {
            if (this.autoScrollInterval) this.stopAutoscroll();
        });
    },

    startAutoscroll: function (e, container) {
        this.autoScrollAnchor = { x: e.clientX, y: e.clientY };

        this.autoScrollIcon = document.createElement('div');
        this.autoScrollIcon.className = 'autoscroll-icon';
        this.autoScrollIcon.innerHTML = '●';
        this.autoScrollIcon.style.left = `${e.clientX - 10}px`;
        this.autoScrollIcon.style.top = `${e.clientY - 10}px`;
        document.body.appendChild(this.autoScrollIcon);

        let lastMouseY = e.clientY;
        let lastMouseX = e.clientX;

        const onMouseMove = (moveEvent) => {
            lastMouseY = moveEvent.clientY;
            lastMouseX = moveEvent.clientX;
        };
        window.addEventListener('mousemove', onMouseMove);

        const scrollLoop = () => {
            if (!this.autoScrollInterval) return;
            const deltaY = lastMouseY - this.autoScrollAnchor.y;
            const deltaX = lastMouseX - this.autoScrollAnchor.x;

            if (Math.abs(deltaY) > 5) {
                const speedY = deltaY / 10;
                container.scrollTop += speedY;
            }
            if (Math.abs(deltaX) > 5) {
                const speedX = deltaX / 10;
                container.scrollLeft += speedX;
            }
            this.autoScrollInterval = requestAnimationFrame(scrollLoop);
        };

        this.autoScrollInterval = requestAnimationFrame(scrollLoop);
        this.autoScrollCleanup = () => {
            window.removeEventListener('mousemove', onMouseMove);
        };
    },

    stopAutoscroll: function () {
        if (this.autoScrollInterval) {
            cancelAnimationFrame(this.autoScrollInterval);
            this.autoScrollInterval = null;
        }
        if (this.autoScrollIcon) {
            this.autoScrollIcon.remove();
            this.autoScrollIcon = null;
        }
        if (this.autoScrollCleanup) this.autoScrollCleanup();
    },

    cleanupAutoscroll: function () {
        this.stopAutoscroll();
        // Remove the global event listeners that block native middle-click scrolling
        if (this.blockNativeScrollHandler) {
            window.removeEventListener('mousedown', this.blockNativeScrollHandler, { capture: true });
            this.blockNativeScrollHandler = null;
        }
        if (this.blockAuxclickHandler) {
            window.removeEventListener('auxclick', this.blockAuxclickHandler, { capture: true });
            this.blockAuxclickHandler = null;
        }
    },

    getImageDimensions: function () {
        // Try to find the first visible image or just the first image
        const imgs = document.querySelectorAll('.reader-page-image');
        if (imgs && imgs.length > 0) {
            // Find first visible one if possible, otherwise first one
            // Simple check: first one is usually good enough for "Current Settings"
            const img = imgs[0];
            return { width: Math.round(img.getBoundingClientRect().width), height: Math.round(img.getBoundingClientRect().height) };
        }
        return { width: 0, height: 0 };
    }
};
