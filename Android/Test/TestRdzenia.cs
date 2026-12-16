#if !NETFRAMEWORK
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;

namespace PocketTopo;

/// <summary>Sprawdza logike aplikacji na Androida bez telefonu. Argumenty: rdzen plik.top folder_roboczy</summary>
internal static class TestRdzenia
{
	private static int bad;

	private static void Eq(string name, object got, object want)
	{
		bool ok = Equals(got, want);
		bad += ok ? 0 : 1;
		Console.WriteLine((ok ? "OK   " : "BLAD ") + name + ": " + got + (ok ? "" : "  (powinno byc " + want + ")"));
	}

	private class Svg : Graphics
	{
		internal readonly StringBuilder text = new StringBuilder();

		internal int Lines;

		private static string N(float v) => v.ToString(CultureInfo.InvariantCulture);

		private static string Style(Pen p) => " fill='none' stroke='rgb(" + p.Color.R + "," + p.Color.G + "," + p.Color.B + ")' stroke-linecap='round' stroke-linejoin='round' stroke-width='" + N(p.Width * 1.8f) + "'" + (p.DashStyle == DashStyle.Dash ? " stroke-dasharray='12 8'" : "");

		public override void Clear(Color c)
		{
			text.Append("<rect width='100%' height='100%' fill='white'/>");
		}

		public override void DrawLine(Pen p, int x1, int y1, int x2, int y2)
		{
			Lines++;
			text.Append("<path d='M" + x1 + " " + y1 + "L" + x2 + " " + y2 + "'" + Style(p) + "/>");
		}

		public override void DrawLines(Pen p, Point[] pts)
		{
			Lines++;
			text.Append("<polyline points='");
			foreach (Point q in pts)
			{
				text.Append(q.X + "," + q.Y + " ");
			}
			text.Append("'" + Style(p) + "/>");
		}

		public override void DrawEllipse(Pen p, int x, int y, int w, int h)
		{
			text.Append("<circle cx='" + N(x + w / 2f) + "' cy='" + N(y + h / 2f) + "' r='" + N(w * 0.9f) + "'" + Style(p) + "/>");
		}

		public override void DrawString(string s, Font f, Brush b, float x, float y, StringFormat t)
		{
			bool center = t != null && t.Alignment == StringAlignment.Center;
			text.Append("<text font-family='Roboto,Arial' font-size='" + N(f.Pixels) + "' x='" + N(x + (center ? 0 : 4)) + "' y='" + N(y + f.Pixels * 0.93f) + "'" + (center ? " text-anchor='middle'" : "") + ">" + System.Net.WebUtility.HtmlEncode(s) + "</text>");
		}

		public override SizeF MeasureString(string s, Font f) => new SizeF(s.Length * f.Pixels / 2f, f.Pixels * 1.17f);
	}

	private static string Draw(Action<Graphics> paint, string file)
	{
		Svg svg = new Svg();
		// Pierwsze rysowanie moze tylko ustawic widok na poczatek danych.
		paint(new Svg());
		paint(svg);
		File.WriteAllText(file, "<svg xmlns='http://www.w3.org/2000/svg' width='412' height='732' viewBox='0 0 648 1152'>" + svg.text + "</svg>");
		return svg.Lines.ToString();
	}

	private static byte[] Packet(int mm, int az, int inc, DateTime t)
	{
		byte[] p = new byte[64];
		for (int i = 45; i < 56; i++)
		{
			p[i] = 255;
		}
		p[0] = 1;
		p[1] = 255;
		p[2] = (byte)(mm >> 16);
		p[3] = (byte)mm;
		p[4] = (byte)(mm >> 8);
		p[5] = (byte)az;
		p[6] = (byte)(az >> 8);
		p[7] = (byte)inc;
		p[8] = (byte)(inc >> 8);
		uint u = (uint)(t - new DateTime(1970, 1, 1)).TotalSeconds;
		for (int i = 0; i < 4; i++)
		{
			p[17 + i] = (byte)(u >> (8 * i));
		}
		return p;
	}

	internal static int Run(string top, string work)
	{
		CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
		Directory.CreateDirectory(work);
		top = Path.GetFullPath(top);
		Directory.SetCurrentDirectory(work);
		foreach (string f in Directory.GetFiles(".", "*.top", SearchOption.AllDirectories))
		{
			File.Delete(f);
		}
		MainForm m = new MainForm();
		m.mapView.Width = m.sketchView.Width = 648;
		m.mapView.Height = m.sketchView.Height = 1152;
		m.LoadLast();
		Station S(int i) => (Station)m.database[i];
		string R(int i) => S(i).From + ">" + S(i).To + " " + S(i).Dist + " " + S(i).Azimuth + " " + S(i).Incl;
		Eq("nowy plik", m.database.Count + " " + S(0).From, "1 1.0");
		Eq("nowy plik niezmieniony", DataSet.Dirty, false);
		Eq("kropka", m.Change(m.database, 0, 2, "5.25") + " " + S(0).Dist, "True 5,250");
		Eq("przecinek", m.Change(m.database, 0, 3, "270,5") + " " + S(0).Azimuth, "True 270,5");
		Eq("zla liczba", m.Change(m.database, 0, 4, "1-2") + " " + S(0).Incl, "False 0,0");
		Eq("deklinacja", m.Change(m.database, 0, Station.DeclCol, "5.2") + " " + S(0).Decl, "True 5,20");
		Eq("data", m.Change(m.database, 0, Station.DateCol, "2026.12.01") + " " + S(0).Date, "True 2026.12.01");
		Eq("zla data", m.Change(m.database, 0, Station.DateCol, "2026.13.01"), false);
		m.survey.undo.DoUndo();
		m.survey.undo.DoRedo();
		Eq("cofnij i ponow", S(0).Date, "2026.12.01");
		Eq("jest zmiana", DataSet.Dirty, true);

		Config.portName = Cavway.PortName;
		List<string> sent = new List<string>();
		Cavway.sender = b => sent.Add(BitConverter.ToString(b));
		for (int i = 0; i < 3; i++)
		{
			Cavway.Receive(Packet(4000 + i, 9000 + i, 300, DateTime.Today.AddHours(8).AddSeconds(i)));
		}
		Eq("przed zapisem bez potwierdzen", sent.Count, 0);
		m.StoreCavway();
		Eq("Cavway: trzy pomiary = ciag", m.database.Count + " " + R(3), "4 1.0>1.1 4,002 49,4 1,6");
		Eq("potwierdzenia", sent.Count, 3);
		Eq("ostatni wiersz zaznaczony", m.survey.selectedRow, 3);

		// Szkic: linia czarna, cofniecie, gumka, dwa palce.
		m.sketchView.Setup(m.outline, m.outlineMap, side: false);
		Draw(g => m.sketchView.PaintDirect(g), "pusty.svg");
		m.sketchView.pen = MainForm.blue;
		m.sketchView.Down(100, 100);
		for (int i = 1; i < 40; i++)
		{
			m.sketchView.Move(100 + i * 5, 100 + (i * i) / 8);
		}
		m.sketchView.Up(0, 0);
		Eq("linia narysowana", m.outline.CanUndo(), true);
		m.sketchView.Down(300, 300);
		m.sketchView.Move(310, 310);
		m.sketchView.BreakLine(remove: true);
		Eq("drugi palec usuwa zaczeta linie", m.outline.CanRedo(), true);
		m.outlineMap.Screen2World(200, 700, out var wx, out var wy);
		m.outlineMap.SetScale(m.outlineMap.ScaleFactor() / 2.0, 200, 700);
		m.outlineMap.World2Screen(wx, wy, out var sx, out var sy);
		Eq("punkt pod palcami stoi", Math.Abs(sx - 200) <= 1 && Math.Abs(sy - 700) <= 1, true);
		Eq("skala", m.outlineMap.ScaleText(), "1:250");

		// Zamkniecie przez system i powrot z kopii awaryjnej.
		m.dataSet.BackupNow();
		MainForm m2 = new MainForm();
		m2.LoadLast();
		Eq("po przerwaniu: wiersze", m2.database.Count, 4);
		Eq("po przerwaniu: szkic", m2.outline.CanUndo() + " " + DataSet.Dirty, "False True");
		m = m2;
		m.mapView.Width = m.sketchView.Width = 648;
		m.mapView.Height = m.sketchView.Height = 1152;
		string saved = Path.Combine(Directory.GetCurrentDirectory(), "zapis.top");
		m.SaveFile(saved);
		Eq("zapisane", DataSet.Dirty + " " + File.Exists("~back1.top") + " " + new FileInfo(saved).Length, "False False " + new FileInfo(saved).Length);
		m.NewFile();
		Eq("nowy plik w folderze widzi poprzedni", S2(m), "True");
		m.NewCave();
		Eq("nowa jaskinia", m.database.Count + " " + m.references.Count, "1 0");
		Eq("otwarcie", m.OpenFile(saved) + " " + m.database.Count, "True 4");

		// Prawdziwy plik (kopia).
		Eq("plik z archiwum", m.OpenFile(top), true);
		Console.WriteLine("wiersze: " + m.database.Count);
		m.mapView.Setup();
		Console.WriteLine("linie na mapie: " + Draw(g => m.mapView.PaintDirect(g), "mapa.svg") + ", " + m.mapMap.ScaleText());
		m.sketchView.pen = null;
		m.sketchView.Setup(m.outline, m.outlineMap, side: false);
		Console.WriteLine("linie na planie: " + Draw(g => m.sketchView.PaintDirect(g), "plan.svg") + ", " + m.outlineMap.ScaleText());
		m.sketchView.Setup(m.sideview, m.sideviewMap, side: true);
		Console.WriteLine("linie na przekroju: " + Draw(g => m.sketchView.PaintDirect(g), "przekroj.svg") + ", " + m.sideviewMap.ScaleText());
		string again = Path.Combine(Directory.GetCurrentDirectory(), "ponownie.top");
		m.dataSet.Write(again);
		byte[] a = File.ReadAllBytes(top), b2 = File.ReadAllBytes(again);
		int diff = 0;
		for (int i = 0; i < Math.Min(a.Length, b2.Length); i++)
		{
			diff += (a[i] != b2[i]) ? 1 : 0;
		}
		Eq("ponowny zapis: dlugosc", b2.Length, a.Length);
		Console.WriteLine("rozne bajty (tylko skala widoku): " + diff);
		Console.WriteLine("Bledy: " + bad);
		return bad;
	}

	private static string S2(MainForm m)
	{
		bool all = m.database.Count > 1;
		for (int i = 0; i < m.database.Count; i++)
		{
			all &= ((Station)m.database[i]).readOnly;
		}
		return all.ToString();
	}
}
#endif
