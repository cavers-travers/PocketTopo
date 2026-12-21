#if POCKETPC
using Microsoft.WindowsCE.Forms;
#endif

namespace PocketTopo;

/// <summary>
/// On-screen keyboard (SIP) on the Pocket PC.
/// Does nothing on the PC - as in the original, where the calls were anyway
/// wrapped in try/catch and ended with an exception on the PC.
/// </summary>
internal class Input
{
#if POCKETPC
	private static InputPanel inputPanel = new InputPanel();

	internal static int Enable()
	{
		inputPanel.Enabled = true;
		return inputPanel.VisibleDesktop.Height;
	}

	internal static void Disable()
	{
		inputPanel.Enabled = false;
	}
#else
	internal static int Enable()
	{
		return 0;
	}

	internal static void Disable()
	{
	}
#endif
}
