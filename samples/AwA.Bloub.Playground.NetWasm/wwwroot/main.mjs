let activeApp = null;

function hideOverlay() {
    const overlay = document.getElementById('loading');
    if (overlay) {
        requestAnimationFrame(() => {
            overlay.classList.add('hide');
            setTimeout(() => overlay.remove(), 220);
        });
    }
}

async function boot() {
    try {
        const mod = await import('./browser/AwA.Bloub.Playground.NetWasm.mjs');
        const heapState = (globalThis.__awauiNetWasmHeap = { buf: null, u8: null });
        const app = await mod.open();
        activeApp = app;
        globalThis.__awauiActiveApp = app;

        globalThis.getDotnetRuntime = () => ({
            localHeapViewU8() {
                if (heapState.buf === null || heapState.buf.byteLength === 0) {
                    app.SyncHeap();
                }
                return heapState.u8;
            },
            async getAssemblyExports(name) {
                if (name === 'AwAUI.Browser') {
                    return { AwAUI: { Browser: { Interop: { BrowserCallbacks: app } } } };
                }
                if (name === 'AwAUI.Rhi.WebGL') {
                    return { AwAUI: { Rhi: { WebGL: { Interop: { WebGLCallbacks: app } } } } };
                }
                return {};
            },
        });

        await app.start();
        hideOverlay();
    } catch (err) {
        console.error('Failed to start AwA.Bloub Playground (NetWasm):', err);
        const text = document.getElementById('loading-text');
        if (text) text.textContent = 'Failed to load AwA.Bloub Playground. Check console for details.';
    }
}

window.addEventListener('pagehide', () => {
    if (activeApp) {
        try { activeApp.stop(); } catch { /* ignore */ }
    }
});

boot();

if (/[?&]fps=1\b/i.test(location.search)) {
    const hud = document.createElement('div');
    hud.style.cssText = 'position:fixed;right:10px;bottom:10px;z-index:99999;padding:4px 8px;border-radius:6px;background:rgba(0,0,0,.72);color:#4ade80;font:600 12px/1.2 ui-monospace,monospace;pointer-events:none;font-variant-numeric:tabular-nums;';
    hud.textContent = '-- fps';
    document.body.appendChild(hud);
    let frames = 0;
    let last = performance.now();
    const tick = (now) => {
        frames++;
        const dt = now - last;
        if (dt >= 500) {
            const fps = Math.round((frames * 1000) / dt);
            hud.textContent = `${fps} fps · ${(dt / frames).toFixed(1)} ms`;
            frames = 0;
            last = now;
        }
        requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
}
