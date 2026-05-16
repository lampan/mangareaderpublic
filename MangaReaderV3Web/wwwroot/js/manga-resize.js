window.mangaResize = {
    dotNetRef: null,
    isResizing: false,

    init: function (dotNetReference, handleId, containerId) {
        this.dotNetRef = dotNetReference;
        const handle = document.getElementById(handleId);
        const container = document.getElementById(containerId);

        if (!handle || !container) return;

        handle.addEventListener('mousedown', (e) => {
            this.isResizing = true;
            document.body.style.cursor = 'nwse-resize';
            // Scale and border effect during resize
            container.style.borderColor = 'var(--mud-palette-primary)';
            e.preventDefault();
        });

        window.addEventListener('mousemove', (e) => {
            if (!this.isResizing) return;

            const parentRect = container.parentElement.getBoundingClientRect();
            const parentCenterX = parentRect.left + (parentRect.width / 2);

            // Calculate width based on distance from center for 'margin: 0 auto' containers
            const halfWidth = Math.abs(e.clientX - parentCenterX);
            const totalWidthPx = halfWidth * 2;
            const newWidthPercent = Math.min(100, Math.max(50, (totalWidthPx / parentRect.width) * 100));

            this.dotNetRef.invokeMethodAsync('OnContainerResize', Math.round(newWidthPercent));
        });

        window.addEventListener('mouseup', () => {
            if (this.isResizing) {
                this.isResizing = false;
                document.body.style.cursor = 'default';
                container.style.borderColor = 'transparent';
                this.dotNetRef.invokeMethodAsync('OnResizeEnd');
            }
        });
    }
};
