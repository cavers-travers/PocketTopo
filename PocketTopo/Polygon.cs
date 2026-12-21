using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace PocketTopo;

internal class Polygon : Element
{
	internal const byte id = 1;

	private Point[] points;

	internal Pen pen;

	internal Rectangle box;

	/// <summary>Odcinek, z ktorym kreska teraz sie porusza (numer w list.frame).</summary>
	internal int leg = -1;

	/// <summary>Zastepcze przypiecie na czas, gdy wlasciwego odcinka nie ma w ciagu.</summary>
	private SketchPin spare;

	internal Point[] Points => points;

	internal override bool Moved => pin != null && points != pin.points;

	internal void PinTo(SketchFrame frame, int leg, bool manual)
	{
		ChangePin(new SketchPin(points, frame, leg, manual));
		this.leg = leg;
	}

	internal override void ChangePin(SketchPin pin)
	{
		base.ChangePin(pin);
		spare = null;
	}

	internal override SketchPin NewPin(Drawing list)
	{
		Point[] shape = (pin != null) ? pin.points : points;
		return new SketchPin(shape, list.frame, list.frame.Nearest(shape), manual: false);
	}

	internal override void Sync(Drawing list)
	{
		if (pin == null || (pin.leg < 0 && list.frame.legs.Length > 0))
		{
			// Stary szkic albo rysunek starszy niz pierwszy odcinek: zostaje na miejscu.
			pin = new SketchPin(points, list.frame, list.frame.Nearest(points), manual: false);
		}
		FrameMap map = list.GetMap(pin.frame);
		leg = map.Target(pin.leg);
		if (leg >= 0)
		{
			spare = null;
			SetPoints(map.Apply(pin.points, pin.leg, pin.manual));
			return;
		}
		// Odcinek usunieto lub odlaczono. Wlasciwe przypiecie zostaje, bo zmiana moze byc cofnieta.
		if (spare != null)
		{
			map = list.GetMap(spare.frame);
			leg = map.Target(spare.leg);
			if (leg >= 0)
			{
				SetPoints(map.Apply(spare.points, spare.leg, manual: false));
				return;
			}
		}
		leg = list.frame.Nearest(points);
		spare = new SketchPin(points, list.frame, leg, manual: false);
	}

	internal void SetPoints(Point[] value)
	{
		if (value == points)
		{
			return;
		}
		points = value;
		int x1 = int.MaxValue;
		int y1 = int.MaxValue;
		int x2 = int.MinValue;
		int y2 = int.MinValue;
		foreach (Point p in points)
		{
			x1 = Math.Min(x1, p.X);
			y1 = Math.Min(y1, p.Y);
			x2 = Math.Max(x2, p.X);
			y2 = Math.Max(y2, p.Y);
		}
		box = Rectangle.FromLTRB(x1, y1, x2, y2);
	}

	internal override SketchFrame OwnFrame => (pin != null && (Moved || spare != null)) ? pin.frame : null;

	internal override void Rebase(SketchFrame old, SketchFrame now, FrameMap map)
	{
		if (pin != null && pin.frame == old && pin.leg >= 0)
		{
			pin = new SketchPin(pin.points, now, map.Target(pin.leg), pin.manual);
		}
	}

	internal override void WritePin(FileWriter w, List<SketchFrame> frames)
	{
		// Uklad 0 to obecny: ksztalt jest wtedy taki, jak w zwyklej czesci pliku.
		SketchFrame own = OwnFrame;
		w.w.Write((own != null) ? frames.IndexOf(own) : 0);
		w.w.Write((own != null) ? pin.leg : leg);
		w.w.Write((byte)((pin != null && pin.manual) ? 1 : 0));
		w.w.Write((byte)((own != null) ? 1 : 0));
		if (own != null)
		{
			foreach (Point p in pin.points)
			{
				w.w.Write(p.X);
				w.w.Write(p.Y);
			}
		}
	}

	internal override SketchPin ReadPin(FileReader r, SketchFrame[] frames)
	{
		int index = r.r.ReadInt32();
		int num = r.r.ReadInt32();
		bool manual = r.r.ReadByte() != 0;
		Point[] shape = points;
		if (r.r.ReadByte() != 0)
		{
			shape = new Point[points.Length];
			for (int i = 0; i < shape.Length; i++)
			{
				int x = r.r.ReadInt32();
				shape[i] = new Point(x, r.r.ReadInt32());
			}
		}
		if (index < 0 || index >= frames.Length || num < -1 || num >= frames[index].legs.Length)
		{
			throw new FormatException();
		}
		return new SketchPin(shape, frames[index], num, manual);
	}

	/// <summary>Kolor w pliku .top: 1 czarny, 2 szary, 3 brazowy, 4 niebieski, 5 czerwony, 6 zielony, 7 pomaranczowy.</summary>
	internal static byte PenCode(Pen pen)
	{
		if (pen == MainForm.black)
		{
			return 1;
		}
		if (pen == MainForm.gray)
		{
			return 2;
		}
		if (pen == MainForm.brown)
		{
			return 3;
		}
		if (pen == MainForm.blue)
		{
			return 4;
		}
		if (pen == MainForm.red)
		{
			return 5;
		}
		return (byte)((pen == MainForm.orange) ? 7 : 6);
	}

	internal static Pen PenOf(int code)
	{
		return code switch
		{
			1 => MainForm.black,
			2 => MainForm.gray,
			3 => MainForm.brown,
			4 => MainForm.blue,
			5 => MainForm.red,
			7 => MainForm.orange,
			_ => MainForm.green,
		};
	}

	/// <summary>Kolory szkicu w kolejnosci przyciskow.</summary>
	internal static Pen[] Pens => new Pen[7] { MainForm.black, MainForm.gray, MainForm.brown, MainForm.blue, MainForm.red, MainForm.orange, MainForm.green };

	/// <summary>Tekst napisu; zwykla kreska go nie ma.</summary>
	internal virtual string Text
	{
		get
		{
			return null;
		}
		set
		{
		}
	}

	internal Change.State GetState()
	{
		return new Change.State
		{
			pin = pin,
			pen = pen,
			text = Text,
			gone = gone
		};
	}

	internal void SetState(Change.State state, Drawing list)
	{
		pen = state.pen;
		Text = state.text;
		gone = state.gone;
		ChangePin(state.pin);
		if (state.pin != null && state.pin.leg < 0)
		{
			SetPoints(state.pin.points);
		}
		Sync(list);
	}

	/// <summary>Ksztalt w trakcie poprawiania (jeszcze nie przypiety).</summary>
	internal void Preview(Point[] value)
	{
		SetPoints(value);
		list.mapping.ctrl.Invalidate();
	}

	/// <summary>Kreska w kolorze zaznaczenia.</summary>
	internal void PaintMarked(Graphics g, Pen mark)
	{
		Pen old = pen;
		pen = mark;
		Paint(g, Rectangle.Inflate(box, 2, 2));
		pen = old;
	}

	private static Point left;

	private static Point right;

	private static Point last;

	private static Point temp;

	private static int Orientation(Point a, Point b, Point c)
	{
		return (c.Y - a.Y) * (b.X - a.X) - (c.X - a.X) * (b.Y - a.Y);
	}

	internal static Polygon AddNew(Drawing list, int x, int y, Pen pen)
	{
		list.mapping.Screen2AltWorld(x, y, out x, out y);
		Polygon polygon = new Polygon();
		Point[] array = new Point[1];
		array[0].X = x;
		array[0].Y = y;
		polygon.points = array;
		temp = (last = array[0]);
		polygon.pen = pen;
		polygon.pinned = true;
		Rectangle s = (polygon.box = new Rectangle(x, y, 1, 1));
		list.Add(polygon);
		list.mapping.AltWorld2Screen(s, ref s);
		s.X--;
		s.Y--;
		s.Width += 3;
		s.Height += 2;
		list.mapping.ctrl.Invalidate(s);
		return polygon;
	}

	internal void AddPoint(int x, int y)
	{
		list.mapping.Screen2AltWorld(x, y, out x, out y);
		if (x == temp.X && y == temp.Y)
		{
			return;
		}
		Point point = new Point(x, y);
		if (last != temp && (Orientation(last, left, point) < 0 || Orientation(last, right, point) > 0))
		{
			last = temp;
		}
		int num = point.X - last.X;
		int num2 = point.Y - last.Y;
		int num3 = list.mapping.ScaleFactor() >> 1;
		Point c = point;
		Point c2 = point;
		if (num > 0)
		{
			c.Y -= num3;
			c2.Y += num3;
		}
		if (num < 0)
		{
			c.Y += num3;
			c2.Y -= num3;
		}
		if (num2 > 0)
		{
			c.X += num3;
			c2.X -= num3;
		}
		if (num2 < 0)
		{
			c.X -= num3;
			c2.X += num3;
		}
		if (last != temp)
		{
			if (Orientation(last, left, c) > 0)
			{
				left = c;
			}
			if (Orientation(last, right, c2) < 0)
			{
				right = c2;
			}
		}
		else
		{
			left = c;
			right = c2;
			int num4 = points.Length;
			Point[] destinationArray = new Point[num4 + 1];
			Array.Copy(points, destinationArray, num4);
			points = destinationArray;
		}
		points[points.Length - 1] = point;
		Rectangle s = Rectangle.FromLTRB(Math.Min(x, last.X), Math.Min(y, last.Y), Math.Max(x, last.X), Math.Max(y, last.Y));
		box = Rectangle.Union(box, s);
		if (!s.Contains(temp))
		{
			s = Rectangle.Union(s, new Rectangle(temp.X, temp.Y, 1, 1));
		}
		list.mapping.AltWorld2Screen(s, ref s);
		s.X--;
		s.Y--;
		s.Width += 2;
		s.Height += 2;
		list.mapping.ctrl.Invalidate(s);
		temp = point;
	}

	internal override int Distance(int x, int y)
	{
		// Odleglosc od calej linii: prosta kreska ma punkty tylko na koncach.
		double num = double.MaxValue;
		for (int i = 0; i < points.Length; i++)
		{
			Point prev = points[Math.Max(0, i - 1)];
			num = Math.Min(num, SketchFrame.Distance(x, y, prev.X, prev.Y, points[i].X, points[i].Y));
		}
		return (num < int.MaxValue) ? (int)num : int.MaxValue;
	}

	internal override int Paint(Graphics g, Rectangle clip)
	{
		if (box.IntersectsWith(clip))
		{
			Mapping mapping = list.mapping;
			Drawing.SetupPen(pen);
			int num = points.Length;
			mapping.AltWorld2Screen(points[0].X, points[0].Y, out var sx, out var sy);
			int sx2;
			int sy2;
			if (num > 2)
			{
				Point[] array = new Point[num];
				ref Point reference = ref array[0];
				reference = new Point(sx, sy);
				for (int i = 1; i < num; i++)
				{
					mapping.AltWorld2Screen(points[i].X, points[i].Y, out sx2, out sy2);
					ref Point reference2 = ref array[i];
					reference2 = new Point(sx2, sy2);
				}
				g.DrawLines(pen, array);
			}
			else if (num > 1)
			{
				mapping.AltWorld2Screen(points[1].X, points[1].Y, out sx2, out sy2);
				g.DrawLine(pen, sx, sy, sx2, sy2);
			}
			else
			{
				g.DrawLine(pen, sx, sy, sx + 1, sy);
			}
			return 1;
		}
		return 0;
	}

	internal override void Offset(int dx, int dy)
	{
		// Nowa tablica, bo stara moze byc zapamietanym ksztaltem przypiecia.
		Point[] array = new Point[points.Length];
		for (int i = 0; i < points.Length; i++)
		{
			array[i] = new Point(points[i].X + dx, points[i].Y + dy);
		}
		points = array;
		box.X += dx;
		box.Y += dy;
		PinTo(list.frame, leg, pin != null && pin.manual && spare == null);
	}

	internal override void Write(FileWriter w)
	{
		w.w.Write((byte)1);
		w.w.Write(points.Length);
		for (int i = 0; i < points.Length; i++)
		{
			w.w.Write(points[i].X);
			w.w.Write(points[i].Y);
		}
		w.w.Write(PenCode(pen));
	}

	internal override void Read(FileReader r)
	{
		int num = r.r.ReadInt32();
		points = new Point[num];
		int num2 = int.MaxValue;
		int num3 = int.MaxValue;
		int num4 = int.MinValue;
		int num5 = int.MinValue;
		for (int i = 0; i < num; i++)
		{
			int num6 = r.r.ReadInt32();
			int num7 = r.r.ReadInt32();
			points[i].X = num6;
			points[i].Y = num7;
			if (num6 < num2)
			{
				num2 = num6;
			}
			if (num6 > num4)
			{
				num4 = num6;
			}
			if (num7 < num3)
			{
				num3 = num7;
			}
			if (num7 > num5)
			{
				num5 = num7;
			}
		}
		box = Rectangle.FromLTRB(num2, num3, num4, num5);
		pen = PenOf(r.r.ReadByte());
	}

	internal override void WriteDXF(DXFWriter w, int x0, int y0)
	{
		if (points.Length > 1)
		{
			w.DxfPolygon(pen);
			for (int i = 0; i < points.Length; i++)
			{
				w.DxfVertex(pen, w.SketchPoint(points[i], x0, y0), x0, y0);
			}
			w.DxfEnd();
		}
		else
		{
			w.DxfPoint(w.SketchPoint(points[0], x0, y0), pen, x0, y0);
		}
	}

	internal override void WriteSvg(SvgWriter w, int x0, int y0)
	{
		w.Line(points, x0, y0, pen);
	}

	internal override void WriteTherion(TextWriter w, int x0, int y0, int opt)
	{
		if (opt == 0)
		{
			w.Write("POLYLINE ");
			if (pen == MainForm.red)
			{
				w.WriteLine("RED");
			}
			else if (pen == MainForm.blue)
			{
				w.WriteLine("BLUE");
			}
			else if (pen == MainForm.gray)
			{
				w.WriteLine("GRAY");
			}
			else if (pen == MainForm.brown)
			{
				w.WriteLine("BROWN");
			}
			else if (pen == MainForm.green)
			{
				w.WriteLine("GREEN");
			}
			else if (pen == MainForm.orange)
			{
				w.WriteLine("ORANGE");
			}
			else
			{
				w.WriteLine("BLACK");
			}
			for (int i = 0; i < points.Length; i++)
			{
				w.Write(string.Format(Exporter.inv, "{0:f3}\t", new object[1] { (double)(points[i].X + x0) / 1000.0 }));
				w.WriteLine(string.Format(Exporter.inv, "{0:f3}", new object[1] { (double)(-(points[i].Y + y0)) / 1000.0 }));
			}
		}
	}
}
