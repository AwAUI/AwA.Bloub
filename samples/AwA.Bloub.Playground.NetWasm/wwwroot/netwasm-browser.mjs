export * from './awaui-browser.js';

export function usesMacShortcuts() {
    const platform = navigator.userAgentData?.platform || navigator.platform;
    return /^(Mac|iPhone|iPad|iPod|iOS)/i.test(platform);
}

export function getLocationSearch() {
    return typeof location !== 'undefined' && typeof location.search === 'string'
        ? location.search
        : '';
}

export function getLocationPathname() {
    return typeof location !== 'undefined' && typeof location.pathname === 'string'
        ? location.pathname
        : '';
}

let clockRafId = 0;
const clockTimers = new Map();

export function scheduleClockRaf() {
    if (clockRafId) return;
    clockRafId = requestAnimationFrame(() => {
        clockRafId = 0;
        const app = globalThis.__awauiActiveApp;
        if (app && typeof app.onClockRaf === 'function') {
            app.onClockRaf();
        }
    });
}

export function cancelClockRaf() {
    if (clockRafId) {
        cancelAnimationFrame(clockRafId);
        clockRafId = 0;
    }
}

export function scheduleClockTimer(id, delayMs) {
    const handle = setTimeout(() => {
        clockTimers.delete(id);
        const app = globalThis.__awauiActiveApp;
        if (app && typeof app.onClockTimer === 'function') {
            app.onClockTimer(id);
        }
    }, Math.max(0, delayMs | 0));
    clockTimers.set(id, handle);
}

export function cancelClockTimer(id) {
    const handle = clockTimers.get(id);
    if (handle !== undefined) {
        clearTimeout(handle);
        clockTimers.delete(id);
    }
}
