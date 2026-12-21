using System.Drawing;
using System.IO;

namespace PocketTopo;

/// <summary>Step in the sketch list that draws nothing itself but can be undone (pin, line edit).</summary>
internal abstract class Step : Element
{
	internal override int Distance(int x, int y)
	{
		return int.MaxValue;
	}

	internal override int Paint(Graphics g, Rectangle clip)
	{
		return 0;
	}

	internal override void Offset(int dx, int dy)
	{
	}

	internal override void Write(FileWriter w)
	{
	}

	internal override void Read(FileReader r)
	{
	}

	internal override void WriteDXF(DXFWriter w, int x0, int y0)
	{
	}

	internal override void WriteTherion(TextWriter w, int x0, int y0, int opt)
	{
	}
}
