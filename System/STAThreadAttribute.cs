// .NET Compact Framework nie ma tego atrybutu, wiec program definiowal go sam.
// Na PC atrybut jest w systemie - wlasna kopia bylaby bledem (okna nie dzialalyby w trybie STA).
#if POCKETPC
using System.Runtime.InteropServices;

namespace System;

[ComVisible(true)]
[AttributeUsage(AttributeTargets.Method)]
public sealed class STAThreadAttribute : Attribute
{
}
#endif
