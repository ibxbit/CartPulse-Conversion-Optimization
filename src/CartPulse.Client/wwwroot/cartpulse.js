// CartPulse SPA interop helpers.
//
// Why this file exists:
//  - cartpulseDownloadFile: PDFs are streamed from an [Authorize] endpoint,
//    so a bare <a href> can't fetch them (browsers don't attach the Bearer
//    JWT to plain navigations). The SPA fetches with auth via .NET, then
//    hands the bytes here to trigger a save dialog without a server round-
//    trip that would 401.
//  - cartpulseOutsideClick: registers a document-level mousedown listener
//    that fires when a click lands OUTSIDE a tracked element. Used by the
//    NotificationBell to dismiss its panel.
(function () {
    if (window.cartpulseDownloadFile) return; // idempotent on hot reload

    window.cartpulseDownloadFile = function (filename, mime, base64Data) {
        try {
            const binary = atob(base64Data);
            const bytes = new Uint8Array(binary.length);
            for (let i = 0; i < binary.length; i++) {
                bytes[i] = binary.charCodeAt(i);
            }
            const blob = new Blob([bytes], { type: mime || "application/octet-stream" });
            const url = URL.createObjectURL(blob);
            const a = document.createElement("a");
            a.href = url;
            a.download = filename || "download";
            document.body.appendChild(a);
            a.click();
            // Defer revoke so the browser has time to actually start the save.
            setTimeout(function () {
                document.body.removeChild(a);
                URL.revokeObjectURL(url);
            }, 0);
            return true;
        } catch (e) {
            console.error("cartpulseDownloadFile failed:", e);
            return false;
        }
    };

    // Outside-click registry. Each registration carries a stable id, the root
    // element to test against, and a .NET callback to invoke on outside click.
    const outsideRegistry = new Map();

    function onDocumentMouseDown(ev) {
        for (const entry of outsideRegistry.values()) {
            const root = entry.root;
            if (!root) continue;
            if (root === ev.target) continue;
            if (root.contains && root.contains(ev.target)) continue;
            // Outside the tracked root — fire the .NET callback.
            try {
                entry.dotnetRef.invokeMethodAsync(entry.method);
            } catch (e) {
                // The component may have been disposed between registration
                // and click; that's fine.
                console.debug("outside-click invoke failed (likely disposed):", e);
            }
        }
    }

    window.cartpulseRegisterOutsideClick = function (rootElement, dotnetRef, method) {
        if (!rootElement || !dotnetRef) return null;
        const id = "ocl-" + Math.random().toString(36).slice(2) + "-" + Date.now();
        outsideRegistry.set(id, { root: rootElement, dotnetRef: dotnetRef, method: method || "OnOutsideClick" });
        if (outsideRegistry.size === 1) {
            document.addEventListener("mousedown", onDocumentMouseDown, true);
        }
        return id;
    };

    window.cartpulseUnregisterOutsideClick = function (id) {
        if (!id) return;
        outsideRegistry.delete(id);
        if (outsideRegistry.size === 0) {
            document.removeEventListener("mousedown", onDocumentMouseDown, true);
        }
    };
})();
