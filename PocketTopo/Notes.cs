using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace PocketTopo;

/// <summary>
/// Znacznik (np. "niezbadane") z opisem i zdjeciami. Stoi w punkcie pomiarowym albo w dowolnym miejscu
/// przy odcinku ciagu: pamieta odcinek, miejsce na nim i przesuniecie w bok, osobno na planie i przekroju.
/// </summary>
internal class Note
{
	internal const int None = 0;

	internal const int Unexplored = 1;

	internal const int Check = 2;

	internal const int Info = 3;

	/// <summary>Kolejnosc rodzajow w okienkach: informacja pierwsza (domyslna).</summary>
	internal static readonly int[] Order = new int[4] { Info, Unexplored, Check, None };

	internal ID id;

	/// <summary>Punkt z ostatniego odszukania; po przenumerowaniu ma juz nowy numer.</summary>
	internal Station station;

	internal int kind;

	internal string text = "";

	/// <summary>Nazwy plikow w podfolderze Pictures obok pliku .top.</summary>
	internal List<string> photos = new List<string>();

	internal ID Id => (station != null && station.num != ID.UNDEF) ? station.num : id;

	/// <summary>Poczatek odcinka, na ktorym stoi znacznik (koniec to id); UNDEF - znacznik stoi w punkcie id.</summary>
	internal ID fromId = ID.UNDEF;

	/// <summary>Punkt poczatkowy z ostatniego odszukania.</summary>
	internal Station from;

	/// <summary>Miejsce na odcinku: 0 - poczatek, 1 - koniec.</summary>
	internal float t = 1f;

	/// <summary>Przesuniecie od miejsca na odcinku [mm]: na planie (x, y) i na przekroju (d, h).</summary>
	internal int planDx;

	internal int planDy;

	internal int sideDx;

	internal int sideDy;

	internal ID FromId => (from != null && from.num != ID.UNDEF) ? from.num : fromId;

	/// <summary>Znacznik stoi na odcinku, a nie w punkcie.</summary>
	internal bool OnLeg => FromId != ID.UNDEF;

	/// <summary>Znacznik nie stoi dokladnie w punkcie (trzeba zapisac jego miejsce).</summary>
	internal bool Placed => OnLeg || planDx != 0 || planDy != 0 || sideDx != 0 || sideDy != 0;

	internal bool Empty => kind == None && text.Trim() == "" && photos.Count == 0;

	internal Note Copy()
	{
		Note note = (Note)MemberwiseClone();
		note.id = Id;
		note.fromId = FromId;
		note.photos = new List<string>(photos);
		return note;
	}

	/// <summary>Kopia w tym samym miejscu, z rodzajem, opisem i zdjeciami z content.</summary>
	internal Note WithContent(Note content)
	{
		Note note = Copy();
		note.kind = content.kind;
		note.text = content.text;
		note.photos = new List<string>(content.photos);
		return note;
	}

	/// <summary>Gdzie stoi: "1.5" albo "1.4 - 1.5" (na odcinku).</summary>
	internal string Where => OnLeg ? (FromId + " - " + Id) : Id.ToString();

	internal static string Name(int kind)
	{
		return kind switch
		{
			Unexplored => L("Niezbadane", "Unexplored"),
			Check => L("Do sprawdzenia", "To check"),
			Info => L("Informacja", "Information"),
			_ => L("Bez znacznika", "No marker"),
		};
	}

	internal static string Sign(int kind)
	{
		return kind switch
		{
			Unexplored => "?",
			Check => "!",
			Info => "i",
			_ => "",
		};
	}

	internal static Pen PenOf(int kind)
	{
		return kind switch
		{
			Unexplored => Notes.orange,
			Check => MainForm.red,
			Info => MainForm.blue,
			_ => MainForm.gray,
		};
	}

	internal static string L(string pl, string en)
	{
		return Lang.T(pl, en);
	}

	/// <summary>Krotki opis, np. do wiersza informacji pod szkicem.</summary>
	internal string Describe()
	{
		string s = (kind != None) ? ("[" + Sign(kind) + "] ") : "";
		s += text;
		if (photos.Count > 0)
		{
			s += " (" + L("zdjęcia: ", "photos: ") + photos.Count + ")";
		}
		return s.Trim();
	}
}

/// <summary>Znaczniki i zdjecia punktow aktualnego pliku.</summary>
internal class Notes
{
	/// <summary>Podfolder na zdjecia, obok pliku .top.</summary>
	internal const string Folder = "Pictures";

	internal static readonly Pen orange = new Pen(Color.FromArgb(255, 140, 0));

	private readonly Survey survey;

	internal readonly List<Note> list = new List<Note>();

	private class NotesOp : Undoable
	{
		private readonly Notes notes;

		private List<Note> other;

		internal NotesOp(Notes notes, List<Note> other)
		{
			obj = this.notes = notes;
			this.other = other;
		}

		internal override bool Do()
		{
			List<Note> current = new List<Note>(notes.list);
			notes.list.Clear();
			notes.list.AddRange(other);
			other = current;
			return true;
		}
	}

	/// <summary>"NPL1" - miejsca znacznikow (odcinek i przesuniecie), za lista znacznikow w dopisku EXT1.</summary>
	private const int PlaceMark = 0x314C504E;

	/// <summary>Wielkosc pinezki z ostatniego rysowania (do trafiania kliknieciem).</summary>
	private int pinR = 9;

	private int pinLen = 22;

	internal Notes(Survey survey)
	{
		this.survey = survey;
	}

	/// <summary>Odcinek znacznika: a - poczatek, b - koniec (punkt id). False - znacznik stoi w punkcie albo odcinka nie ma.</summary>
	internal bool Leg(Note note, out Station a, out Station b)
	{
		a = (b = null);
		if (!note.OnLeg)
		{
			return false;
		}
		ID from = note.FromId;
		ID to = note.Id;
		for (Station s = survey.Actual; s != null; s = s.next)
		{
			if (s.start == null)
			{
				continue;
			}
			if (s.num == to && s.start.num == from)
			{
				a = s.start;
				b = s;
				break;
			}
			if (s.num == from && s.start.num == to)
			{
				a = s;
				b = s.start;
				break;
			}
		}
		if (a == null)
		{
			// Pomiar odcinka zmieniono: wystarcza oba punkty.
			a = survey.SearchById(from);
			b = survey.SearchById(to);
			if (a == null || b == null)
			{
				return false;
			}
		}
		note.from = a;
		note.station = b;
		return true;
	}

	private static void Coords(Station s, bool side, out int x, out int y)
	{
		x = side ? s.d : s.x;
		y = side ? s.h : s.y;
	}

	/// <summary>Miejsce ostrza pinezki w terenie [mm]; side - na przekroju. False - znacznika nie ma gdzie pokazac.</summary>
	internal bool Position(Note note, bool side, out int x, out int y)
	{
		x = (y = 0);
		Station b;
		if (Leg(note, out var a, out b))
		{
			Coords(a, side, out var ax, out var ay);
			Coords(b, side, out var bx, out var by);
			x = ax + (int)Math.Round((bx - ax) * (double)note.t);
			y = ay + (int)Math.Round((by - ay) * (double)note.t);
		}
		else
		{
			b = Locate(note);
			if (b == null)
			{
				return false;
			}
			Coords(b, side, out x, out y);
		}
		if (side && b.readOnly)
		{
			return false;
		}
		x += side ? note.sideDx : note.planDx;
		y += side ? note.sideDy : note.planDy;
		return true;
	}

	/// <summary>Wysokosc miejsca znacznika (h jak w punktach) - do eksportu.</summary>
	internal int Height(Note note)
	{
		if (Leg(note, out var a, out var b))
		{
			return a.h + (int)Math.Round((b.h - a.h) * (double)note.t);
		}
		return Locate(note)?.h ?? 0;
	}

	/// <summary>Najblizszy odcinek ciagu aktualnego pliku i miejsce na nim (0 - punkt a, 1 - punkt b).</summary>
	private bool NearestLeg(bool side, int wx, int wy, out Station a, out Station b, out double t)
	{
		a = (b = null);
		t = 0.0;
		double best = double.MaxValue;
		for (Station s = survey.Actual; s != null; s = s.next)
		{
			Station f = s.start;
			if (f == null || s.readOnly || s.invisible || s.num == ID.UNDEF || f.num == ID.UNDEF)
			{
				continue;
			}
			Coords(f, side, out var x1, out var y1);
			Coords(s, side, out var x2, out var y2);
			double dx = (double)x2 - x1;
			double dy = (double)y2 - y1;
			double len = dx * dx + dy * dy;
			double u = (len > 0.0) ? Math.Max(0.0, Math.Min(1.0, ((wx - x1) * dx + (wy - y1) * dy) / len)) : 1.0;
			double ex = x1 + u * dx - wx;
			double ey = y1 + u * dy - wy;
			double d = ex * ex + ey * ey;
			if (d < best)
			{
				best = d;
				a = f;
				b = s;
				t = u;
			}
		}
		return a != null;
	}

	/// <summary>
	/// Kopia znacznika z ostrzem w miejscu ekranu (sx, sy), przypieta do najblizszego odcinka; null - nie ma
	/// odcinkow. Na drugim widoku przesuniecie zostaje, gdy odcinek sie nie zmienil.
	/// </summary>
	internal Note PlaceAt(Note note, Mapping m, bool side, int sx, int sy)
	{
		m.Prepare();
		m.Screen2World(sx, sy, out var wx, out var wy);
		if (!NearestLeg(side, wx, wy, out var a, out var b, out var t))
		{
			return null;
		}
		bool same = note.OnLeg && ((note.FromId == a.num && note.Id == b.num) || (note.FromId == b.num && note.Id == a.num));
		if (same && note.FromId == b.num)
		{
			// Ten sam odcinek zapisany w druga strone.
			Station c = a;
			a = b;
			b = c;
			t = 1.0 - t;
		}
		Note n = note.Copy();
		n.station = b;
		n.id = b.num;
		n.from = a;
		n.fromId = a.num;
		n.t = (float)t;
		Coords(a, side, out var ax, out var ay);
		Coords(b, side, out var bx, out var by);
		int dx = wx - (ax + (int)Math.Round((bx - ax) * t));
		int dy = wy - (ay + (int)Math.Round((by - ay) * t));
		if (side)
		{
			n.sideDx = dx;
			n.sideDy = dy;
		}
		else
		{
			n.planDx = dx;
			n.planDy = dy;
		}
		if (!same)
		{
			if (side)
			{
				n.planDx = (n.planDy = 0);
			}
			else
			{
				n.sideDx = (n.sideDy = 0);
			}
		}
		return n;
	}

	/// <summary>Nowy znacznik w miejscu ekranu (sx, sy), jeszcze nie dodany; null - nie ma odcinkow.</summary>
	internal Note NewAt(Mapping m, bool side, int sx, int sy)
	{
		return PlaceAt(new Note
		{
			kind = Note.Info
		}, m, side, sx, sy);
	}

	/// <summary>Pinezka pod wskaznikiem (najwyzej narysowana); null - zadna.</summary>
	internal Note NoteAt(Mapping m, bool side, int sx, int sy)
	{
		m.Prepare();
		int reach = Mapping.TapRadius;
		for (int i = list.Count - 1; i >= 0; i--)
		{
			Note note = list[i];
			if (!Position(note, side, out var wx, out var wy))
			{
				continue;
			}
			m.World2Screen(wx, wy, out var x, out var y);
			double head = Math.Sqrt((double)(sx - x) * (sx - x) + (double)(sy - (y - pinLen)) * (sy - (y - pinLen)));
			bool body = Math.Abs(sx - x) <= pinR && sy <= y + reach / 2 && sy >= y - pinLen;
			if (head <= pinR + reach / 2 || body)
			{
				return note;
			}
		}
		return null;
	}

	/// <summary>Zamiana znacznika (old null - nowy, now null lub pusty - usuniecie); mozna cofnac.</summary>
	internal void Replace(Note old, Note now)
	{
		List<Note> next = new List<Note>(list);
		int index = (old != null) ? next.IndexOf(old) : (-1);
		if (index >= 0)
		{
			next.RemoveAt(index);
		}
		else
		{
			index = next.Count;
		}
		if (now != null && !now.Empty)
		{
			next.Insert(Math.Min(index, next.Count), now);
		}
		survey.undo.DoOp(new NotesOp(this, next));
	}

	internal Station Locate(Note note)
	{
		Station s = survey.SearchById(note.Id);
		if (s != null)
		{
			note.station = s;
		}
		return s;
	}

	internal Note For(Station s)
	{
		if (s == null || s.num == ID.UNDEF)
		{
			return null;
		}
		foreach (Note note in list)
		{
			if (note.Id == s.num && !note.OnLeg)
			{
				return note;
			}
		}
		return null;
	}

	/// <summary>Nowy stan znacznika punktu (null albo pusty = usuniecie); mozna cofnac.</summary>
	internal void Set(Station s, Note note)
	{
		List<Note> next = new List<Note>(list);
		Note old = For(s);
		int index = (old != null) ? next.IndexOf(old) : next.Count;
		if (old != null)
		{
			next.Remove(old);
		}
		if (note != null && (note.kind != Note.None || note.text != "" || note.photos.Count > 0))
		{
			note.station = s;
			note.id = s.num;
			next.Insert(Math.Min(index, next.Count), note);
		}
		survey.undo.DoOp(new NotesOp(this, next));
	}

	/// <summary>Folder zdjec aktualnego pliku albo null, gdy plik nie ma jeszcze nazwy.</summary>
	internal static string PhotoFolder()
	{
		string dir = DataSet.ActualDirectory();
		return string.IsNullOrEmpty(dir) || !Path.HasExtension(Config.actualFile) ? null : Path.Combine(dir, Folder);
	}

	/// <summary>Wolna nazwa zdjecia: plik_punkt_numer.jpg.</summary>
	internal static string NewPhotoName(Station s, string extension)
	{
		string dir = PhotoFolder();
		string name = Path.GetFileNameWithoutExtension(Config.actualFile) + "_" + s.num.ToString().Replace('.', '-');
		foreach (char c in Path.GetInvalidFileNameChars())
		{
			name = name.Replace(c, '_');
		}
		for (int i = 1; ; i++)
		{
			string file = name + "_" + i + extension;
			if (!File.Exists(Path.Combine(dir, file)))
			{
				return file;
			}
		}
	}

	/// <summary>
	/// Pinezki znacznikow; side - na przekroju (tylko aktualny plik). Wybrany znacznik (chosen) jest
	/// podswietlony razem ze swoim odcinkiem, a w czasie przeciagania stoi w miejscu ekranu (dragX, dragY).
	/// </summary>
	internal void Paint(Graphics g, Mapping m, bool side, Note chosen = null, int dragX = int.MinValue, int dragY = 0)
	{
		if (list.Count == 0)
		{
			return;
		}
		m.Prepare();
		int h = Math.Max(4, (int)g.MeasureString("?", MainForm.labelFont).Height);
		pinR = Math.Max(3, h * 3 / 4);
		pinLen = pinR * 5 / 2;
		foreach (Note note in list)
		{
			if (!Position(note, side, out var wx, out var wy))
			{
				continue;
			}
			m.World2Screen(wx, wy, out var sx, out var sy);
			if (note == chosen)
			{
				if (Leg(note, out var a, out var b))
				{
					Coords(a, side, out var ax, out var ay);
					Coords(b, side, out var bx, out var by);
					m.World2Screen(ax, ay, out var x1, out var y1);
					m.World2Screen(bx, by, out var x2, out var y2);
					Drawing.WideLine(g, MainForm.selected, Config.LegWidth, x1, y1, x2, y2);
				}
				if (dragX != int.MinValue)
				{
					sx = dragX;
					sy = dragY;
				}
				Ring(g, sx, sy - pinLen, pinR + Math.Max(3, pinR / 2));
			}
			Mark(g, note, sx, sy, h);
		}
	}

	/// <summary>Okrag wokol glowki wybranej pinezki.</summary>
	private static void Ring(Graphics g, int x, int y, int r)
	{
		Point[] points = new Point[25];
		for (int i = 0; i < points.Length; i++)
		{
			double a = Math.PI * 2.0 * i / (points.Length - 1);
			points[i] = new Point(x + (int)Math.Round(r * Math.Cos(a)), y + (int)Math.Round(r * Math.Sin(a)));
		}
		float width = MainForm.selected.Width;
		MainForm.selected.Width = 2 * Config.LineWidth;
		g.DrawLines(MainForm.selected, points);
		MainForm.selected.Width = width;
	}

	/// <summary>Kolor pinezki: fioletowy, ktorego nie ma wsrod olowkow szkicu.</summary>
	internal static readonly Color PinColor = Color.FromArgb(142, 36, 170);

	internal static readonly Color PinEdgeColor = Color.FromArgb(74, 13, 94);

	private static readonly SolidBrush pinBrush = new SolidBrush(PinColor);

	private static readonly Pen pinEdge = new Pen(PinEdgeColor);

	private static readonly SolidBrush white = new SolidBrush(Color.White);

	private static readonly StringFormat center = new StringFormat
	{
		Alignment = StringAlignment.Center
	};

	/// <summary>
	/// Obrys pinezki wbitej ostrzem w punkt (x, y): okragla glowka o promieniu r, ktorej srodek
	/// jest len nad ostrzem, i dwa boki styczne do glowki. Ostatni punkt powtarza pierwszy.
	/// </summary>
	internal static Point[] PinOutline(int x, int y, int r, int len)
	{
		const int steps = 16;
		double a = Math.Acos((double)r / len);
		Point[] points = new Point[steps + 3];
		points[0] = new Point(x, y);
		for (int i = 0; i <= steps; i++)
		{
			// Kat liczony od kierunku w dol; luk idzie gora od lewego do prawego boku.
			double t = -a - (2.0 * Math.PI - 2.0 * a) * i / steps;
			points[i + 1] = new Point((int)Math.Round(x + r * Math.Sin(t)), (int)Math.Round(y - len + r * Math.Cos(t)));
		}
		points[steps + 2] = points[0];
		return points;
	}

	private static void Mark(Graphics g, Note note, int x, int y, int h)
	{
		int r = Math.Max(3, h * 3 / 4);
		int len = r * 5 / 2;
		Point[] pin = PinOutline(x, y, r, len);
		g.FillPolygon(pinBrush, pin);
		pinEdge.Width = Config.LineWidth;
		g.DrawLines(pinEdge, pin);
		string sign = Note.Sign(note.kind);
		if (sign != "")
		{
			g.DrawString(sign, MainForm.labelFont, white, x, y - len - h / 2, center);
		}
		if (note.photos.Count > 0)
		{
			// Aparat fotograficzny z prawej strony glowki: fioletowy prostokat z bialym obiektywem.
			int w = Math.Max(4, h * 4 / 5);
			int px = x + r + Math.Max(2, r / 3);
			int py = y - len - w / 3;
			int ch = w * 2 / 3;
			g.FillPolygon(pinBrush, new Point[4] { new Point(px, py), new Point(px + w, py), new Point(px + w, py + ch), new Point(px, py + ch) });
			int l = Math.Max(1, w / 5);
			int lx = px + w / 2;
			int ly = py + ch / 2;
			g.FillPolygon(white, new Point[4] { new Point(lx - l, ly - l), new Point(lx + l, ly - l), new Point(lx + l, ly + l), new Point(lx - l, ly + l) });
		}
	}

	internal void Write(BinaryWriter w)
	{
		w.Write(list.Count);
		FileWriter fw = new FileWriter(w);
		foreach (Note note in list)
		{
			note.Id.Write(fw);
			w.Write((byte)note.kind);
			w.Write(note.text);
			w.Write(note.photos.Count);
			foreach (string photo in note.photos)
			{
				w.Write(photo);
			}
		}
		if (list.Exists((Note n) => n.Placed))
		{
			// Starsze wersje tu konczyly czytanie: miejsca sa osobnym blokiem na koncu.
			w.Write(PlaceMark);
			foreach (Note note in list)
			{
				note.FromId.Write(fw);
				w.Write(note.t);
				w.Write(note.planDx);
				w.Write(note.planDy);
				w.Write(note.sideDx);
				w.Write(note.sideDy);
			}
		}
	}

	/// <summary>Czyta znaczniki; end - koniec dopisku (za nim moga byc miejsca znacznikow).</summary>
	internal void Read(BinaryReader r, long end)
	{
		list.Clear();
		int count = r.ReadInt32();
		if (count < 0 || count > 100000)
		{
			throw new FormatException();
		}
		FileReader fr = new FileReader(r, 3);
		for (int i = 0; i < count; i++)
		{
			Note note = new Note();
			note.id = ID.Read(fr);
			note.kind = r.ReadByte();
			note.text = r.ReadString();
			int photos = r.ReadInt32();
			if (photos < 0 || photos > 10000)
			{
				throw new FormatException();
			}
			for (int j = 0; j < photos; j++)
			{
				note.photos.Add(r.ReadString());
			}
			list.Add(note);
		}
		if (r.BaseStream.Position + 4 <= end && r.ReadInt32() == PlaceMark)
		{
			foreach (Note note in list)
			{
				note.fromId = ID.Read(fr);
				note.t = Math.Max(0f, Math.Min(1f, r.ReadSingle()));
				note.planDx = r.ReadInt32();
				note.planDy = r.ReadInt32();
				note.sideDx = r.ReadInt32();
				note.sideDy = r.ReadInt32();
			}
		}
	}
}
