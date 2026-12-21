using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace PocketTopo;

internal class Drawing
{
	private Element elems;

	private Element removed;

	private Element limit;

	internal Mapping mapping;

	internal bool side;

	/// <summary>Uklad odcinkow, do ktorego dopasowany jest teraz szkic.</summary>
	internal SketchFrame frame;

	/// <summary>Trwa rysowanie kreski: szkic nie moze sie w tym czasie poruszyc.</summary>
	internal bool busy;

	private readonly Dictionary<SketchFrame, FrameMap> maps = new Dictionary<SketchFrame, FrameMap>();

	private int evaluation = -1;

	private int refX;

	private int refY;

	internal event EventHandler UndoChanged;

	internal Drawing(Mapping map, bool side)
	{
		mapping = map;
		this.side = side;
	}

	private void Forget()
	{
		frame = null;
		maps.Clear();
		evaluation = -1;
		busy = false;
	}

	/// <summary>Po zmianie pomiarow przesuwa szkic razem z ciagiem. Gdy nic sie nie zmienilo, od razu wraca.</summary>
	internal void Sync()
	{
		Survey survey = Station.survey;
		if (busy || survey == null)
		{
			return;
		}
		survey.Update();
		if (frame != null && evaluation == survey.evaluation)
		{
			return;
		}
		SketchFrame now = survey.GetFrame(side, out refX, out refY);
		if (frame == null || !frame.Same(now))
		{
			SketchFrame old = frame;
			frame = now;
			maps.Clear();
			if (old != null)
			{
				FrameMap map = new FrameMap(old, now, side);
				if (map.Same)
				{
					for (Element next = elems; next != null; next = next.next)
					{
						next.Rebase(old, now, map);
					}
					for (Element next = removed; next != null; next = next.next)
					{
						next.Rebase(old, now, map);
					}
				}
			}
		}
		for (Element next = elems; next != null; next = next.next)
		{
			next.Sync(this);
		}
		for (Element next = removed; next != null; next = next.next)
		{
			next.Sync(this);
		}
		evaluation = survey.evaluation;
	}

	internal FrameMap GetMap(SketchFrame from)
	{
		if (!maps.TryGetValue(from, out var map))
		{
			map = new FrameMap(from, frame, side);
			maps.Add(from, map);
		}
		return map;
	}

	/// <summary>Polozenie punktu pomiarowego wzgledem poczatku szkicu.</summary>
	internal Point Position(Station s)
	{
		return side ? new Point(s.d - refX, s.h - refY) : new Point(s.x - refX, s.y - refY);
	}

	/// <summary>Elementy bez skasowanych, w tej samej kolejnosci co w pliku.</summary>
	internal List<Element> Visible()
	{
		List<Element> list = new List<Element>();
		HashSet<Element> deleted = new HashSet<Element>();
		for (Element next = elems; next != null; next = next.next)
		{
			if (next is Delete)
			{
				deleted.Add(((Delete)next).deleted);
			}
			else if (!(next is Step) && !deleted.Contains(next) && !next.gone)
			{
				list.Add(next);
			}
		}
		return list;
	}

	/// <summary>Elementy zapisywane na liscie czytanej przez PocketTopo 1.372 (bez napisow).</summary>
	internal List<Element> Stored()
	{
		return Visible().FindAll((Element e) => !e.Extra);
	}

	internal List<TextLabel> Labels()
	{
		return Visible().FindAll((Element e) => e is TextLabel).ConvertAll((Element e) => (TextLabel)e);
	}

	/// <summary>Napis z dopisku do pliku; dochodzi przed granica cofania.</summary>
	internal void AddLoaded(Element e)
	{
		e.next = elems;
		elems = e;
		limit = elems;
		e.list = this;
	}

	internal void WriteSvg(SvgWriter w, int x0, int y0)
	{
		foreach (Element element in Visible())
		{
			element.WriteSvg(w, x0, y0);
		}
	}

	/// <summary>Czy plik musi zawierac przypiecia. Nieruszany stary szkic zapisuje sie dokladnie tak jak dawniej.</summary>
	internal bool HasPins()
	{
		return Stored().Exists((Element e) => e.pinned || e.Moved);
	}

	internal void WritePins(FileWriter w, int boundary)
	{
		List<Element> list = Stored();
		List<SketchFrame> frames = new List<SketchFrame> { frame ?? new SketchFrame(new SketchFrame.Leg[0]) };
		foreach (Element element in list)
		{
			SketchFrame own = element.OwnFrame;
			if (own != null && !frames.Contains(own))
			{
				frames.Add(own);
			}
		}
		w.w.Write(frames.Count);
		foreach (SketchFrame item in frames)
		{
			item.Write(w, boundary);
		}
		w.w.Write(list.Count);
		foreach (Element element in list)
		{
			w.w.Write((byte)((element is XSection) ? 3 : 1));
			element.WritePin(w, frames);
		}
	}

	/// <summary>Czyta przypiecia, ale jeszcze ich nie uzywa. Niezgodnosc ze szkicem konczy sie wyjatkiem.</summary>
	internal SketchPin[] ReadPins(FileReader r, Survey survey)
	{
		int count = r.r.ReadInt32();
		if (count < 1 || count > 100000)
		{
			throw new FormatException();
		}
		List<SketchFrame> frames = new List<SketchFrame>();
		for (int i = 0; i < count; i++)
		{
			frames.Add(SketchFrame.Read(r, survey));
		}
		SketchFrame[] array = frames.ToArray();
		List<Element> list = Stored();
		if (r.r.ReadInt32() != list.Count)
		{
			throw new FormatException();
		}
		SketchPin[] pins = new SketchPin[list.Count];
		for (int i = 0; i < pins.Length; i++)
		{
			if (r.r.ReadByte() != ((list[i] is XSection) ? 3 : 1))
			{
				throw new FormatException();
			}
			pins[i] = list[i].ReadPin(r, array);
		}
		return pins;
	}

	internal void SetPins(SketchPin[] pins)
	{
		List<Element> list = Stored();
		for (int i = 0; i < pins.Length; i++)
		{
			list[i].ChangePin(pins[i]);
		}
	}

	internal void Reset(bool resetMapping)
	{
		Forget();
		elems = null;
		limit = null;
		removed = null;
		UndoChanged(null, EventArgs.Empty);
		if (resetMapping)
		{
			mapping.Reset();
		}
		if (mapping.ctrl != null)
		{
			mapping.ctrl.Invalidate();
		}
	}

	/// <summary>Element najblizszy wskazanemu miejscu, w zasiegu trafiania w linie.</summary>
	internal Element Search(int x, int y)
	{
		int num = mapping.PickReach;
		Element result = null;
		for (Element next = elems; next != null; next = next.next)
		{
			if (next.hidden)
			{
				next.hidden = false;
			}
			else if (!next.gone)
			{
				int num2 = next.Distance(x, y);
				if (num2 < num)
				{
					num = num2;
					result = next;
				}
			}
		}
		return result;
	}

	internal int Paint(Graphics g, Rectangle clip, int x0, int y0)
	{
		clip.X -= 2;
		clip.Y -= 2;
		clip.Width += 4;
		clip.Height += 4;
		mapping.SetAltOffset(-x0, -y0);
		int num = 0;
		Rectangle w = default;
		mapping.Screen2AltWorld(clip, ref w);
		for (Element next = elems; next != null; next = next.next)
		{
			if (next.hidden)
			{
				next.hidden = false;
			}
			else if (!next.gone)
			{
				num += next.Paint(g, w);
			}
		}
		return num;
	}

	internal void Offset(int dx, int dy)
	{
		Sync();
		dx *= mapping.ScaleFactor();
		dy *= mapping.ScaleFactor();
		for (Element next = elems; next != null; next = next.next)
		{
			if (next.hidden)
			{
				next.hidden = false;
			}
			else if (!next.gone)
			{
				next.Offset(dx, dy);
			}
		}
		mapping.ctrl.Invalidate();
	}

	internal void Add(Element e)
	{
		Sync();
		e.next = elems;
		elems = e;
		removed = null;
		e.list = this;
		if (!busy)
		{
			e.Sync(this);
		}
		UndoChanged(e, EventArgs.Empty);
	}

	internal bool CanUndo()
	{
		return elems != null && elems != limit;
	}

	internal bool CanRedo()
	{
		return removed != null;
	}

	internal void Undo(Control ctrl)
	{
		Element element = elems;
		if (element != null && element != limit)
		{
			elems = element.next;
			element.next = removed;
			removed = element;
			element.Undone();
			UndoChanged(element, EventArgs.Empty);
			ctrl?.Invalidate();
		}
	}

	internal void Redo(Control ctrl)
	{
		Element element = removed;
		if (element != null)
		{
			removed = element.next;
			element.next = elems;
			elems = element;
			element.Redone();
			UndoChanged(element, EventArgs.Empty);
			ctrl?.Invalidate();
		}
	}

	internal void Write(FileWriter w)
	{
		mapping.Write(w);
		for (Element next = elems; next != null; next = next.next)
		{
			if (next.hidden)
			{
				next.hidden = false;
			}
			else if (!next.gone)
			{
				next.Write(w);
			}
		}
		w.w.Write((byte)0);
	}

	internal void Read(FileReader r)
	{
		if (r.version >= 3)
		{
			mapping.Read(r);
		}
		else
		{
			mapping.Reset();
		}
		elems = null;
		Element element = null;
		for (int num = r.r.ReadByte(); num > 0; num = r.r.ReadByte())
		{
			int count = 0;
			Element element2 = null;
			switch (num)
			{
			case 1:
				element2 = new Polygon();
				break;
			case 3:
				element2 = new XSection();
				break;
			}
			if (element2 != null)
			{
				element2.Read(r);
				if (element == null)
				{
					elems = element2;
				}
				else
				{
					element.next = element2;
				}
				element = element2;
				element2.list = this;
			}
			else
			{
				r.r.ReadBytes(count);
			}
		}
		limit = elems;
		removed = null;
		Forget();
	}

	internal void WriteTherion(TextWriter w, int x0, int y0, int opt)
	{
		for (Element next = elems; next != null; next = next.next)
		{
			if (next.hidden)
			{
				next.hidden = false;
			}
			else if (!next.gone)
			{
				next.WriteTherion(w, x0, y0, opt);
			}
		}
	}

	internal void WriteDXF(DXFWriter w, int x0, int y0)
	{
		for (Element next = elems; next != null; next = next.next)
		{
			if (next.hidden)
			{
				next.hidden = false;
			}
			else if (!next.gone)
			{
				next.WriteDXF(w, x0, y0);
			}
		}
	}

	internal static void WideLine(Graphics g, Pen pen, float width, int x1, int y1, int x2, int y2)
	{
		float old = pen.Width;
		pen.Width = width;
		g.DrawLine(pen, x1, y1, x2, y2);
		pen.Width = old;
	}

	internal static void SetupPen(Pen pen)
	{
		if (pen != null && pen.Width != (float)Config.LineWidth)
		{
			pen.Width = Config.LineWidth;
		}
	}
}
