using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security;
using System.Text;

namespace PocketTopo;

/// <summary>
/// Plan albo przekroj rozwiniety jako rysunek SVG w skali 1:N (jednostka: milimetr papieru).
/// Warstwy (grupy z nazwami jak w Inkscape): siatka, domiary, ciag, szkic, napisy, punkty, znaczniki, opis.
/// </summary>
internal class SvgWriter
{
	private readonly StringBuilder body = new StringBuilder();

	private readonly bool side;

	private readonly double scale;

	private double minX = double.MaxValue;

	private double minY = double.MaxValue;

	private double maxX = double.MinValue;

	private double maxY = double.MinValue;

	private bool measuring = true;

	private const double Margin = 15.0;

	private const double Header = 12.0;

	private SvgWriter(bool side, int scale)
	{
		this.side = side;
		this.scale = scale;
	}

	private static string F(double v)
	{
		return v.ToString("0.##", Exporter.inv);
	}

	private double PX(double wx)
	{
		return (wx - minX) / scale + Margin;
	}

	private double PY(double wy)
	{
		return (wy - minY) / scale + Margin + Header;
	}

	private void Extend(double x, double y)
	{
		minX = Math.Min(minX, x);
		maxX = Math.Max(maxX, x);
		minY = Math.Min(minY, y);
		maxY = Math.Max(maxY, y);
	}

	private static string Rgb(Pen pen)
	{
		Color c = pen.Color;
		return "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2");
	}

	private void Layer(string name)
	{
		if (!measuring)
		{
			body.Append("<g inkscape:groupmode=\"layer\" inkscape:label=\"").Append(SecurityElement.Escape(name)).Append("\">\n");
		}
	}

	private void EndLayer()
	{
		if (!measuring)
		{
			body.Append("</g>\n");
		}
	}

	private void Polyline(IList<Point> points, int x0, int y0, string color, double width)
	{
		foreach (Point p in points)
		{
			if (measuring)
			{
				Extend(p.X + x0, p.Y + y0);
			}
		}
		if (measuring || points.Count == 0)
		{
			return;
		}
		body.Append("<polyline fill=\"none\" stroke=\"").Append(color).Append("\" stroke-width=\"").Append(F(width)).Append("\" stroke-linecap=\"round\" stroke-linejoin=\"round\" points=\"");
		if (points.Count == 1)
		{
			// Kropka: bardzo krotka kreska.
			body.Append(F(PX(points[0].X + x0))).Append(',').Append(F(PY(points[0].Y + y0))).Append(' ');
			body.Append(F(PX(points[0].X + x0) + 0.01)).Append(',').Append(F(PY(points[0].Y + y0)));
		}
		foreach (Point p in (points.Count == 1) ? new Point[0] : points)
		{
			body.Append(F(PX(p.X + x0))).Append(',').Append(F(PY(p.Y + y0))).Append(' ');
		}
		body.Append("\"/>\n");
	}

	/// <summary>Kreska szkicu (wywolywane przez Polygon.WriteSvg).</summary>
	internal void Line(Point[] points, int x0, int y0, Pen pen)
	{
		Polyline(points, x0, y0, Rgb(pen), 0.25);
	}

	private void TextAt(double wx, double wy, string text, string color, double size, string extra = "")
	{
		if (measuring)
		{
			Extend(wx, wy);
			return;
		}
		body.Append("<text x=\"").Append(F(PX(wx))).Append("\" y=\"").Append(F(PY(wy))).Append("\" font-family=\"sans-serif\" font-size=\"").Append(F(size)).Append("\" fill=\"").Append(color).Append('"').Append(extra).Append('>');
		body.Append(SecurityElement.Escape(text)).Append("</text>\n");
	}

	/// <summary>Napis na szkicu (wywolywane przez TextLabel.WriteSvg); punkt to lewy gorny rog napisu.</summary>
	internal void Text(Point p, int x0, int y0, string text, Pen pen)
	{
		TextAt(p.X + x0, p.Y + y0, text, Rgb(pen), 3.0, " dominant-baseline=\"hanging\"");
	}

	private Point At(Station s)
	{
		return side ? new Point(s.d, s.h) : new Point(s.x, s.y);
	}

	private void Content(Survey survey, Drawing list)
	{
		Layer(Note.L("Domiary", "Splays"));
		for (int k = 0; k < 2; k++)
		{
			for (Station s = (k == 0) ? survey.Template : survey.Actual; s != null; s = s.next)
			{
				for (Station c = s.cross; c != null; c = c.next)
				{
					if (!c.invisible)
					{
						Polyline(new Point[2] { At(s), At(c) }, 0, 0, (k == 0) ? "#ffc8a0" : "#ff9090", 0.1);
					}
				}
			}
		}
		EndLayer();
		Layer(Note.L("Ciąg", "Legs"));
		for (int k = 0; k < 2; k++)
		{
			for (Station s = (k == 0) ? survey.Template : survey.Actual; s != null; s = s.next)
			{
				if (s.start != null && !s.invisible)
				{
					Polyline(new Point[2] { At(s.start), At(s) }, 0, 0, (k == 0) ? "#ffa500" : "#ff0000", 0.35);
				}
			}
		}
		EndLayer();
		list.Sync();
		survey.GetRef(out var x0, out var y0, out var h0, out var d0);
		if (side)
		{
			x0 = d0;
			y0 = h0;
		}
		Layer(Note.L("Szkic", "Sketch"));
		list.WriteSvg(this, x0, y0);
		EndLayer();
		Layer(Note.L("Punkty", "Stations"));
		HashSet<ID> done = new HashSet<ID>();
		for (Station s = survey.Actual; s != null; s = s.next)
		{
			if (s.num != ID.UNDEF && !s.invisible && done.Add(s.num))
			{
				Point p = At(s);
				if (!measuring)
				{
					body.Append("<circle cx=\"").Append(F(PX(p.X))).Append("\" cy=\"").Append(F(PY(p.Y))).Append("\" r=\"0.5\" fill=\"none\" stroke=\"#000000\" stroke-width=\"0.15\"/>\n");
				}
				TextAt(p.X + scale * 0.8, p.Y - scale * 0.8, s.num.ToString(), "#000000", 2.2);
			}
		}
		EndLayer();
		Layer(Note.L("Znaczniki", "Markers"));
		foreach (Note note in survey.notes.list)
		{
			Station s = survey.notes.Locate(note);
			if (s != null && !s.readOnly && survey.notes.Position(note, side, out var nx, out var ny))
			{
				Point p = new Point(nx, ny);
				Pin(p, note);
				if (note.text.Trim() != "")
				{
					TextAt(p.X + scale * 2.2, p.Y - scale * 3.3, note.text.Trim(), "#8e24aa", 2.5);
				}
			}
		}
		EndLayer();
	}

	/// <summary>Pinezka znacznika wbita w punkt p; wymiary w milimetrach na papierze.</summary>
	private void Pin(Point p, Note note)
	{
		const double r = 1.6;
		const double len = 4.2;
		if (measuring)
		{
			Extend(p.X - scale * r, p.Y - scale * (len + r));
			Extend(p.X + scale * (r + 3.0), p.Y);
			return;
		}
		double x = PX(p.X);
		double y = PY(p.Y);
		double a = Math.Acos(r / len);
		double cy = y - len;
		double dx = r * Math.Sin(a);
		double dy = r * Math.Cos(a);
		body.Append("<path d=\"M").Append(F(x)).Append(' ').Append(F(y)).Append(" L").Append(F(x - dx)).Append(' ').Append(F(cy + dy));
		body.Append(" A").Append(F(r)).Append(' ').Append(F(r)).Append(" 0 1 1 ").Append(F(x + dx)).Append(' ').Append(F(cy + dy)).Append(" Z\" fill=\"#8e24aa\" stroke=\"#4a0d5e\" stroke-width=\"0.15\"/>\n");
		string sign = Note.Sign(note.kind);
		if (sign != "")
		{
			body.Append("<text x=\"").Append(F(x)).Append("\" y=\"").Append(F(cy + 0.9)).Append("\" font-family=\"sans-serif\" font-size=\"2.4\" font-weight=\"bold\" text-anchor=\"middle\" fill=\"#ffffff\">").Append(sign).Append("</text>\n");
		}
		if (note.photos.Count > 0)
		{
			double px = x + r + 0.5;
			body.Append("<rect x=\"").Append(F(px)).Append("\" y=\"").Append(F(cy - 0.8)).Append("\" width=\"2.4\" height=\"1.6\" rx=\"0.2\" fill=\"#8e24aa\"/>\n");
			body.Append("<circle cx=\"").Append(F(px + 1.2)).Append("\" cy=\"").Append(F(cy)).Append("\" r=\"0.45\" fill=\"#ffffff\"/>\n");
		}
	}

	/// <summary>Krok siatki i podzialki: okolo 2-5 cm na papierze.</summary>
	private int Step()
	{
		int[] steps = new int[10] { 1000, 2000, 5000, 10000, 20000, 50000, 100000, 200000, 500000, 1000000 };
		foreach (int step in steps)
		{
			if (step / scale >= 20.0)
			{
				return step;
			}
		}
		return 1000000;
	}

	internal static void Write(string name, Survey survey, Drawing list, bool side, int scale)
	{
		survey.Update();
		SvgWriter w = new SvgWriter(side, Math.Max(1, scale));
		w.Content(survey, list);
		if (w.minX > w.maxX)
		{
			w.minX = w.minY = 0.0;
			w.maxX = w.maxY = 1000.0;
		}
		w.measuring = false;
		double width = (w.maxX - w.minX) / w.scale + 2.0 * Margin;
		double height = (w.maxY - w.minY) / w.scale + 2.0 * Margin + Header + 20.0;
		int step = w.Step();
		StringBuilder b = w.body;
		w.Layer(Note.L("Siatka", "Grid"));
		for (double x = Math.Floor(w.minX / step) * step; x <= w.maxX; x += step)
		{
			if (x >= w.minX)
			{
				b.Append("<line x1=\"" + F(w.PX(x)) + "\" y1=\"" + F(Header + Margin) + "\" x2=\"" + F(w.PX(x)) + "\" y2=\"" + F(w.PY(w.maxY)) + "\" stroke=\"#d0d0d0\" stroke-width=\"0.1\"/>\n");
			}
		}
		for (double y = Math.Floor(w.minY / step) * step; y <= w.maxY; y += step)
		{
			if (y >= w.minY)
			{
				b.Append("<line x1=\"" + F(Margin) + "\" y1=\"" + F(w.PY(y)) + "\" x2=\"" + F(w.PX(w.maxX)) + "\" y2=\"" + F(w.PY(y)) + "\" stroke=\"#d0d0d0\" stroke-width=\"0.1\"/>\n");
			}
		}
		w.EndLayer();
		string grid = b.ToString();
		b.Clear();
		w.Content(survey, list);
		string content = b.ToString();
		b.Clear();
		// Opis, podzialka i polnoc.
		w.Layer(Note.L("Opis", "Legend"));
		string title = (Config.actualFile == "") ? "PocketTopo" : Path.GetFileNameWithoutExtension(Config.actualFile);
		title += " - " + (side ? Note.L("przekrój rozwinięty", "extended section") : Note.L("plan", "plan")) + "   1:" + w.scale;
		b.Append("<text x=\"" + F(Margin) + "\" y=\"" + F(Margin + 4.0) + "\" font-family=\"sans-serif\" font-size=\"5\">" + SecurityElement.Escape(title) + "</text>\n");
		double y0 = height - Margin - 6.0;
		double len = step / w.scale;
		for (int i = 0; i < 2; i++)
		{
			b.Append("<rect x=\"" + F(Margin + i * len / 2.0) + "\" y=\"" + F(y0) + "\" width=\"" + F(len / 2.0) + "\" height=\"1.5\" fill=\"" + ((i == 0) ? "#000000" : "#ffffff") + "\" stroke=\"#000000\" stroke-width=\"0.2\"/>\n");
		}
		b.Append("<text x=\"" + F(Margin) + "\" y=\"" + F(y0 + 5.5) + "\" font-family=\"sans-serif\" font-size=\"3\">0</text>\n");
		b.Append("<text x=\"" + F(Margin + len) + "\" y=\"" + F(y0 + 5.5) + "\" font-family=\"sans-serif\" font-size=\"3\" text-anchor=\"middle\">" + step / 1000 + " m</text>\n");
		if (!side)
		{
			double nx = width - Margin - 5.0;
			double ny = y0 - 10.0;
			b.Append("<path d=\"M " + F(nx) + " " + F(ny) + " l 3 12 l -3 -3 l -3 3 z\" fill=\"#000000\"/>\n");
			b.Append("<text x=\"" + F(nx) + "\" y=\"" + F(ny - 1.5) + "\" font-family=\"sans-serif\" font-size=\"4\" text-anchor=\"middle\">N</text>\n");
		}
		w.EndLayer();
		string legend = b.ToString();
		using StreamWriter s = new StreamWriter(name, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		s.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
		s.WriteLine("<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:inkscape=\"http://www.inkscape.org/namespaces/inkscape\" width=\"" + F(width) + "mm\" height=\"" + F(height) + "mm\" viewBox=\"0 0 " + F(width) + " " + F(height) + "\">");
		s.WriteLine("<rect x=\"0\" y=\"0\" width=\"" + F(width) + "\" height=\"" + F(height) + "\" fill=\"#ffffff\"/>");
		s.Write(grid);
		s.Write(content);
		s.Write(legend);
		s.WriteLine("</svg>");
	}

	/// <summary>Nazwy plikow: plan i przekroj obok wybranej nazwy.</summary>
	internal static void WriteBoth(string name, Survey survey, Drawing outline, Drawing sideview, int scale)
	{
		string stem = Path.Combine(Path.GetDirectoryName(name) ?? "", Path.GetFileNameWithoutExtension(name));
		Write(stem + "_plan.svg", survey, outline, side: false, scale);
		Write(stem + Note.L("_przekroj.svg", "_side.svg"), survey, sideview, side: true, scale);
	}
}
