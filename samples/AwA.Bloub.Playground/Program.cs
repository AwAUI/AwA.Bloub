using System;
using AwAUI.Desktop;

namespace AwA.Bloub.Playground;

internal static class Program
{
    private static int Main(string[] args)
    {
        return AwAppBuilder.Create()
            .ConfigureFonts(BloubPlaygroundApp.RegisterFonts)
            .UseDevToolsPanel()
            .RunApplication(new BloubPlaygroundApp(initialDark: !Array.Exists(args, a => a == "--light")), args);
    }
}
