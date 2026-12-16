using System;
using System.Drawing;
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

	internal void Setup(bool splays)
	{
		this.splays = splays;
		Invalidate();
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
		Invalidate();
	}

	internal void Pan(double dx, double dy)
	{
		Prepare();
		MoveCenter(-dx * scale, dy * scale);
		Invalidate();
	}

	/// <summary>Przyblizenie (factor wiekszy od 1) lub oddalenie; punkt (sx, sy) zostaje w miejscu.</summary>
	internal void Zoom(double factor, double sx, double sy)
	{
		Prepare();
		double old = scale;
		scale = Math.Max(0.1, Math.Min(1000000.0, scale / factor));
		MoveCenter((sx - Width / 2.0) * (old - scale), (Height / 2.0 - sy) * (old - scale));
		Invalidate();
	}

	internal void ZoomStep(int inc)
	{
		Zoom((inc > 0) ? 1.25 : 0.8, Width / 2.0, Height / 2.0);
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

	/// <summary>Zakres aktualnego pliku, a gdy jest pusty - wszystkich plikow z folderu.</summary>
	private Box GetBounds(Station[] stations)
	{
		for (int pass = 0; pass < 2; pass++)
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

	/// <summary>Pozioma krata na wysokosci najnizszego punktu. Zwraca wielkosc oczka w jednostkach programu.</summary>
	private int DrawGrid(Graphics g, Box box)
	{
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
			Project(i * size, y0 * size, box.minZ, out var ax, out var ay);
			Project(i * size, y1 * size, box.minZ, out var bx, out var by);
			DrawLine(g, gridPen, ax, ay, bx, by);
		}
		for (int i = y0; i <= y1; i++)
		{
			Project(x0 * size, i * size, box.minZ, out var ax, out var ay);
			Project(x1 * size, i * size, box.minZ, out var bx, out var by);
			DrawLine(g, gridPen, ax, ay, bx, by);
		}
		return step;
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
		Station[] stations = survey.GetStations(inclTemplate: !splays || Config.paintAll);
		Box box = GetBounds(stations);
		if (fitted == null || fitted != Config.actualFile)
		{
			Fit(box);
		}
		Prepare();
		Pen other = splays ? MainForm.shotOr : MainForm.black;
		Drawing.SetupPen(MainForm.shotRd);
		Drawing.SetupPen(MainForm.selected);
		Drawing.SetupPen(other);
		int step = DrawGrid(g, box);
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
		// Wielkosc oczka kraty, azymut patrzenia i pochylenie widoku.
		int azimuth = (int)Math.Round(yaw * 180.0 / Math.PI);
		azimuth = (azimuth % 360 + 360) % 360;
		string info = "# " + step + " " + Config.unitCh + "    " + azimuth + "° / " + (int)Math.Round(pitch * 180.0 / Math.PI) + "°";
		SizeF infoSize = g.MeasureString(info, MainForm.textFont);
		int bottom = Height - (int)infoSize.Height - 1;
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

	internal View3D()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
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
		mX = a.X;
		mY = a.Y;
	}

	protected override void OnMouseMove(MouseEventArgs a)
	{
		if (button == MouseButtons.None || (a.X == mX && a.Y == mY))
		{
			return;
		}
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
		button = MouseButtons.None;
	}

	protected override void OnMouseDoubleClick(MouseEventArgs a)
	{
		if (a.Button == MouseButtons.Left)
		{
			ResetView();
		}
	}

	protected override void OnMouseWheel(MouseEventArgs a)
	{
		Zoom(Math.Pow(1.2, a.Delta / 120.0), a.X, a.Y);
	}
#endif
}
