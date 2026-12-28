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
    private const string FontResourceName = "AwA.Bloub.Playground.NetWasm.NotoSans-Regular.ttf";
    private static readonly string[] SansGenericFamilies = ["sans-serif", "system-ui", "-apple-system", "ui-sans-serif", "serif"];
    private static readonly string[] MonoGenericFamilies = ["monospace", "ui-monospace"];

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

        string search = BrowserInterop.GetLocationSearch();
        bool useWebGL = search.IndexOf("renderer=software", StringComparison.OrdinalIgnoreCase) < 0
            && search.IndexOf("renderer=canvas", StringComparison.OrdinalIgnoreCase) < 0;
        bool dark = search.IndexOf("dark=1", StringComparison.OrdinalIgnoreCase) >= 0
            || search.IndexOf("theme=dark", StringComparison.OrdinalIgnoreCase) >= 0;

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
    }

    private static DefaultTextEngine CreateTextEngine()
    {
        var fonts = new FontCollection();
        using var stream = typeof(Program).Assembly.GetManifestResourceStream(FontResourceName)
            ?? throw new InvalidOperationException("Missing embedded font resource: " + FontResourceName);
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        fonts.Register(bytes);

        foreach (string family in SansGenericFamilies)
            fonts.SetGenericFamily(family, "Noto Sans");
        foreach (string family in MonoGenericFamilies)
            fonts.SetGenericFamily(family, "Noto Sans");

        return new DefaultTextEngine(fonts);
    }
}
