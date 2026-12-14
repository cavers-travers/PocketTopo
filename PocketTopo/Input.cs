#if POCKETPC
using Microsoft.WindowsCE.Forms;
#endif

namespace PocketTopo;

/// <summary>
/// Klawiatura ekranowa (SIP) na Pocket PC.
/// Na PC nic nie robi - tak jak w oryginale, gdzie wywolania i tak byly
/// otoczone try/catch i na PC konczyly sie wyjatkiem.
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
