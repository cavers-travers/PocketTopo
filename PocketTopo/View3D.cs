using System;
using System.Drawing;
using System.Globalization;
#if !MOBILE
using System.Drawing.Drawing2D;
#endif
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Podglad przestrzenny ciagu (rzut rownolegly), tylko do ogladania. Ekran obraca sie wokol punktu,
/// ktory jest w jego srodku. Wspolny dla PC i Androida; osie: X - wschod, Y - polnoc, Z - gora.
/// </summary>
internal class View3D : Control
{
	private struct Box
	{
		internal double minX;

		internal double minY;

		internal double minZ;

		internal double maxX;

		internal double maxY;

		internal double maxZ;

		internal void Add(Station s)
		{
			minX = Math.Min(minX, s.x);
			maxX = Math.Max(maxX, s.x);
			minY = Math.Min(minY, -(double)s.y);
			maxY = Math.Max(maxY, -(double)s.y);
			minZ = Math.Min(minZ, -(double)s.h);
			maxZ = Math.Max(maxZ, -(double)s.h);
		}
	}

	private const double StartYaw = 0.5;

	private const double StartPitch = 0.5;

	private static readonly Pen gridPen = new Pen(Color.FromArgb(200, 208, 214));

	private static readonly Pen gridEditPen = new Pen(Color.FromArgb(150, 175, 205));

	private static readonly SolidBrush handleBrush = new SolidBrush(Color.FromArgb(110, 125, 140));

	private static readonly SolidBrush handleActiveBrush = new SolidBrush(Color.FromArgb(0, 120, 215));

	private static readonly Pen splayPen = new Pen(Color.FromArgb(255, 160, 160));

	private static readonly Pen otherSplayPen = new Pen(Color.FromArgb(255, 215, 150));

	private static readonly Pen[] axisPens = new Pen[3]
	{
		new Pen(Color.FromArgb(220, 0, 0)) { Width = 2f },
		new Pen(Color.FromArgb(0, 160, 0)) { Width = 2f },
		new Pen(Color.FromArgb(0, 0, 230)) { Width = 2f }
	};

	private static readonly Brush[] axisBrushes = new Brush[3]
	{
		new SolidBrush(Color.FromArgb(220, 0, 0)),
		new SolidBrush(Color.FromArgb(0, 160, 0)),
		new SolidBrush(Color.FromArgb(0, 0, 230))
	};

	private static readonly string[] axisNames = new string[3] { "X", "Y", "Z" };

	internal Survey survey;

	/// <summary>True: ciag z domiarami, false: sam ciag.</summary>
	private bool splays;

	/// <summary>Kierunek patrzenia (azymut) i pochylenie w radianach; pochylenie 90 stopni to plan.</summary>
	private double yaw = StartYaw;

	private double pitch = StartPitch;

	/// <summary>Punkt w srodku ekranu [mm].</summary>
	private double cx;

	private double cy;

	private double cz;

	/// <summary>Milimetry w terenie na jeden punkt ekranu.</summary>
	private double scale = 100.0;

	/// <summary>Plik, do ktorego dopasowano widok; null - trzeba dopasowac.</summary>
	private string fitted;

	private double sinYaw;

	private double cosYaw;

	private double sinPitch;

	private double cosPitch;

	private int lines;

	/// <summary>Klikniety punkt, ktorego opis jest na dole; null - zaden.</summary>
	private Station tapped;

	/// <summary>Wysokosc kraty (os Z) [mm]; NaN - pod najnizszym punktem jaskini.</summary>
	private double gridZ = double.NaN;

	/// <summary>Plik, dla ktorego ustawiono wysokosc kraty.</summary>
	private string gridFile;

	/// <summary>Najnizszy punkt jaskini przy ostatnim rysowaniu [mm].</summary>
	private double gridBase;

	/// <summary>Rogi kraty w terenie [mm] i na ekranie, z ostatniego rysowania.</summary>
	private readonly double[] cornerWX = new double[4];

	private readonly double[] cornerWY = new double[4];

	private readonly double[] cornerX = new double[4];

	private readonly double[] cornerY = new double[4];

	private bool cornersKnown;

	/// <summary>Rog, za ktory przesuwa sie krate; -1 - zaden.</summary>
	private int activeCorner = -1;

	/// <summary>Okienko z wysokoscia kraty jest pokazane.</summary>
	internal bool gridEditing;

	/// <summary>Miejsce okienka wysokosci (lewy gorny rog) w punktach widoku.</summary>
	internal int gridBoxX;

	internal int gridBoxY;

	/// <summary>Menu punktu (prawy przycisk, przytrzymanie palca): punkt i miejsce na ekranie.</summary>
	internal Action<Station, int, int> StationMenu;

	/// <summary>Punkt najblizszy miejscu (x, y) w zasiegu trafiania; null - zaden. Wybrany punkt dostaje opis na dole.</summary>
	internal Station StationAt(double x, double y)
	{
		Prepare();
		Station result = null;
		double dist = Mapping.TapRadius * 1.5;
		foreach (Station s in GetVisible())
		{
			if (s.num == ID.UNDEF)
			{
				continue;
			}
			Project(s, out var sx, out var sy);
			double d = Math.Abs(x - sx) + Math.Abs(y - sy);
			if (d < dist)
			{
				dist = d;
				result = s;
			}
		}
		if (result != null)
		{
			tapped = result;
			EndGridEdit();
			Invalidate();
		}
		return result;
	}

	/// <summary>Pokazuje lub odswieza (true) albo chowa (false) okienko wysokosci kraty; dostarcza je PC lub Android.</summary>
	internal Action<bool> GridBox;

	internal void Setup(bool splays)
	{
		this.splays = splays;
		tapped = null;
		EndGridEdit();
		Invalidate();
	}

	/// <summary>Polowa boku uchwytu w rogu kraty.</summary>
	private static int HandleSize => Math.Max(5, Mapping.TapRadius / 2);

	/// <summary>Uchwyt kraty w miejscu (x, y); -1 - brak.</summary>
	internal int HandleAt(double x, double y)
	{
		if (!cornersKnown)
		{
			return -1;
		}
		int result = -1;
		double best = Mapping.TapRadius + HandleSize;
		for (int i = 0; i < 4; i++)
		{
			double d = Math.Abs(x - cornerX[i]) + Math.Abs(y - cornerY[i]);
			if (d < best)
			{
				best = d;
				result = i;
			}
		}
		return result;
	}

	/// <summary>Chwyta krate za uchwyt w miejscu (x, y) i pokazuje okienko wysokosci; false - tam nie ma uchwytu.</summary>
	internal bool GrabGrid(double x, double y)
	{
		int i = HandleAt(x, y);
		if (i < 0)
		{
			return false;
		}
		activeCorner = i;
		gridEditing = true;
		if (double.IsNaN(gridZ))
		{
			gridZ = gridBase;
		}
		MoveGridBox();
		Invalidate();
		return true;
	}

	/// <summary>Przesuwa chwycona krate: ruch o dy punktow w dol ekranu ja obniza.</summary>
	internal void DragGrid(double dy)
	{
		if (!gridEditing || dy == 0.0)
		{
			return;
		}
		Prepare();
		// Pionowy odcinek na ekranie jest skrocony o cos(pochylenia); z gory krata prawie stoi w miejscu.
		gridZ -= dy * scale / Math.Max(0.15, cosPitch);
		MoveGridBox();
		Invalidate();
	}

	/// <summary>Chowa okienko wysokosci; krata zostaje tam, gdzie jest.</summary>
	internal void EndGridEdit()
	{
		if (gridEditing)
		{
			gridEditing = false;
			activeCorner = -1;
			GridBox?.Invoke(obj: false);
			Invalidate();
		}
	}

	/// <summary>Wysokosc odniesienia: nad poziomem morza, gdy pomiar ma punkt o znanych wspolrzednych.</summary>
	private double HeightBase => (survey.refBase != null) ? survey.refBase.loc.alt : 0.0;

	internal string GridHeightLabel => ((survey.refBase != null) ? Note.L("Wysokość kraty", "Grid altitude") : Note.L("Wysokość kraty od startu", "Grid height from start")) + " [" + Config.unitCh + "]:";

	internal string GridHeightText()
	{
		double z = double.IsNaN(gridZ) ? gridBase : gridZ;
		return ((HeightBase + z) / Config.unit).ToString("0.##", CultureInfo.InvariantCulture);
	}

	/// <summary>Wysokosc wpisana recznie (kropka lub przecinek); false - to nie jest liczba.</summary>
	internal bool SetGridHeight(string text)
	{
		if (!double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || Math.Abs(value) > 100000.0)
		{
			return false;
		}
		gridZ = value * Config.unit - HeightBase;
		Invalidate();
		return true;
	}

	/// <summary>Okienko wysokosci obok chwyconego rogu.</summary>
	private void MoveGridBox()
	{
		if (!gridEditing)
		{
			return;
		}
		Prepare();
		Project(cornerWX[activeCorner], cornerWY[activeCorner], gridZ, out var sx, out var sy);
		gridBoxX = (int)sx + HandleSize * 2;
		gridBoxY = (int)sy + HandleSize * 2;
		GridBox?.Invoke(obj: true);
	}

	/// <summary>Widok poczatkowy z calym pomiarem na ekranie.</summary>
	internal void ResetView()
	{
		yaw = StartYaw;
		pitch = StartPitch;
		fitted = null;
		Invalidate();
	}

	/// <summary>Obrot; przeciagniecie przez caly ekran to pol obrotu.</summary>
	internal void Rotate(double dx, double dy)
	{
		double k = Math.PI / Math.Max(1, Math.Min(Width, Height));
		yaw = (yaw + dx * k) % (2.0 * Math.PI);
		pitch = Math.Max(-Math.PI / 2.0, Math.Min(Math.PI / 2.0, pitch + dy * k));
		MoveGridBox();
		Invalidate();
	}

	internal void Pan(double dx, double dy)
	{
		Prepare();
		MoveCenter(-dx * scale, dy * scale);
		MoveGridBox();
		Invalidate();
	}

	/// <summary>Przyblizenie (factor wiekszy od 1) lub oddalenie; punkt (sx, sy) zostaje w miejscu.</summary>
	internal void Zoom(double factor, double sx, double sy)
	{
		Prepare();
		double old = scale;
		scale = Math.Max(0.1, Math.Min(1000000.0, scale / factor));
		MoveCenter((sx - Width / 2.0) * (old - scale), (Height / 2.0 - sy) * (old - scale));
		MoveGridBox();
		Invalidate();
	}

	internal void ZoomStep(int inc)
	{
		Zoom((inc > 0) ? 1.25 : 0.8, Width / 2.0, Height / 2.0);
	}

	/// <summary>Punkty pokazywane w tym widoku.</summary>
	private Station[] GetVisible()
	{
		return survey.GetStations(inclTemplate: !splays || Config.paintAll);
	}

	/// <summary>
	/// Wybiera punkt najblizszy miejscu klikniecia, a klikniecie obok odwoluje wybor. Punkty, ktore
	/// na ekranie leza jeden na drugim (np. w studni widzianej z gory), wybiera sie kolejnymi kliknieciami.
	/// </summary>
	internal void Tap(double x, double y)
	{
		// Klikniecie w inny punkt albo w puste miejsce konczy ustawianie kraty.
		EndGridEdit();
		Prepare();
		Station result = null;
		double dist = Mapping.TapRadius;
		foreach (Station s in GetVisible())
		{
			Project(s, out var sx, out var sy);
			double d = Math.Abs(x - sx) + Math.Abs(y - sy);
			if (d < dist)
			{
				dist = d;
				result = s;
			}
			if (s == tapped && d <= dist)
			{
				dist += 1.0;
			}
		}
		tapped = result;
		Invalidate();
	}

	private void Prepare()
	{
		sinYaw = Math.Sin(yaw);
		cosYaw = Math.Cos(yaw);
		sinPitch = Math.Sin(pitch);
		cosPitch = Math.Cos(pitch);
	}

	/// <summary>Przesuwa srodek o u w prawo i v w gore ekranu [mm].</summary>
	private void MoveCenter(double u, double v)
	{
		cx += u * cosYaw + v * sinYaw * sinPitch;
		cy += -u * sinYaw + v * cosYaw * sinPitch;
		cz += v * cosPitch;
	}

	private void Project(double x, double y, double z, out double sx, out double sy)
	{
		x -= cx;
		y -= cy;
		z -= cz;
		double depth = x * sinYaw + y * cosYaw;
		sx = Width / 2.0 + (x * cosYaw - y * sinYaw) / scale;
		sy = Height / 2.0 - (depth * sinPitch + z * cosPitch) / scale;
	}

	private void Project(Station s, out double sx, out double sy)
	{
		Project(s.x, -(double)s.y, -(double)s.h, out sx, out sy);
	}

	private static bool Clip(double p, double q, ref double t0, ref double t1)
	{
		if (p == 0.0)
		{
			return q >= 0.0;
		}
		double t = q / p;
		if (p < 0.0)
		{
			t0 = Math.Max(t0, t);
		}
		else
		{
			t1 = Math.Min(t1, t);
		}
		return t0 <= t1;
	}

	/// <summary>Rysuje tylko widoczna czesc linii: przy duzym powiekszeniu konce sa bardzo daleko.</summary>
	private void DrawLine(Graphics g, Pen pen, double x1, double y1, double x2, double y2, bool wide = false)
	{
		const double margin = 10.0;
		double dx = x2 - x1;
		double dy = y2 - y1;
		double t0 = 0.0;
		double t1 = 1.0;
		if (Clip(-dx, x1 + margin, ref t0, ref t1) && Clip(dx, Width + margin - x1, ref t0, ref t1) && Clip(-dy, y1 + margin, ref t0, ref t1) && Clip(dy, Height + margin - y1, ref t0, ref t1))
		{
			Drawing.WideLine(g, pen, wide ? Config.LegWidth : pen.Width, (int)Math.Round(x1 + t0 * dx), (int)Math.Round(y1 + t0 * dy), (int)Math.Round(x1 + t1 * dx), (int)Math.Round(y1 + t1 * dy));
			lines++;
		}
	}

	private void DrawShot(Graphics g, Pen pen, Station s, bool wide = false)
	{
		if (s.start == null || s.invisible)
		{
			return;
		}
		if (s.idx == survey.selectedRow)
		{
			pen = MainForm.selected;
		}
		Project(s.start, out var x1, out var y1);
		Project(s, out var x2, out var y2);
		DrawLine(g, pen, x1, y1, x2, y2, wide);
	}

	/// <summary>Zakres aktualnego pliku, a gdy jest pusty albo all - wszystkich wczytanych plikow.</summary>
	private Box GetBounds(Station[] stations, bool all = false)
	{
		for (int pass = all ? 1 : 0; pass < 2; pass++)
		{
			Box box = default(Box);
			box.minX = (box.minY = (box.minZ = double.MaxValue));
			box.maxX = (box.maxY = (box.maxZ = double.MinValue));
			bool any = false;
			foreach (Station s in stations)
			{
				if ((s.readOnly && pass == 0) || s.invisible)
				{
					continue;
				}
				box.Add(s);
				if (s.start != null)
				{
					box.Add(s.start);
					any = true;
				}
				for (Station c = splays ? s.cross : null; c != null; c = c.next)
				{
					box.Add(c);
					any = true;
				}
			}
			if (any)
			{
				return box;
			}
		}
		Box empty = default(Box);
		return empty;
	}

	private void Fit(Box box)
	{
		double dx = box.maxX - box.minX;
		double dy = box.maxY - box.minY;
		double dz = box.maxZ - box.minZ;
		cx = (box.minX + box.maxX) / 2.0;
		cy = (box.minY + box.maxY) / 2.0;
		cz = (box.minZ + box.maxZ) / 2.0;
		double size = Math.Sqrt(dx * dx + dy * dy + dz * dz);
		scale = Math.Max(size, 1000.0) / (0.85 * Math.Max(1, Math.Min(Width, Height)));
		// Bez pomiarow dopasujemy ponownie, gdy sie pojawia.
		fitted = (size > 0.0) ? Config.actualFile : null;
	}

	/// <summary>
	/// Pozioma krata pod cala wczytana jaskinia: na wysokosci najnizszego punktu albo tam, gdzie ja
	/// przesunieto. Zwraca wielkosc oczka w jednostkach programu.
	/// </summary>
	private int DrawGrid(Graphics g, Box box)
	{
		gridBase = box.minZ;
		double z = double.IsNaN(gridZ) ? box.minZ : gridZ;
		Pen pen = gridEditing ? gridEditPen : gridPen;
		double raw = Math.Max(1.0, Math.Max(box.maxX - box.minX, box.maxY - box.minY) / Config.unit / 12.0);
		double power = Math.Pow(10.0, Math.Floor(Math.Log10(raw)));
		double digit = raw / power;
		int step = (int)Math.Round(((digit <= 1.0) ? 1 : ((digit <= 2.0) ? 2 : ((digit <= 5.0) ? 5 : 10))) * power);
		double size = step * Config.unit;
		int x0 = (int)Math.Floor(box.minX / size) - 1;
		int x1 = (int)Math.Ceiling(box.maxX / size) + 1;
		int y0 = (int)Math.Floor(box.minY / size) - 1;
		int y1 = (int)Math.Ceiling(box.maxY / size) + 1;
		for (int i = x0; i <= x1; i++)
		{
			Project(i * size, y0 * size, z, out var ax, out var ay);
			Project(i * size, y1 * size, z, out var bx, out var by);
			DrawLine(g, pen, ax, ay, bx, by);
		}
		for (int i = y0; i <= y1; i++)
		{
			Project(x0 * size, i * size, z, out var ax, out var ay);
			Project(x1 * size, i * size, z, out var bx, out var by);
			DrawLine(g, pen, ax, ay, bx, by);
		}
		cornerWX[0] = cornerWX[3] = x0 * size;
		cornerWX[1] = cornerWX[2] = x1 * size;
		cornerWY[0] = cornerWY[1] = y0 * size;
		cornerWY[2] = cornerWY[3] = y1 * size;
		for (int i = 0; i < 4; i++)
		{
			Project(cornerWX[i], cornerWY[i], z, out cornerX[i], out cornerY[i]);
		}
		cornersKnown = true;
		return step;
	}

	/// <summary>Uchwyty w rogach kraty, na wierzchu, zeby dalo sie je zawsze chwycic.</summary>
	private void DrawHandles(Graphics g)
	{
		int a = HandleSize;
		for (int i = 0; i < 4; i++)
		{
			int x = (int)Math.Round(cornerX[i]);
			int y = (int)Math.Round(cornerY[i]);
			if (x < -a || y < -a || x > Width + a || y > Height + a)
			{
				continue;
			}
			g.FillPolygon((i == activeCorner) ? handleActiveBrush : handleBrush, new Point[4]
			{
				new Point(x - a, y - a), new Point(x + a, y - a), new Point(x + a, y + a), new Point(x - a, y + a)
			});
		}
	}

	/// <summary>Wskaznik osi w lewym dolnym rogu.</summary>
	private void DrawAxes(Graphics g, int bottom)
	{
		float text = g.MeasureString("X", MainForm.textFont).Height;
		double len = text * 2.5;
		double x0 = len * 1.5;
		double y0 = bottom - len * 1.4;
		double[] u = new double[3] { cosYaw, -sinYaw, 0.0 };
		double[] v = new double[3] { sinYaw * sinPitch, cosYaw * sinPitch, cosPitch };
		double[] depth = new double[3] { sinYaw * cosPitch, cosYaw * cosPitch, -sinPitch };
		int[] order = new int[3] { 0, 1, 2 };
		// Najpierw osie skierowane od patrzacego.
		Array.Sort(order, (int a, int b) => depth[b].CompareTo(depth[a]));
		foreach (int i in order)
		{
			g.DrawLine(axisPens[i], (int)x0, (int)y0, (int)Math.Round(x0 + len * u[i]), (int)Math.Round(y0 - len * v[i]));
			SizeF size = g.MeasureString(axisNames[i], MainForm.textFont);
			g.DrawString(axisNames[i], MainForm.textFont, axisBrushes[i], (float)(x0 + len * 1.25 * u[i]) - size.Width / 2f, (float)(y0 - len * 1.25 * v[i]) - size.Height / 2f);
		}
	}

	private void PaintAll(Graphics g)
	{
		g.Clear(Color.White);
		survey.Update();
		lines = 0;
		Station[] stations = GetVisible();
		if (tapped != null && Array.IndexOf(stations, tapped) < 0)
		{
			// Punkt usunieto albo otwarto inny plik.
			tapped = null;
		}
		Box box = GetBounds(stations);
		if (fitted == null || fitted != Config.actualFile)
		{
			Fit(box);
		}
		if (gridFile != Config.actualFile)
		{
			// Inny plik: krata wraca pod najnizszy punkt.
			gridFile = Config.actualFile;
			gridZ = double.NaN;
			EndGridEdit();
		}
		Prepare();
		Pen other = splays ? MainForm.shotOr : MainForm.black;
		Drawing.SetupPen(MainForm.shotRd);
		Drawing.SetupPen(MainForm.selected);
		Drawing.SetupPen(other);
		int step = DrawGrid(g, GetBounds(stations, all: true));
		if (splays)
		{
			foreach (Station s in stations)
			{
				for (Station c = s.cross; c != null; c = c.next)
				{
					DrawShot(g, s.readOnly ? otherSplayPen : splayPen, c);
				}
			}
		}
		for (int pass = 0; pass < 2; pass++)
		{
			// Aktualny plik na wierzchu.
			foreach (Station s in stations)
			{
				if (s.readOnly == (pass == 0))
				{
					DrawShot(g, (pass == 0) ? other : MainForm.shotRd, s, wide: splays);
				}
			}
		}
		if (Mapping.IsBigScale(scale))
		{
			bool names = splays ? Config.showSketchId : Config.showMapId;
			foreach (Station s in stations)
			{
				Project(s, out var sx, out var sy);
				if (sx < 0.0 || sy < 0.0 || sx > Width || sy > Height)
				{
					continue;
				}
				Station.PaintCircle(g, s.readOnly ? other : MainForm.shotRd, (int)sx, (int)sy);
				if (names && s.dist > 0)
				{
					g.DrawString(s.num.ToString(), MainForm.labelFont, MainForm.blackBrush, (int)sx, (int)sy);
				}
			}
		}
		DrawHandles(g);
		int bottom = Height;
		if (tapped != null)
		{
			Project(tapped, out var tx, out var ty);
			if (tx >= 0.0 && ty >= 0.0 && tx <= Width && ty <= Height)
			{
				g.DrawEllipse(MainForm.selected, (int)tx - 6, (int)ty - 6, 12, 12);
			}
			// Opis punktu, taki sam jak na mapie, pod danymi widoku.
			string text = survey.StationInfo(tapped);
			SizeF textSize = g.MeasureString(text, MainForm.textFont);
			bottom -= (int)textSize.Height + 1;
			g.DrawString(text, MainForm.textFont, MainForm.grayBrush, (Width - textSize.Width) / 2f, bottom);
		}
		// Wielkosc oczka kraty, azymut patrzenia i pochylenie widoku.
		int azimuth = (int)Math.Round(yaw * 180.0 / Math.PI);
		azimuth = (azimuth % 360 + 360) % 360;
		string info = "# " + step + " " + Config.unitCh + "    " + azimuth + "° / " + (int)Math.Round(pitch * 180.0 / Math.PI) + "°";
		SizeF infoSize = g.MeasureString(info, MainForm.textFont);
		bottom -= (int)infoSize.Height + 1;
		g.DrawString(info, MainForm.textFont, MainForm.grayBrush, (Width - infoSize.Width) / 2f, bottom);
		DrawAxes(g, bottom);
	}

#if MOBILE
	internal void PaintDirect(Graphics g)
	{
		PaintAll(g);
	}
#else
	private int mX;

	private int mY;

	private MouseButtons button;

	/// <summary>Mysz przesunieto, wiec to nie jest klikniecie.</summary>
	private bool moved;

	/// <summary>Lewy przycisk wcisnieto na uchwycie kraty.</summary>
	private bool dragGrid;

	private readonly Panel heightPanel = new Panel();

	private readonly Label heightLabel = new Label();

	private readonly TextBox heightText = new TextBox();

	/// <summary>Tekst zmienia program, nie uzytkownik.</summary>
	private bool updatingText;

	internal View3D()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
		heightPanel.BorderStyle = BorderStyle.FixedSingle;
		heightPanel.BackColor = Color.FromArgb(255, 255, 225);
		heightPanel.Visible = false;
		heightLabel.AutoSize = true;
		heightLabel.Location = new Point(4, 4);
		heightText.Width = 90;
		Dialogs.DecimalPoint(heightText);
		heightText.TextChanged += delegate
		{
			if (!updatingText)
			{
				heightText.BackColor = SetGridHeight(heightText.Text) ? SystemColors.Window : Color.MistyRose;
			}
		};
		heightText.KeyDown += delegate(object sender, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Return || e.KeyCode == Keys.Escape)
			{
				e.SuppressKeyPress = true;
				EndGridEdit();
				Focus();
			}
		};
		heightPanel.Controls.Add(heightLabel);
		heightPanel.Controls.Add(heightText);
		Controls.Add(heightPanel);
		GridBox = ShowGridBox;
	}

	private void ShowGridBox(bool show)
	{
		if (!show)
		{
			heightPanel.Visible = false;
			return;
		}
		heightLabel.Text = GridHeightLabel;
		if (!heightText.Focused)
		{
			updatingText = true;
			heightText.Text = GridHeightText();
			heightText.BackColor = SystemColors.Window;
			updatingText = false;
		}
		heightText.Location = new Point(4, heightLabel.Bottom + 3);
		heightPanel.Size = new Size(Math.Max(heightLabel.Right, heightText.Right) + 6, heightText.Bottom + 6);
		heightPanel.Location = new Point(Math.Max(0, Math.Min(gridBoxX, Width - heightPanel.Width)), Math.Max(0, Math.Min(gridBoxY, Height - heightPanel.Height)));
		heightPanel.Visible = true;
		heightPanel.BringToFront();
	}

	protected override void OnPaint(PaintEventArgs a)
	{
		// Wygladzanie tysiecy linii spowalnialoby obracanie; decyduje liczba z poprzedniego razu.
		a.Graphics.SmoothingMode = (lines < 3000) ? SmoothingMode.AntiAlias : SmoothingMode.HighSpeed;
		PaintAll(a.Graphics);
	}

	protected override void OnMouseDown(MouseEventArgs a)
	{
		Focus();
		button = a.Button;
		moved = false;
		mX = a.X;
		mY = a.Y;
		dragGrid = a.Button == MouseButtons.Left && GrabGrid(a.X, a.Y);
	}

	protected override void OnMouseMove(MouseEventArgs a)
	{
		if (button == MouseButtons.None)
		{
			Cursor = (HandleAt(a.X, a.Y) >= 0) ? Cursors.SizeNS : Cursors.Default;
			return;
		}
		if (a.X == mX && a.Y == mY)
		{
			return;
		}
		if (dragGrid)
		{
			moved = true;
			DragGrid(a.Y - mY);
			mX = a.X;
			mY = a.Y;
			return;
		}
		if (!moved && Math.Abs(a.X - mX) + Math.Abs(a.Y - mY) < 4)
		{
			// Drobne drgniecie reki przy klikaniu.
			return;
		}
		moved = true;
		if (button == MouseButtons.Left)
		{
			Rotate(a.X - mX, a.Y - mY);
		}
		else if (button == MouseButtons.Right)
		{
			Pan(a.X - mX, a.Y - mY);
		}
		mX = a.X;
		mY = a.Y;
	}

	protected override void OnMouseUp(MouseEventArgs a)
	{
		if (dragGrid)
		{
			// Okienko wysokosci zostaje, az do klikniecia gdzie indziej.
			dragGrid = false;
			button = MouseButtons.None;
			return;
		}
		if (button == MouseButtons.Left && a.Button == MouseButtons.Left && !moved)
		{
			Tap(a.X, a.Y);
		}
		else if (button == MouseButtons.Right && a.Button == MouseButtons.Right && !moved)
		{
			Station s = StationAt(a.X, a.Y);
			if (s != null)
			{
				StationMenu?.Invoke(s, a.X, a.Y);
			}
		}
		button = MouseButtons.None;
	}

	protected override void OnMouseDoubleClick(MouseEventArgs a)
	{
		if (a.Button == MouseButtons.Left && !dragGrid)
		{
			// To zdarzenie jest przed OnMouseUp: drugie klikniecie nie wybiera juz punktu.
			moved = true;
			ResetView();
		}
	}

	protected override void OnMouseWheel(MouseEventArgs a)
	{
		Zoom(Math.Pow(1.2, a.Delta / 120.0), a.X, a.Y);
	}
#endif
}
