// .NET Compact Framework has no such attribute, so the program defined it itself.
// On the PC the attribute is in the system - an own copy would be a bug (windows would not work in STA mode).
#if POCKETPC
using System.Runtime.InteropServices;

namespace System;

[ComVisible(true)]
[AttributeUsage(AttributeTargets.Method)]
public sealed class STAThreadAttribute : Attribute
{
}
#endif
