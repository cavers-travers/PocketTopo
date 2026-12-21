using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace PocketTopo;

/// <summary>
/// Napis na szkicu. Porusza sie z ciagiem jak kreska z jednego punktu. PocketTopo 1.372 napisow nie zna,
/// wiec sa zapisywane w dopisku na koncu pliku .top (DataSet), a nie na liscie elementow szkicu.
/// </summary>
internal class TextLabel : Polygon
{
	private string text = "";

	/// <summary>Ostatnio zmierzona wielkosc napisu na ekranie.</summary>
	private SizeF size = new SizeF(40f, 12f);

	private static readonly Dictionary<Color, Brush> brushes = new Dictionary<Color, Brush>();

	internal override string Text
	{
		get
		{
			return text;
		}
		set
		{
			text = value ?? "";
		}
	}

	internal override bool Extra => true;

	internal static Brush BrushOf(Pen pen)
	{
		if (!brushes.TryGetValue(pen.Color, out var brush))
		{
			brush = new SolidBrush(pen.Color);
			brushes.Add(pen.Color, brush);
		}
		return brush;
	}

	private static TextLabel Create(int x, int y, Pen pen, string text)
	{
		TextLabel label = new TextLabel();
		label.text = text;
		label.pen = pen;
		label.pinned = true;
		label.SetPoints(new Point[1] { new Point(x, y) });
		return label;
	}

	/// <summary>Nowy napis w miejscu ekranu (x, y).</summary>
	internal static void AddNew(Drawing list, int x, int y, Pen pen, string text)
	{
		list.mapping.Screen2AltWorld(x, y, out x, out y);
		AddAt(list, x, y, pen, text);
	}

	/// <summary>
	/// Nowy napis w miejscu szkicu (wx, wy). Miejsce liczy sie w chwili klikniecia: okienko z klawiatura
	/// moze w tym czasie zmienic wielkosc i polozenie widoku.
	/// </summary>
	internal static void AddAt(Drawing list, int wx, int wy, Pen pen, string text)
	{
		list.Add(Create(wx, wy, pen, text));
		list.mapping.ctrl.Invalidate();
	}

	/// <summary>Prostokat napisu w terenie.</summary>
	private Rectangle Area()
	{
		int s = list.mapping.ScaleFactor();
		return new Rectangle(Points[0].X, Points[0].Y, (int)(size.Width * s) + 1, (int)(size.Height * s) + 1);
	}

	internal override int Distance(int x, int y)
	{
		Rectangle r = Area();
		double dx = Math.Max(Math.Max(r.Left - x, 0), x - r.Right);
		double dy = Math.Max(Math.Max(r.Top - y, 0), y - r.Bottom);
		return (int)Math.Min(int.MaxValue, Math.Sqrt(dx * dx + dy * dy));
	}

	internal override int Paint(Graphics g, Rectangle clip)
	{
		if (!Area().IntersectsWith(clip))
		{
			return 0;
		}
		list.mapping.AltWorld2Screen(Points[0].X, Points[0].Y, out var sx, out var sy);
		size = g.MeasureString(text, MainForm.textFont);
		size.Width += 4f;
		g.DrawString(text, MainForm.textFont, BrushOf(pen), sx, sy);
		return 1;
	}

	internal override void Write(FileWriter w)
	{
	}

	internal override void WriteDXF(DXFWriter w, int x0, int y0)
	{
		w.DxfText(w.SketchPoint(Points[0], x0, y0), text, x0, y0);
	}

	internal override void WriteTherion(TextWriter w, int x0, int y0, int opt)
	{
	}

	internal override void WriteSvg(SvgWriter w, int x0, int y0)
	{
		w.Text(Points[0], x0, y0, text, pen);
	}

	internal void WriteExtra(BinaryWriter w)
	{
		w.Write(Points[0].X);
		w.Write(Points[0].Y);
		w.Write(PenCode(pen));
		w.Write(text);
	}

	internal static TextLabel ReadExtra(BinaryReader r)
	{
		int x = r.ReadInt32();
		int y = r.ReadInt32();
		Pen pen = PenOf(r.ReadByte());
		return Create(x, y, pen, r.ReadString());
	}
}
