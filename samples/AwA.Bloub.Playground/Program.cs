using AwAUI.Desktop;

namespace AwA.Bloub.Playground;

internal static class Program
{
    private static int Main(string[] args)
    {
        return AwAppBuilder.Create()
            .UseDevToolsPanel()
            .RunApplication(new BloubPlaygroundApp(), args);
    }
}
