export function syncHeap(view) {
    const state = (globalThis.__awauiNetWasmHeap ??= { buf: null, u8: null });
    if (view.buffer !== state.buf) {
        state.buf = view.buffer;
        state.u8 = new Uint8Array(view.buffer);
    }
}
