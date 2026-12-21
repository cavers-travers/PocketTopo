using System.Drawing;
using System.IO;

namespace PocketTopo;

/// <summary>Krok na liscie szkicu, ktory sam niczego nie rysuje, ale mozna go cofnac (przypiecie, poprawka kreski).</summary>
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
