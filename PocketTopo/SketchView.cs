using System;
using System.Drawing;
using System.Windows.Forms;

namespace PocketTopo;

internal class SketchView : Control
{
	private const int UNDEF = int.MinValue;

	internal Survey survey;

	internal MainForm form;

	internal Pen pen;

	internal bool erase;

	internal bool offset;

	internal bool cornerMove;

	/// <summary>Narzedzie "Przypnij": dotkniecie kreski, potem odcinka, z ktorym ma sie poruszac.</summary>
	internal bool pinTool;

	/// <summary>Bez podswietlenia i klodki (zapis obrazu do pliku).</summary>
	internal bool plain;

	/// <summary>Odcinek wybrany przez uzytkownika; obowiazuje do zmiany.</summary>
	private Station locked;

	/// <summary>Odcinek ostatniej kreski, wybrany automatycznie.</summary>
	private Station current;

	/// <summary>Kreska wskazana narzedziem "Przypnij".</summary>
	private Polygon chosen;

	private bool flash;

	/// <summary>Dotknieto ciagu olowkiem: dopiero ruch pokaze, czy to rysowanie, czy wybor odcinka.</summary>
	private bool waiting;

	private int downX;

	private int downY;

	private int lineLeg;

	private bool lineManual;

	private static readonly Pen halo = new Pen(Color.FromArgb(176, 224, 255));

	private static readonly Pen haloFlash = new Pen(Color.FromArgb(64, 160, 255));

	private static readonly Pen lockPen = new Pen(Color.FromArgb(0, 90, 200));

	private Drawing list;

	private bool side;

	private Mapping map;

	private Polygon actualLine;

	private int mX = int.MinValue;

	private int mY;

	private bool moved;

	private bool first;

	internal Station tapped;

	private static Brush gray = new SolidBrush(Color.Gray);

	private static StringFormat format = new StringFormat();

#if !MOBILE
	private Bitmap buffer;

	private Graphics bufferG;
#endif

	internal void Setup(Drawing list, Mapping map, bool side)
	{
		EndLine();
		waiting = false;
		chosen = null;
		this.list = list;
		this.map = map;
		this.side = side;
		actualLine = null;
		format.Alignment = StringAlignment.Center;
		tapped = null;
		first = true;
	}

	internal void ResetFocus()
	{
		tapped = null;
		chosen = null;
		waiting = false;
		Invalidate();
	}

	/// <summary>Krotkie mocniejsze podswietlenie po wyborze odcinka.</summary>
	private void Flash()
	{
		flash = true;
		Invalidate();
#if MOBILE
		if (Delay == null)
		{
			flash = false;
		}
		else
		{
			Delay(EndFlash, 350);
		}
#else
		if (timer == null)
		{
			timer = new Timer();
			timer.Interval = 350;
			timer.Tick += delegate
			{
				EndFlash();
			};
		}
		timer.Stop();
		timer.Start();
#endif
	}

	private void EndFlash()
	{
#if !MOBILE
		timer.Stop();
#endif
		flash = false;
		Invalidate();
	}

	/// <summary>Numer odcinka w obecnym ukladzie albo -1.</summary>
	private int Leg(Station s)
	{
		return (list.frame != null) ? list.frame.Find(s) : (-1);
	}

	/// <summary>Odcinek pod wskaznikiem (tylko z aktualnego pliku).</summary>
	private Station LegAt(int x, int y)
	{
		list.Sync();
		map.Screen2AltWorld(x, y, out var wx, out var wy);
		int num = list.frame.Nearest(wx, wy, out var dist);
		return (num >= 0 && dist <= (double)map.Delta * 0.75) ? list.frame.legs[num].station : null;
	}

	/// <summary>Wybor odcinka do rysowania; ponowne dotkniecie wraca do wyboru automatycznego.</summary>
	private void Select(Station leg)
	{
		if (leg != null)
		{
			locked = (Leg(locked) >= 0 && leg == locked) ? null : leg;
			current = leg;
			Flash();
		}
	}

	private void StartLine(int x, int y)
	{
		list.Sync();
		lineLeg = Leg(locked);
		lineManual = lineLeg >= 0;
		if (!lineManual)
		{
			map.Screen2AltWorld(x, y, out var wx, out var wy);
			lineLeg = list.frame.Nearest(wx, wy, out _);
		}
		Station leg = (lineLeg >= 0) ? list.frame.legs[lineLeg].station : null;
		if (leg != current)
		{
			current = leg;
			if (leg != null)
			{
				Flash();
			}
		}
		list.busy = true;
		actualLine = Polygon.AddNew(list, x, y, pen);
	}

	private void EndLine()
	{
		if (actualLine != null)
		{
			list.busy = false;
			actualLine.PinTo(list.frame, lineLeg, lineManual);
			actualLine = null;
		}
	}

	/// <summary>Narzedzie "Przypnij": najpierw kreska, potem odcinek.</summary>
	private void PinAt(int x, int y)
	{
		if (chosen != null)
		{
			Station leg = LegAt(x, y);
			if (leg != null)
			{
				Repin.AddNew(list, chosen, Leg(leg));
				chosen = null;
				current = leg;
				Flash();
				return;
			}
		}
		map.Screen2AltWorld(x, y, out var wx, out var wy);
		chosen = list.Search(wx, wy) as Polygon;
		Invalidate();
	}

	/// <summary>Odcinek do pokazania: wskazanej kreski, zablokowany albo ostatnio uzyty.</summary>
	private Station ShownLeg()
	{
		if (chosen != null)
		{
			return (chosen.leg >= 0) ? list.frame.legs[chosen.leg].station : null;
		}
		if (flash && Leg(current) >= 0)
		{
			return current;
		}
		return (Leg(locked) >= 0) ? locked : ((Leg(current) >= 0) ? current : null);
	}

	private void PaintHalo(Graphics g, Station s, int width)
	{
		int sx;
		int sy;
		int sx2;
		int sy2;
		if (side)
		{
			map.World2Screen(s.d, s.h, out sx, out sy);
			map.World2Screen(s.start.d, s.start.h, out sx2, out sy2);
		}
		else
		{
			map.World2Screen(s.x, s.y, out sx, out sy);
			map.World2Screen(s.start.x, s.start.y, out sx2, out sy2);
		}
		Drawing.WideLine(g, flash ? haloFlash : halo, width * Config.LineWidth, sx, sy, sx2, sy2);
	}

	private void PaintHalos(Graphics g, Station leg)
	{
		foreach (Station end in new Station[2] { survey.SearchById(leg.from), survey.SearchById(leg.to) })
		{
			for (Station s = end?.cross; s != null; s = s.next)
			{
				if (!s.invisible)
				{
					PaintHalo(g, s, 4);
				}
			}
		}
		PaintHalo(g, leg, 9);
	}

	/// <summary>Klodka przy srodku odcinka wybranego przez uzytkownika.</summary>
	private void PaintLock(Graphics g)
	{
		int num = Leg(locked);
		if (num < 0)
		{
			return;
		}
		SketchFrame.Leg leg = list.frame.legs[num];
		map.AltWorld2Screen((int)(((long)leg.x1 + leg.x2) / 2), (int)(((long)leg.y1 + leg.y2) / 2), out var x, out var y);
		int u = Math.Max(2, (int)g.MeasureString("0", MainForm.labelFont).Height / 6);
		x += 3 * u;
		y -= 3 * u;
		lockPen.Width = Math.Max(1, u / 2);
		g.DrawLines(lockPen, new Point[5] { new Point(x, y), new Point(x + 4 * u, y), new Point(x + 4 * u, y + 3 * u), new Point(x, y + 3 * u), new Point(x, y) });
		g.DrawLines(lockPen, new Point[4] { new Point(x + u, y), new Point(x + u, y - 2 * u), new Point(x + 3 * u, y - 2 * u), new Point(x + 3 * u, y) });
	}

	private int PaintAll(Graphics g, Rectangle clip)
	{
		list.Sync();
		map.Prepare();
		if (chosen != null && !list.Visible().Contains(chosen))
		{
			// Kreske w miedzyczasie cofnieto albo skasowano.
			chosen = null;
		}
		Station shown = plain ? null : ShownLeg();
		g.Clear(Color.White);
		if (Config.rasterVisible && map.BigScale)
		{
			int num = (int)Config.unit;
			if ((double)num <= 304.79999999999995)
			{
				num *= 5;
			}
			if (map.LargeScale)
			{
				num /= 5;
			}
			Rectangle w = default;
			map.Screen2World(clip, ref w);
			int i = w.X / num * num;
			int j = w.Y / num * num;
			int num2 = w.Right / num * num;
			int num3 = w.Bottom / num * num;
			int sx;
			int sy;
			for (; i <= num2; i += num)
			{
				map.World2Screen(i, j, out sx, out sy);
				g.DrawLine(MainForm.lgray, sx, clip.Top, sx, clip.Bottom);
			}
			for (; j <= num3; j += num)
			{
				map.World2Screen(i, j, out sx, out sy);
				g.DrawLine(MainForm.lgray, clip.Left, sy, clip.Right, sy);
			}
		}
		if (shown != null)
		{
			PaintHalos(g, shown);
		}
		string s = ((tapped == null) ? map.ScaleText() : survey.StationInfo(tapped));
		if (tapped == null && shown != null)
		{
			s = s + "    " + shown.from + " - " + shown.to;
		}
		int num4 = Height - (int)g.MeasureString(s, MainForm.textFont).Height - 1;
		g.DrawString(s, MainForm.textFont, MainForm.grayBrush, Width >> 1, num4, format);
		int num5 = ((!side) ? survey.PaintOutline(map, g, clip, Config.paintAll, Config.showSketchId, MainForm.shotRd, MainForm.shotXs, MainForm.shotOr, MainForm.shotOr) : survey.PaintSideview(map, g, clip, Config.showSketchId, MainForm.shotRd, MainForm.shotXs));
		survey.GetRef(out var x, out var y, out var h, out var d);
		if (side)
		{
			x = d;
			y = h;
		}
		num5 += list.Paint(g, clip, x, y);
		if (!plain)
		{
			if (chosen != null)
			{
				chosen.PaintMarked(g, MainForm.selected);
			}
			PaintLock(g);
		}
		return num5;
	}

#if MOBILE
	/// <summary>Wywolanie za podana liczbe milisekund.</summary>
	internal static Action<Action, int> Delay;

	internal bool LineStarted => actualLine != null || waiting;

	internal int PaintDirect(Graphics g)
	{
		int num = PaintAll(g, new Rectangle(0, 0, Width, Height));
		if (first && num == 0)
		{
			CenterRef();
		}
		first = false;
		return num;
	}

	private void CenterRef()
	{
		survey.GetRef(out var num2, out var num3, out var h, out var d);
		if (side)
		{
			num2 = d;
			num3 = h;
		}
		map.SetOrigin(num2, num3);
		Invalidate();
	}

	/// <summary>Drugi palec na ekranie: zaczeta linia jest pomylka albo sie konczy.</summary>
	internal void BreakLine(bool remove)
	{
		bool drawn = actualLine != null;
		EndLine();
		if (drawn && remove)
		{
			list.Undo(this);
		}
		waiting = false;
		mX = int.MinValue;
	}
#else
	private Timer timer;

	internal void Dump(string name)
	{
		Bitmap bitmap = new Bitmap(Width, Height);
		Graphics g = Graphics.FromImage(bitmap);
		plain = true;
		PaintAll(g, new Rectangle(0, 0, Width, Height));
		plain = false;
		MapView.WritePict(bitmap, name);
	}

	protected override void OnPaint(PaintEventArgs a)
	{
		if (a.ClipRectangle.Width < Width || a.ClipRectangle.Height < Height)
		{
			PaintAll(a.Graphics, a.ClipRectangle);
			return;
		}
		if (buffer == null || buffer.Width != Width || buffer.Height != Height)
		{
			if (buffer != null)
			{
				buffer.Dispose();
			}
			if (bufferG != null)
			{
				bufferG.Dispose();
			}
			buffer = new Bitmap(Width, Height);
			bufferG = Graphics.FromImage(buffer);
		}
		bufferG.Clip = new Region(a.ClipRectangle);
		int num = PaintAll(bufferG, a.ClipRectangle);
		a.Graphics.DrawImage(buffer, 0, 0);
		if (first && num == 0)
		{
			survey.GetRef(out var num2, out var num3, out var h, out var d);
			if (side)
			{
				num2 = d;
				num3 = h;
			}
			map.SetOrigin(num2, num3);
			Invalidate();
		}
		first = false;
	}
#endif

	protected override void OnMouseDown(MouseEventArgs a)
	{
		if (erase)
		{
			map.Screen2AltWorld(a.X, a.Y, out var wx, out var wy);
			Element element = list.Search(wx, wy);
			if (element != null)
			{
				Delete.AddNew(list, element);
			}
		}
		else if (pen != null)
		{
			if (LegAt(a.X, a.Y) != null)
			{
				waiting = true;
				downX = a.X;
				downY = a.Y;
			}
			else
			{
				StartLine(a.X, a.Y);
			}
		}
		else if (XSection.actual != null)
		{
			XSection.Add(list, a.X, a.Y);
			form.ReenableMove();
		}
		else
		{
			mX = a.X;
			mY = a.Y;
			moved = false;
		}
	}

	protected override void OnMouseMove(MouseEventArgs a)
	{
		if (waiting)
		{
			if (Math.Abs(a.X - downX) + Math.Abs(a.Y - downY) < 3)
			{
				return;
			}
			waiting = false;
			StartLine(downX, downY);
		}
		if (mX == a.X && mY == a.Y)
		{
			return;
		}
		if (actualLine != null)
		{
			actualLine.AddPoint(a.X, a.Y);
		}
		else if (!erase && mX != int.MinValue)
		{
			if (offset)
			{
				list.Offset(a.X - mX, a.Y - mY);
			}
			else
			{
				map.MoveOrigin(mX - a.X, mY - a.Y);
			}
			mX = a.X;
			mY = a.Y;
			moved = true;
		}
	}

	protected override void OnMouseUp(MouseEventArgs a)
	{
		if (waiting)
		{
			waiting = false;
			Select(LegAt(downX, downY));
		}
		else if (pinTool && mX != int.MinValue && !moved)
		{
#if !MOBILE
			// Prawy przycisk otwiera menu.
			if (a.Button == MouseButtons.Left)
#endif
			{
				PinAt(a.X, a.Y);
			}
		}
		else if (!erase && pen == null && mX != int.MinValue && !moved)
		{
			map.Screen2World(a.X, a.Y, out var wx, out var wy);
			if (side)
			{
				tapped = survey.NearestSide(wx, wy, map.Delta, tapped, null);
			}
			else
			{
				tapped = survey.Nearest(wx, wy, map.Delta, Config.paintAll, tapped, null);
			}
#if !MOBILE
			if (a.Button == MouseButtons.Left)
#endif
			{
				if (tapped == null)
				{
					Select(LegAt(a.X, a.Y));
				}
			}
			Invalidate();
		}
		EndLine();
		mX = int.MinValue;
	}

	protected override void OnPaintBackground(PaintEventArgs a)
	{
	}

	internal void MoveMouseDown(object sender, MouseEventArgs a)
	{
		mX = a.X;
		mY = a.Y;
	}

	internal void MoveMouseMove(object sender, MouseEventArgs a)
	{
		if (mX != int.MinValue && (mX != a.X || mY != a.Y))
		{
			map.MoveOrigin(mX - a.X, mY - a.Y);
			mX = a.X;
			mY = a.Y;
			moved = true;
		}
	}

	internal void MoveMouseUp(object sender, MouseEventArgs a)
	{
		mX = int.MinValue;
	}
}
