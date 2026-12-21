using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace PocketTopo;

internal abstract class Element
{
	internal Element next;

	internal Drawing list;

	internal bool hidden;

	/// <summary>Usuniety przez polaczenie z inna kreska (krok "Change"); nie rysuje sie i nie zapisuje.</summary>
	internal bool gone;

	/// <summary>Element zapisywany w dopisku do pliku (napis), a nie na liscie czytanej przez PocketTopo 1.372.</summary>
	internal virtual bool Extra => false;

	/// <summary>Przypiecie do ciagu; null, dopoki szkic nie zostal dopasowany do pomiarow.</summary>
	internal SketchPin pin;

	/// <summary>Przypiecie pochodzi z tej wersji programu, wiec trzeba je zapisac w pliku.</summary>
	internal bool pinned;

	/// <summary>Czy zmiany pomiarow przesunely element.</summary>
	internal virtual bool Moved => false;

	/// <summary>Dopasowuje polozenie do aktualnego ukladu odcinkow (list.frame).</summary>
	internal virtual void Sync(Drawing list)
	{
	}

	/// <summary>Przypiecie pierwotnego ksztaltu do obecnego ciagu; null, gdy elementu sie nie przypina.</summary>
	internal virtual SketchPin NewPin(Drawing list)
	{
		return null;
	}

	internal virtual void ChangePin(SketchPin pin)
	{
		this.pin = pin;
		pinned = true;
	}

	/// <summary>Uklad odcinkow, ktory trzeba zapisac w pliku razem z pierwotnym ksztaltem; null, gdy wystarczy obecny.</summary>
	internal virtual SketchFrame OwnFrame => null;

	/// <summary>Do ciagu tylko doszly odcinki: przypiecie przechodzi na nowy uklad, stary nie jest juz potrzebny.</summary>
	internal virtual void Rebase(SketchFrame old, SketchFrame now, FrameMap map)
	{
	}

	internal virtual void WritePin(FileWriter w, List<SketchFrame> frames)
	{
	}

	internal virtual SketchPin ReadPin(FileReader r, SketchFrame[] frames)
	{
		return null;
	}

	/// <summary>Element zostal cofniety albo ponowiony.</summary>
	internal virtual void Undone()
	{
	}

	internal virtual void Redone()
	{
	}

	internal abstract int Distance(int x, int y);

	internal abstract int Paint(Graphics g, Rectangle clip);

	internal abstract void Offset(int dx, int dy);

	internal abstract void Write(FileWriter w);

	internal abstract void Read(FileReader r);

	internal abstract void WriteDXF(DXFWriter w, int x0, int y0);

	internal abstract void WriteTherion(TextWriter w, int x0, int y0, int opt);

	internal virtual void WriteSvg(SvgWriter w, int x0, int y0)
	{
	}
}
