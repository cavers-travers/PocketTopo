using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace PocketTopo;

/// <summary>Zmiana przypiecia jako krok na liscie szkicu, dzieki czemu mozna ja cofnac. Niczego nie rysuje.</summary>
internal class Repin : Element
{
	private readonly List<Element> targets = new List<Element>();

	private readonly List<SketchPin> pins = new List<SketchPin>();

	/// <summary>Przypina kreske do odcinka wskazanego przez uzytkownika; kreska zostaje na miejscu.</summary>
	internal static void AddNew(Drawing list, Polygon line, int leg)
	{
		Repin repin = new Repin();
		repin.targets.Add(line);
		repin.pins.Add(new SketchPin(line.Points, list.frame, leg, manual: true));
		list.Add(repin);
		repin.Swap();
	}

	/// <summary>
	/// Caly szkic wraca do ksztaltu sprzed zmian pomiarow i jest przypinany od nowa do obecnego ciagu.
	/// Potrzebne, gdy stary szkic pasowal juz do ciagu po zmianie, np. po wyrownaniu petli.
	/// </summary>
	internal static void AddAll(Drawing list)
	{
		list.Sync();
		Repin repin = new Repin();
		foreach (Element element in list.Visible())
		{
			SketchPin pin = element.NewPin(list);
			if (pin != null)
			{
				repin.targets.Add(element);
				repin.pins.Add(pin);
			}
		}
		if (repin.targets.Count > 0)
		{
			list.Add(repin);
			repin.Swap();
		}
	}

	private void Swap()
	{
		for (int i = 0; i < targets.Count; i++)
		{
			SketchPin pin = targets[i].pin;
			targets[i].ChangePin(pins[i]);
			pins[i] = pin;
			targets[i].Sync(list);
		}
		list.mapping.ctrl.Invalidate();
	}

	internal override void Undone()
	{
		Swap();
	}

	internal override void Redone()
	{
		Swap();
	}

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
