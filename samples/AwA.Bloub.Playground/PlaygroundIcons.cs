using AwAUI.Svg;

namespace AwA.Bloub.Playground;

internal static class PlaygroundIcons
{
    public static readonly SvgDocument Logo = SvgDocument.Parse("""
        <svg viewBox="0 0 26 26">
          <path fill="currentColor" fill-rule="evenodd" d="M13 .5a12.5 12.5 0 1 0 0 25 12.5 12.5 0 1 0 0-25Z M10 10a1.5 1.5 0 0 1 3-.15l.15 3.5a1.5 1.5 0 0 1-3 .15Z M17 9.6a1.5 1.5 0 0 1 3-.15l.15 3.5a1.5 1.5 0 0 1-3 .15Z"/>
        </svg>
        """);

    public static readonly SvgDocument Languages = SvgDocument.Parse("""
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
          <path d="M2 5h14M9 2v3m4 0c-1.5 5-4.8 9-10 13M5 8l7 7m0 7 5-11 5 11m-8-4h6"/>
        </svg>
        """);

    // Social marks from the MIT-licensed Bloub Playground.
    public static readonly SvgDocument GitHub = SvgDocument.Parse("""
        <svg viewBox="0 0 1024 1024"><path fill="currentColor" fill-rule="evenodd" d="M512 0C229.12 0 0 229.12 0 512c0 226.56 146.56 417.92 350.08 485.76 25.6 4.48 35.2-10.88 35.2-24.32 0-12.16-.64-52.48-.64-95.36-128.64 23.68-161.92-31.36-172.16-60.16-5.76-14.72-30.72-60.16-52.48-72.32-17.92-9.6-43.52-33.28-.64-33.92 40.32-.64 69.12 37.12 78.72 52.48 46.08 77.44 119.68 55.68 149.12 42.24 4.48-33.28 17.92-55.68 32.64-68.48-113.92-12.8-232.96-56.96-232.96-252.8 0-55.68 19.84-101.76 52.48-137.6-5.12-12.8-23.04-65.28 5.12-135.68 0 0 42.88-13.44 140.8 52.48 40.96-11.52 84.48-17.28 128-17.28s87.04 5.76 128 17.28c97.92-66.56 140.8-52.48 140.8-52.48 28.16 70.4 10.24 122.88 5.12 135.68 32.64 35.84 52.48 81.28 52.48 137.6 0 196.48-119.68 240-233.6 252.8 18.56 16 34.56 46.72 34.56 94.72 0 68.48-.64 123.52-.64 140.8 0 13.44 9.6 29.44 35.2 24.32C877.44 929.92 1024 737.92 1024 512 1024 229.12 794.88 0 512 0"/></svg>
        """);
    public static readonly SvgDocument X = SvgDocument.Parse("""
        <svg viewBox="0 0 1200 1227"><path fill="currentColor" fill-rule="evenodd" d="M714.163 519.284 1160.89 0h-105.86L667.137 450.887 357.328 0H0l468.492 681.821L0 1226.37h105.866l409.625-476.152 327.181 476.152H1200L714.137 519.284h.026ZM569.165 687.828l-47.468-67.894-377.686-540.24h162.604l304.797 435.991 47.468 67.894 396.2 566.721H892.476L569.165 687.854v-.026Z"/></svg>
        """);
}
