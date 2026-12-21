#if !NETFRAMEWORK
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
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

		public override void FillPolygon(Brush b, Point[] pts)
		{
			Color c = ((SolidBrush)b).Color;
			text.Append("<polygon points='");
			foreach (Point q in pts)
			{
				text.Append(q.X + "," + q.Y + " ");
			}
			text.Append("' fill='rgb(" + c.R + "," + c.G + "," + c.B + ")'/>");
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

		// Inne przyrzady BLE (eksperymentalnie).
		string Shot(CavwayShot s) => (s == null) ? "null" : (s.dist + " " + s.azimuth + " " + s.incl + " " + s.calibration);
		byte[] F(params float[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
		Config.portName = Cavway.PortNames[3];
		Eq("SAP6", Shot(Cavway.ParseAny(new byte[1] { 7 }.Concat(F(90f, -45f, 0f, 12.345f)).ToArray(), null)), "12345 16384 -8192 False");
		Eq("SAP5 (DistoX)", Shot(Cavway.ParseAny(new byte[8] { 0x41, 0x10, 0x27, 0, 0x40, 0, 0x20, 0 }, null)), "75536 16384 8192 False");
		Config.portName = Cavway.PortNames[1];
		Eq("DistoX-BLE", Shot(Cavway.ParseAny(new byte[17] { 0x5f, 0x01, 0xd2, 0x04, 0, 0x80, 0, 0, 0, 0x04, 0, 0, 0, 0, 0, 0, 0 }, null)), "1234 -32768 0 False");
		Config.portName = Cavway.PortNames[2];
		Eq("BRIC", Shot(Cavway.ParseAny(new byte[8] { 0xea, 0x07, 12, 21, 10, 0, 0, 0 }.Concat(F(5.5f, 180f, 10f)).ToArray(), Cavway.BricPrimary)), "5500 -32768 1820 False");
		Eq("BRIC: inna charakterystyka", Shot(Cavway.ParseAny(new byte[20], "000058d2-0000-1000-8000-00805f9b34fb")), "null");
		Config.portName = Cavway.PortName;

		// Jezyki: slownik nowych tekstow.
		CultureInfo ui = CultureInfo.CurrentUICulture;
		string Po(string code, string pl, string en)
		{
			CultureInfo.CurrentUICulture = new CultureInfo(code);
			string text = Lang.T(pl, en);
			CultureInfo.CurrentUICulture = ui;
			return text;
		}
		Eq("jezyk pl", Po("pl", "Zapisz", "Save"), "Zapisz");
		Eq("jezyk en", Po("en", "Zapisz", "Save"), "Save");
		Eq("jezyk hu", Po("hu", "Zapisz", "Save"), "Mentés");
		Eq("jezyk cs + nowa linia", Po("cs", "", "Cannot read the file:\n"), "Soubor nelze přečíst:\n");
		Eq("jezyk es spacje", Po("es", "", "Last "), "Últimas ");
		Eq("jezyk de", Po("de", "", "Station"), "Messpunkt");
		Eq("brak tlumaczenia", Po("it", "", "Xyz nieznane"), "Xyz nieznane");
		foreach (string[] l in Lang.Languages)
		{
			if (l[0] != "pl" && l[0] != "en" && l[0] != "sl")
			{
				Eq("slownik " + l[0], Po(l[0], "", "Loop closure") != "Loop closure", true);
			}
		}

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

		// Wybor odcinka: przy podobnej odleglosci wygrywa ostatnio zmierzony.
		{
			Station sOld = new Station(), sNew = new Station();
			sOld.idx = 3;
			sNew.idx = 40;
			SketchFrame.Leg legOld = new SketchFrame.Leg { station = sOld, x1 = 0, y1 = 0, x2 = 1000, y2 = 0, usable = true };
			SketchFrame.Leg legNew = new SketchFrame.Leg { station = sNew, x1 = 0, y1 = 100, x2 = 1000, y2 = 100, usable = true };
			SketchFrame fr = new SketchFrame(new SketchFrame.Leg[2] { legNew, legOld });
			Eq("podobnie blisko: nowszy", fr.Preferred(500, 40, 50), 0);
			Eq("wyraznie blizej: starszy", fr.Preferred(500, 5, 50), 1);
			Eq("bez wagi: najblizszy", fr.Preferred(500, 40, 0), 1);
		}

		// Rolka: skala zmienia sie wokol kursora, punkt pod kursorem zostaje w miejscu.
		Mapping zm = m.sketchView.Map;
		zm.Screen2World(120, 90, out var zx1, out var zy1);
		string zs = zm.ScaleText();
		zm.ZoomAt(true, 120, 90);
		zm.Screen2World(120, 90, out var zx2, out var zy2);
		Eq("rolka przybliza", zm.ScaleText() != zs, true);
		Eq("punkt pod kursorem zostaje", System.Math.Abs(zx2 - zx1) <= 1 && System.Math.Abs(zy2 - zy1) <= 1, true);
		zm.ZoomAt(false, 120, 90);
		zm.Screen2World(120, 90, out zx2, out zy2);
		Eq("rolka oddala", zm.ScaleText() == zs && System.Math.Abs(zx2 - zx1) <= 1 && System.Math.Abs(zy2 - zy1) <= 1, true);

		// Blokada odcinka tylko z menu: dotkniecie strzalka niczego nie blokuje.
		int bx = -1, by = -1;
		for (int yy = 0; yy < 800 && bx < 0; yy += 4)
		{
			for (int xx = 0; xx < 600; xx += 4)
			{
				if (m.sketchView.LockChoice(xx, yy, out Station l, out _) && l != null)
				{
					bx = xx;
					by = yy;
					break;
				}
			}
		}
		Eq("jest odcinek pod palcem", bx >= 0, true);
		m.sketchView.pen = null;
		m.sketchView.Down(bx, by);
		m.sketchView.Up(bx, by);
		Eq("dotkniecie nie blokuje", m.sketchView.Locked == null, true);
		m.sketchView.LockChoice(bx, by, out Station lockLeg, out string lockText);
		m.sketchView.Lock(lockLeg);
		Eq("blokada z menu", (m.sketchView.Locked == lockLeg) + " " + lockText, "True " + Lang.T("Przypinaj nowe kreski do odcinka ", "Pin new lines to leg ") + lockLeg.from + " - " + lockLeg.to);
		Draw(g => m.sketchView.PaintDirect(g), "blokada.svg");
		Eq("napis na dole", m.sketchView.footer.Contains(Lang.T("Kreski przypinane do ", "New lines pinned to ") + lockLeg.from), true);
		Eq("menu odblokuj", m.sketchView.LockChoice(bx, by, out Station none, out string unlockText) && none == null && unlockText.StartsWith(Lang.T("Odblokuj odcinek", "Unlock leg")), true);
		m.sketchView.Lock(null);
		Eq("odblokowane", m.sketchView.Locked == null, true);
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

		// Znacznik w polowie odcinka, przesuniety narzedziem "Popraw", zapisany i wczytany.
		m.sketchView.Setup(m.outline, m.outlineMap, side: false);
		Station leg = m.survey.Actual;
		while (leg != null && (leg.start == null || leg.num == ID.UNDEF || leg.start.num == ID.UNDEF || leg.readOnly))
		{
			leg = leg.next;
		}
		m.outlineMap.Prepare();
		m.outlineMap.World2Screen((leg.x + leg.start.x) / 2, (leg.y + leg.start.y) / 2, out var mx, out var my);
		Note note = m.survey.notes.NewAt(m.outlineMap, false, mx, my);
		Eq("znacznik na odcinku", note != null && note.OnLeg && note.t > 0.4f && note.t < 0.6f, true);
		note.text = "test";
		m.survey.notes.Replace(null, note);
		Draw(g => m.sketchView.PaintDirect(g), "plan-znacznik.svg");
		m.survey.notes.Position(note, false, out var nx, out var ny);
		m.outlineMap.World2Screen(nx, ny, out var tx, out var ty);
		m.sketchView.editTool = true;
		m.sketchView.Down(tx, ty - 15);
		m.sketchView.Move(tx + 20, ty - 15);
		m.sketchView.Move(tx + 60, ty - 15);
		m.sketchView.Up(tx + 60, ty - 15);
		m.sketchView.editTool = false;
		Note moved = m.survey.notes.list[m.survey.notes.list.Count - 1];
		m.survey.notes.Position(moved, false, out var nx2, out var ny2);
		m.outlineMap.World2Screen(nx2, ny2, out var tx2, out var ty2);
		Eq("pinezka przesunieta", Math.Abs(tx2 - tx - 60) <= 2 && Math.Abs(ty2 - ty) <= 2 && moved != note, true);
		Draw(g => m.sketchView.PaintDirect(g), "plan-przesuniety.svg");
		m.sketchView.Setup(m.sideview, m.sideviewMap, side: true);
		Draw(g => m.sketchView.PaintDirect(g), "przekroj-znacznik.svg");
		string want = moved.Where + " " + moved.t + " " + moved.planDx + " " + moved.planDy + " " + moved.sideDx + " " + moved.sideDy + " " + moved.text;
		string withNote = Path.Combine(Directory.GetCurrentDirectory(), "znaczniki.top");
		m.SaveFile(withNote);
		Eq("otwarcie ze znacznikiem", m.OpenFile(withNote), true);
		Note read = m.survey.notes.list[m.survey.notes.list.Count - 1];
		Eq("znacznik po wczytaniu", read.Where + " " + read.t + " " + read.planDx + " " + read.planDy + " " + read.sideDx + " " + read.sideDy + " " + read.text, want);
		Console.WriteLine("znacznik: " + want);

		// Napis stoi tam, gdzie kliknieto.
		m.sketchView.Setup(m.outline, m.outlineMap, side: false);
		Draw(g => m.sketchView.PaintDirect(g), "przed-napisem.svg");
		SketchView.AskText = delegate(string initial, Action<string> ok)
		{
			ok("napis");
		};
		m.sketchView.textTool = true;
		m.sketchView.Down(250, 400);
		m.sketchView.Up(250, 400);
		m.sketchView.textTool = false;
		TextLabel label = m.outline.Labels()[m.outline.Labels().Count - 1];
		Draw(g => m.sketchView.PaintDirect(g), "napis.svg");
		m.outlineMap.AltWorld2Screen(label.Points[0].X, label.Points[0].Y, out var lx, out var ly);
		Eq("napis w miejscu klikniecia", lx + "," + ly, "250,400");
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
