using System;
using System.Runtime.InteropServices.JavaScript;

namespace AwA.Bloub.Playground.NetWasm.Bridge;

internal static partial class NetWasmHeap
{
    private static readonly byte[] s_probe = [0];

    [JSImport("syncHeap", "AwAUI.NetWasm")]
    private static partial void SyncHeapCore(ReadOnlySpan<byte> probe);

    internal static void EnsureSynced() => SyncHeapCore(s_probe);

    [JSExport("SyncHeap")]
    public static void SyncHeap() => SyncHeapCore(s_probe);
}
