using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using AwA.Bloub.Playground;
using AwA.Bloub.Playground.NetWasm.Bridge;
using AwAUI.Browser;
using AwAUI.Browser.Interop;
using AwAUI.Graphics;
using AwAUI.Render;
using AwAUI.Rhi.WebGL;
using AwAUI.Text;
using AwAUI.UI;

namespace AwA.Bloub.Playground.NetWasm;

/// <summary>
/// NetWasm page module entry point: invoked by <c>main.mjs</c> to mount <see cref="BloubPlaygroundApp"/>
/// on the full-viewport canvas and cleanly tear down on pagehide.
/// </summary>
public static partial class Program
{
    private static IDisposable? s_session;
    private static RenderBackend? s_backend;
    private static BrowserVsyncClock? s_clock;

    [JSExport("onClockRaf")]
    public static void OnClockRaf() => BrowserVsyncClock.DispatchRaf();

    [JSExport("onClockTimer")]
    public static void OnClockTimer(int id) => BrowserVsyncClock.DispatchTimer(id);

    [JSExport("start")]
    public static async Task Start()
    {
        NetWasmHeap.EnsureSynced();

        // WebAssembly's runtime OS does not identify the user's keyboard conventions.
        Shortcuts.UseMacConventions = BrowserInterop.UsesMacShortcuts();
        string search = BrowserInterop.GetLocationSearch();
        bool useWebGL = search.IndexOf("renderer=software", StringComparison.OrdinalIgnoreCase) < 0
            && search.IndexOf("renderer=canvas", StringComparison.OrdinalIgnoreCase) < 0;
        bool dark = !search.Contains("theme=light", StringComparison.OrdinalIgnoreCase)
            && !search.Contains("dark=0", StringComparison.OrdinalIgnoreCase);

        var textEngine = CreateTextEngine();
        var platform = await BrowserPlatform.CreateAsync().ConfigureAwait(true);
        var window = platform.AttachCanvas("app", new BrowserWindowOptions
        {
            WebGL = useWebGL,
            UseCoalescedEvents = false,
        });

        s_backend = useWebGL
            ? await WebGLRenderer.CreateAsync(window.Handle, preferGpu: true).ConfigureAwait(true)
            : new SoftwareRenderBackend();

        s_clock?.Dispose();
        s_clock = new BrowserVsyncClock();
        var clock = s_clock;

        var lifetime = new SingleViewApplicationLifetime(window, platform, s_backend, textEngine)
        {
            HostConfiguring = host =>
            {
                host.Root.Clock = clock;
            },
        };
        s_session = lifetime.Attach(new BloubPlaygroundApp(dark), Array.Empty<string>());
    }

    [JSExport("stop")]
    public static void Stop()
    {
        s_clock?.Dispose();
        s_clock = null;
        s_session?.Dispose();
        s_session = null;
        s_backend?.Dispose();
        s_backend = null;
        Shortcuts.ResetPlatformConventions();
    }

    private static DefaultTextEngine CreateTextEngine()
    {
        var fonts = new FontCollection();
        BloubPlaygroundApp.RegisterFonts(fonts);
        return new DefaultTextEngine(fonts);
    }
}
