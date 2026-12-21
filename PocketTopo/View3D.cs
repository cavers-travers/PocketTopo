using System;
using System.Drawing;
using System.Globalization;
#if !MOBILE
using System.Drawing.Drawing2D;
#endif
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Spatial preview of the survey (parallel projection), for viewing only. The view rotates around the point
/// in its middle. Common for the PC and Android; axes: X - east, Y - north, Z - up.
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

	/// <summary>True: survey with splays, false: survey only.</summary>
	private bool splays;

	/// <summary>Viewing direction (azimuth) and tilt in radians; a tilt of 90 degrees is the plan.</summary>
	private double yaw = StartYaw;

	private double pitch = StartPitch;

	/// <summary>Point in the middle of the screen [mm].</summary>
	private double cx;

	private double cy;

	private double cz;

	/// <summary>Millimetres in the field per screen point.</summary>
	private double scale = 100.0;

	/// <summary>File the view was fitted to; null - needs fitting.</summary>
	private string fitted;

	private double sinYaw;

	private double cosYaw;

	private double sinPitch;

	private double cosPitch;

	private int lines;

	/// <summary>Tapped station whose description is at the bottom; null - none.</summary>
	private Station tapped;

	/// <summary>Grid height (Z axis) [mm]; NaN - below the lowest point of the cave.</summary>
	private double gridZ = double.NaN;

	/// <summary>File for which the grid height was set.</summary>
	private string gridFile;

	/// <summary>Lowest point of the cave at the last drawing [mm].</summary>
	private double gridBase;

	/// <summary>Grid corners in the field [mm] and on the screen, from the last drawing.</summary>
	private readonly double[] cornerWX = new double[4];

	private readonly double[] cornerWY = new double[4];

	private readonly double[] cornerX = new double[4];

	private readonly double[] cornerY = new double[4];

	private bool cornersKnown;

	/// <summary>Corner by which the grid is moved; -1 - none.</summary>
	private int activeCorner = -1;

	/// <summary>The grid height box is shown.</summary>
	internal bool gridEditing;

	/// <summary>Position of the height box (top left corner) in view points.</summary>
	internal int gridBoxX;

	internal int gridBoxY;

	/// <summary>Station menu (right button, long press): the station and the place on the screen.</summary>
	internal Action<Station, int, int> StationMenu;

	/// <summary>Station nearest to (x, y) within the hit range; null - none. The selected station gets a description at the bottom.</summary>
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

	/// <summary>Shows or refreshes (true) or hides (false) the grid height box; provided by the PC or Android.</summary>
	internal Action<bool> GridBox;

	internal void Setup(bool splays)
	{
		this.splays = splays;
		tapped = null;
		EndGridEdit();
		Invalidate();
	}

	/// <summary>Half the side of the handle at a grid corner.</summary>
	private static int HandleSize => Math.Max(5, Mapping.TapRadius / 2);

	/// <summary>Grid handle at (x, y); -1 - none.</summary>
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

	/// <summary>Grabs the grid by the handle at (x, y) and shows the height box; false - no handle there.</summary>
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

	/// <summary>Moves the grabbed grid: a movement of dy points down the screen lowers it.</summary>
	internal void DragGrid(double dy)
	{
		if (!gridEditing || dy == 0.0)
		{
			return;
		}
		Prepare();
		// A vertical leg on the screen is shortened by cos(tilt); from above the grid almost stands still.
		gridZ -= dy * scale / Math.Max(0.15, cosPitch);
		MoveGridBox();
		Invalidate();
	}

	/// <summary>Hides the height box; the grid stays where it is.</summary>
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

	/// <summary>Reference height: above sea level when the survey has a station with known coordinates.</summary>
	private double HeightBase => (survey.refBase != null) ? survey.refBase.loc.alt : 0.0;

	internal string GridHeightLabel => ((survey.refBase != null) ? Note.L("Wysokość kraty", "Grid altitude") : Note.L("Wysokość kraty od startu", "Grid height from start")) + " [" + Config.unitCh + "]:";

	internal string GridHeightText()
	{
		double z = double.IsNaN(gridZ) ? gridBase : gridZ;
		return ((HeightBase + z) / Config.unit).ToString("0.##", CultureInfo.InvariantCulture);
	}

	/// <summary>Height entered by hand (point or comma); false - it is not a number.</summary>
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

	/// <summary>Height box next to the grabbed corner.</summary>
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

	/// <summary>Initial view with the whole survey on the screen.</summary>
	internal void ResetView()
	{
		yaw = StartYaw;
		pitch = StartPitch;
		fitted = null;
		Invalidate();
	}

	/// <summary>Rotation; dragging across the whole screen is half a turn.</summary>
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

	/// <summary>Zoom in (factor greater than 1) or out; the point (sx, sy) stays in place.</summary>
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

	/// <summary>Stations shown in this view.</summary>
	private Station[] GetVisible()
	{
		return survey.GetStations(inclTemplate: !splays || Config.paintAll);
	}

	/// <summary>
	/// Selects the station nearest to the click, and a click beside it cancels the selection. Stations that
	/// lie on top of each other on the screen (e.g. in a shaft seen from above) are selected by successive clicks.
	/// </summary>
	internal void Tap(double x, double y)
	{
		// Clicking another station or an empty place ends the grid adjustment.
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

	/// <summary>Moves the centre by u to the right and v up the screen [mm].</summary>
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

	/// <summary>Draws only the visible part of a line: at high zoom the ends are very far away.</summary>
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

	/// <summary>Extent of the current file, or of all loaded files when it is empty or all is set.</summary>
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
		// Without shots we fit again when they appear.
		fitted = (size > 0.0) ? Config.actualFile : null;
	}

	/// <summary>
	/// Horizontal grid under the whole loaded cave: at the height of the lowest point, or where it
	/// was moved. Returns the mesh size in program units.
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

	/// <summary>Handles at the grid corners, on top, so they can always be grabbed.</summary>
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

	/// <summary>Axis indicator in the bottom left corner.</summary>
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
		// Axes pointing away from the viewer first.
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
			// The station was removed or another file was opened.
			tapped = null;
		}
		Box box = GetBounds(stations);
		if (fitted == null || fitted != Config.actualFile)
		{
			Fit(box);
		}
		if (gridFile != Config.actualFile)
		{
			// Another file: the grid returns below the lowest point.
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
			// Current file on top.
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
			// Station description, the same as on the map, under the view data.
			string text = survey.StationInfo(tapped);
			SizeF textSize = g.MeasureString(text, MainForm.textFont);
			bottom -= (int)textSize.Height + 1;
			g.DrawString(text, MainForm.textFont, MainForm.grayBrush, (Width - textSize.Width) / 2f, bottom);
		}
		// Grid mesh size, viewing azimuth and view tilt.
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

	/// <summary>The mouse moved, so this is not a click.</summary>
	private bool moved;

	/// <summary>The left button was pressed on a grid handle.</summary>
	private bool dragGrid;

	private readonly Panel heightPanel = new Panel();

	private readonly Label heightLabel = new Label();

	private readonly TextBox heightText = new TextBox();

	/// <summary>The text is changed by the program, not by the user.</summary>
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
		// Smoothing thousands of lines would slow down rotation; the count from the previous time decides.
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
			// A small hand jitter while clicking.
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
			// The height box stays until a click elsewhere.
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
			// This event comes before OnMouseUp: the second click no longer selects a station.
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
