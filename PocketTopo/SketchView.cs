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

	/// <summary>"Pin" tool: tap a line, text or marker, then the leg it should move with.</summary>
	internal bool pinTool;

	/// <summary>"Text" tool: a tap places a text label or changes an existing one.</summary>
	internal bool textTool;

	/// <summary>"Edit" tool: selecting a line, bending a part of it, colour, joining.</summary>
	internal bool editTool;

	/// <summary>Colour of new text labels (the last selected pencil).</summary>
	internal Pen textPen = MainForm.black;

	/// <summary>Asks for text: (initial text, what to do with the input). On Android the window does not wait.</summary>
	internal static Action<string, Action<string>> AskText;

	/// <summary>
	/// Asks whether to delete a marker (eraser): (marker, what to do on "yes"). The sketch undo does not
	/// cover markers, so the eraser asks first. On Android the window does not wait.
	/// </summary>
	internal static Action<Note, Action> AskDeleteNote;

	/// <summary>The next drag moves the whole line, not a part of it.</summary>
	internal bool moveWhole;

	/// <summary>Line waiting for the second one it is to be joined with.</summary>
	private Polygon joinFrom;

	private bool editing;

	private bool editMoved;

	private Point[] editOrig;

	private Point[] editBase;

	private double editArc;

	private double editRadius;

	/// <summary>Without highlight and padlock (saving the image to a file).
	internal bool plain;

	/// <summary>Leg chosen by the user; valid until changed.</summary>
	private Station locked;

	/// <summary>Leg of the last line, chosen automatically.</summary>
	private Station current;

	/// <summary>Line picked with the "Pin" tool.</summary>
	private Polygon chosen;

	private bool flash;

	/// <summary>The survey was touched with the pencil: only the movement shows whether it is drawing or leg selection.</summary>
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

	/// <summary>Marker selected with the "Edit" tool.</summary>
	private Note chosenNote;

	/// <summary>The pin was grabbed; noteMoved - it has already been moved.</summary>
	private bool noteDrag;

	private bool noteMoved;

	/// <summary>Pin tip relative to the pointer and its place during dragging.</summary>
	private int noteDX;

	private int noteDY;

	private int dragX;

	private int dragY;

	/// <summary>Place of the last right click (menu).</summary>
	internal int menuX;

	internal int menuY;

	/// <summary>The selected marker, if it still exists.</summary>
	internal Note ChosenNote => (chosenNote != null && survey.notes.list.Contains(chosenNote)) ? chosenNote : null;

	internal bool Side => side;

	internal Mapping Map => map;

	/// <summary>Double click: the whole survey in the middle of the screen (not with the pencil, eraser or text tool).</summary>
	internal bool FitAll()
	{
		if (pen != null || erase || textTool || pinTool || XSection.actual != null || actualLine != null)
		{
			return false;
		}
		if (survey.Bounds(side, !side && Config.paintAll, out var r))
		{
			map.Fit(r);
		}
		return true;
	}

	/// <summary>Grabs the pin under the pointer; false - there is no pin.</summary>
	private bool GrabNote(int x, int y)
	{
		if (joinFrom != null)
		{
			return false;
		}
		Note note = survey.notes.NoteAt(map, side, x, y);
		if (note == null || !survey.notes.Position(note, side, out var wx, out var wy))
		{
			return false;
		}
		map.World2Screen(wx, wy, out var tx, out var ty);
		chosenNote = note;
		chosen = null;
		moveWhole = false;
		noteDrag = true;
		noteMoved = false;
		downX = x;
		downY = y;
		noteDX = tx - x;
		noteDY = ty - y;
		Invalidate();
		return true;
	}

	/// <summary>A dropped pin attaches itself to the nearest leg.</summary>
	private void DropNote()
	{
		Note note = ChosenNote;
		if (note == null)
		{
			return;
		}
		Note moved = survey.notes.PlaceAt(note, map, side, dragX, dragY);
		if (moved != null)
		{
			survey.notes.Replace(note, moved);
			chosenNote = moved;
		}
	}

	private void CancelNote()
	{
		noteDrag = false;
		noteMoved = false;
	}

	private static Brush gray = new SolidBrush(Color.Gray);

	private static StringFormat format = new StringFormat();

#if !MOBILE
	private Bitmap buffer;

	private Graphics bufferG;
#endif

	internal void Setup(Drawing list, Mapping map, bool side)
	{
		EndLine();
		CancelEdit();
		CancelNote();
		chosenNote = null;
		waiting = false;
		chosen = null;
		joinFrom = null;
		moveWhole = false;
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
		CancelEdit();
		CancelNote();
		chosenNote = null;
		tapped = null;
		chosen = null;
		joinFrom = null;
		moveWhole = false;
		waiting = false;
		Invalidate();
	}

	/// <summary>Short stronger highlight after choosing a leg.</summary>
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

	/// <summary>Leg number in the current frame, or -1.</summary>
	private int Leg(Station s)
	{
		return (list.frame != null) ? list.frame.Find(s) : (-1);
	}

	/// <summary>
	/// Leg under the pointer (current file only). The pencil has a smaller range,
	/// so that a dot can be placed right next to the survey.
	/// </summary>
	private Station LegAt(int x, int y)
	{
		double reach = (pen != null) ? ((double)map.Delta * 0.75) : map.PickReach;
		list.Sync();
		map.Screen2AltWorld(x, y, out var wx, out var wy);
		int num = list.frame.Nearest(wx, wy, out var dist);
		return (num >= 0 && dist <= reach) ? list.frame.legs[num].station : null;
	}

	/// <summary>Locked leg (new lines are pinned to it), or null.</summary>
	internal Station Locked => (Leg(locked) >= 0) ? locked : null;

	/// <summary>
	/// "Lock / unlock leg" menu item for the place (x, y): false when there is nothing to show.
	/// target = leg to lock, or null (unlock).
	/// </summary>
	internal bool LockChoice(int x, int y, out Station target, out string text)
	{
		Station leg = null;
		list.Sync();
		if (list.frame != null)
		{
			map.Screen2AltWorld(x, y, out var wx, out var wy);
			int num = list.frame.Nearest(wx, wy, out var dist);
			if (num >= 0 && dist <= map.PickReach)
			{
				leg = list.frame.legs[num].station;
			}
		}
		Station now = Locked;
		if (now != null && (leg == null || leg == now))
		{
			target = null;
			text = Note.L("Odblokuj odcinek ", "Unlock leg ") + now.from + " - " + now.to;
			return true;
		}
		target = leg;
		text = (leg == null) ? "" : (Note.L("Przypinaj nowe kreski do odcinka ", "Pin new lines to leg ") + leg.from + " - " + leg.to);
		return leg != null;
	}

	/// <summary>Locks the leg used for drawing (null = automatic choice, the nearest leg).</summary>
	internal void Lock(Station leg)
	{
		locked = leg;
		if (leg != null)
		{
			current = leg;
			Flash();
		}
		Invalidate();
	}

	private void StartLine(int x, int y)
	{
		list.Sync();
		lineLeg = Leg(locked);
		lineManual = lineLeg >= 0;
		if (!lineManual)
		{
			map.Screen2AltWorld(x, y, out var wx, out var wy);
			lineLeg = list.frame.Preferred(wx, wy, map.PickReach);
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

	/// <summary>"Pin" tool: first the line, text or marker, then the leg.</summary>
	private void PinAt(int x, int y)
	{
		Note note = ChosenNote;
		if (note != null)
		{
			// The marker goes to the tapped leg; its pin stays in place on this view.
			Note other = survey.notes.NoteAt(map, side, x, y);
			Station leg = (other == null) ? LegAt(x, y) : null;
			// The leg is a shot row: the marker needs its stations (with coordinates).
			Station a = (leg == null) ? null : survey.SearchById(leg.from);
			Station b = (leg == null) ? null : survey.SearchById(leg.to);
			if (a != null && b != null)
			{
				Note pinned = survey.notes.PinTo(note, side, a, b);
				if (pinned != null)
				{
					survey.notes.Replace(note, pinned);
				}
				chosenNote = null;
				current = leg;
				Flash();
				return;
			}
		}
		chosenNote = survey.notes.NoteAt(map, side, x, y);
		if (chosenNote != null)
		{
			chosen = null;
			Invalidate();
			return;
		}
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

	/// <summary>Line or text label selected with the "Edit" or "Pin" tool.</summary>
	internal Polygon Chosen => (chosen != null && list != null && list.Visible().Contains(chosen)) ? chosen : null;

	internal bool Joining => joinFrom != null;

	private Polygon PolygonAt(int x, int y)
	{
		map.Screen2AltWorld(x, y, out var wx, out var wy);
		return list.Search(wx, wy) as Polygon;
	}

	/// <summary>"Text" tool: a new label or a change of an existing one (empty text deletes it).</summary>
	private void TextAt(int x, int y)
	{
		if (AskText == null)
		{
			return;
		}
		Drawing drawing = list;
		TextLabel label = PolygonAt(x, y) as TextLabel;
		if (label != null)
		{
			chosen = label;
			Invalidate();
			AskText(label.Text, delegate(string s)
			{
				SetText(drawing, label, s);
			});
			return;
		}
		map.Prepare();
		map.Screen2AltWorld(x, y, out var wx, out var wy);
		Pen pen = textPen;
		AskText("", delegate(string s)
		{
			if (s.Trim() != "" && drawing == list)
			{
				TextLabel.AddAt(drawing, wx, wy, pen, s.Trim());
			}
		});
	}

	private void SetText(Drawing drawing, TextLabel label, string s)
	{
		s = s.Trim();
		if (s == label.Text || !drawing.Visible().Contains(label))
		{
			return;
		}
		if (s == "")
		{
			Delete.AddNew(drawing, label);
			chosen = null;
			return;
		}
		Change.State state = label.GetState();
		state.text = s;
		Change.AddNew(drawing, label, state);
	}

	/// <summary>Changes the text of the selected label.</summary>
	internal void EditChosenText()
	{
		if (Chosen is TextLabel label && AskText != null)
		{
			Drawing drawing = list;
			AskText(label.Text, delegate(string s)
			{
				SetText(drawing, label, s);
			});
		}
	}

	internal void SetChosenColor(Pen pen)
	{
		Polygon line = Chosen;
		if (line != null && line.pen != pen)
		{
			Change.State state = line.GetState();
			state.pen = pen;
			Change.AddNew(list, line, state);
		}
	}

	/// <summary>Simplifies the selected line (loops and wiggles); false - there was nothing to simplify.</summary>
	internal bool SimplifyChosen()
	{
		Polygon line = Chosen;
		if (line == null || line is TextLabel)
		{
			return false;
		}
		list.Sync();
		Point[] old = line.Points;
		Point[] result = Strokes.Simplify(old, map.PickReach / 4.0);
		if (result.Length == old.Length || result.Length < 2)
		{
			return false;
		}
		Change.AddNew(list, line, Change.Shape(list, line, result));
		Invalidate();
		return true;
	}

	internal void DeleteChosen()
	{
		Polygon line = Chosen;
		if (line != null)
		{
			Delete.AddNew(list, line);
			chosen = null;
		}
	}

	/// <summary>After this command, tapping another line joins it with the selected one.</summary>
	internal void StartJoin()
	{
		Polygon line = Chosen;
		joinFrom = (line != null && !(line is TextLabel)) ? line : null;
		Invalidate();
	}

	private void Join(Polygon a, Polygon b)
	{
		list.Sync();
		Change.State first = Change.Shape(list, a, Strokes.Join(a.Points, b.Points));
		Change.State second = b.GetState();
		second.gone = true;
		Change.AddNew(list, new System.Collections.Generic.List<Polygon> { a, b }, new System.Collections.Generic.List<Change.State> { first, second });
		chosen = a;
	}

	/// <summary>Tap with the "Edit" tool: selects a line, or the second line to join.</summary>
	private void EditTap(int x, int y)
	{
		chosenNote = null;
		Polygon hit = PolygonAt(x, y);
		if (joinFrom != null)
		{
			Polygon from = joinFrom;
			joinFrom = null;
			if (hit != null && hit != from && !(hit is TextLabel) && list.Visible().Contains(from))
			{
				Join(from, hit);
			}
		}
		else
		{
			chosen = hit;
			moveWhole = false;
		}
		Invalidate();
	}

	/// <summary>Whether the drag starts on the selected line (then it bends the line instead of panning the view).</summary>
	private bool BeginEdit(int x, int y)
	{
		Polygon line = Chosen;
		if (line == null || joinFrom != null)
		{
			return false;
		}
		map.Screen2AltWorld(x, y, out var wx, out var wy);
		if (!moveWhole && line.Distance(wx, wy) > map.PickReach)
		{
			return false;
		}
		editing = true;
		editMoved = false;
		downX = x;
		downY = y;
		return true;
	}

	private void EditMove(int x, int y)
	{
		Polygon line = Chosen;
		if (line == null)
		{
			CancelEdit();
			return;
		}
		if (!editMoved)
		{
			if (Math.Abs(x - downX) + Math.Abs(y - downY) < 3)
			{
				return;
			}
			editMoved = true;
			list.Sync();
			list.busy = true;
			map.Screen2AltWorld(downX, downY, out var wx, out var wy);
			editOrig = line.Points;
			editArc = Strokes.ArcAt(editOrig, wx, wy);
			// A part about 2.5 hit ranges long in each direction is bent.
			editRadius = moveWhole ? double.PositiveInfinity : (map.PickReach * 2.5);
			editBase = moveWhole ? editOrig : Strokes.Densify(editOrig, editArc, editRadius, editRadius / 8.0);
		}
		int s = map.ScaleFactor();
		line.Preview(Strokes.Bend(editBase, editArc, editRadius, (x - downX) * s, (y - downY) * s));
	}

	private void EndEdit()
	{
		Polygon line = Chosen;
		editing = false;
		if (!editMoved)
		{
			EditTap(downX, downY);
			return;
		}
		list.busy = false;
		if (line != null)
		{
			Point[] result = line.Points;
			line.Preview(editOrig);
			Change.AddNew(list, line, Change.Shape(list, line, result));
		}
		moveWhole = false;
		editOrig = (editBase = null);
	}

	/// <summary>Edit cancelled (second finger, view change): the line returns to its previous shape.</summary>
	private void CancelEdit()
	{
		if (editing && editMoved && editOrig != null && chosen != null)
		{
			chosen.Preview(editOrig);
		}
		if (editing && editMoved && list != null)
		{
			list.busy = false;
		}
		editing = false;
		editMoved = false;
		editOrig = (editBase = null);
	}

	/// <summary>Leg to show: of the picked line, the locked one, or the last used.</summary>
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
				if (!s.invisible && survey.SplayVisible(s))
				{
					PaintHalo(g, s, 4);
				}
			}
		}
		PaintHalo(g, leg, 9);
	}

	/// <summary>Padlock at the middle of the leg chosen by the user.</summary>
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
			// The line was undone or deleted meanwhile.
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
		survey.SetupSplays(tapped);
		if (shown != null)
		{
			PaintHalos(g, shown);
		}
		string s = ((tapped == null) ? map.ScaleText() : survey.StationInfo(tapped));
		if (tapped == null && Locked != null)
		{
			s = s + "    " + Note.L("Kreski przypinane do ", "New lines pinned to ") + locked.from + " - " + locked.to;
		}
		else if (tapped == null && shown != null)
		{
			s = s + "    " + shown.from + " - " + shown.to;
		}
		if (joinFrom != null)
		{
			s = Note.L("Wskaż drugą kreskę do połączenia", "Tap the second line to join");
		}
		else if (ChosenNote != null && !plain)
		{
			s = Note.L("Znacznik ", "Marker ") + ChosenNote.Where + ": " + ChosenNote.Describe() + "  -  " + Note.L("przeciągnij, aby przesunąć", "drag to move");
		}
		else if (moveWhole && chosen != null)
		{
			s = Note.L("Przeciągnij, aby przesunąć całą kreskę", "Drag to move the whole line");
		}
		footer = s;
		if (!rotated)
		{
			int num4 = Height - (int)g.MeasureString(s, MainForm.textFont).Height - 1;
			g.DrawString(s, MainForm.textFont, MainForm.grayBrush, Width >> 1, num4, format);
		}
		int num5 = ((!side) ? survey.PaintOutline(map, g, clip, Config.paintAll, Config.showSketchId, MainForm.shotRd, MainForm.shotXs, MainForm.shotOr, MainForm.shotOr) : survey.PaintSideview(map, g, clip, Config.showSketchId, MainForm.shotRd, MainForm.shotXs));
		survey.GetRef(out var x, out var y, out var h, out var d);
		if (side)
		{
			x = d;
			y = h;
		}
		num5 += list.Paint(g, clip, x, y);
		survey.notes.Paint(g, map, side, plain ? null : ChosenNote, noteMoved ? dragX : int.MinValue, dragY);
		if (!plain)
		{
			if (chosen != null)
			{
				chosen.PaintMarked(g, MainForm.selected);
			}
			if (joinFrom != null && joinFrom != chosen)
			{
				joinFrom.PaintMarked(g, MainForm.selected);
			}
			PaintLock(g);
		}
		return num5;
	}

	/// <summary>The view is rotated (Android): the bottom line is then drawn by the view itself, without rotation.</summary>
	internal bool rotated;

	/// <summary>Content of the bottom line (scale, station description).</summary>
	internal string footer = "";

#if MOBILE
	/// <summary>Call after the given number of milliseconds.</summary>
	internal static Action<Action, int> Delay;

	internal bool LineStarted => actualLine != null || waiting || editing;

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

	internal void CenterRef()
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

	/// <summary>Second finger on the screen: the started line is a mistake or is ending.</summary>
	internal void BreakLine(bool remove)
	{
		bool drawn = actualLine != null;
		CancelEdit();
		CancelNote();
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

#if !MOBILE
	/// <summary>Panning the view with the right button (in every tool).</summary>
	private int rX = int.MinValue;

	private int rY;

	private bool rightMoved;

	/// <summary>After panning with the right button the menu is not shown.</summary>
	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 0x007B && rightMoved && m.LParam.ToInt64() != -1)
		{
			return;
		}
		base.WndProc(ref m);
	}
#endif

	protected override void OnMouseDown(MouseEventArgs a)
	{
#if !MOBILE
		if (a.Button == MouseButtons.Right)
		{
			// Right button: dragging pans the view, a click opens the menu.
			menuX = a.X;
			menuY = a.Y;
			rX = a.X;
			rY = a.Y;
			rightMoved = false;
			if (editTool && joinFrom == null)
			{
				// The menu concerns the pin or line under the pointer.
				chosenNote = survey.notes.NoteAt(map, side, a.X, a.Y);
				chosen = (chosenNote == null) ? PolygonAt(a.X, a.Y) : null;
				Invalidate();
			}
			return;
		}
#else
		menuX = a.X;
		menuY = a.Y;
#endif
		if (erase)
		{
			// A marker under the eraser goes first (it is drawn on top of the lines).
			Note note = survey.notes.NoteAt(map, side, a.X, a.Y);
			if (note != null)
			{
				Notes notes = survey.notes;
				chosenNote = note;
				Invalidate();
				Action delete = delegate
				{
					notes.Replace(note, null);
					chosenNote = null;
					Invalidate();
				};
				if (AskDeleteNote != null)
				{
					AskDeleteNote(note, delegate
					{
						delete();
					});
				}
				else
				{
					delete();
				}
				return;
			}
			map.Screen2AltWorld(a.X, a.Y, out var wx, out var wy);
			Element element = list.Search(wx, wy);
			if (element != null)
			{
				Delete.AddNew(list, element);
			}
		}
		else if (pen != null)
		{
			StartLine(a.X, a.Y);
		}
		else if (XSection.actual != null)
		{
			XSection.Add(list, a.X, a.Y);
			form.ReenableMove();
		}
		else if (editTool && GrabNote(a.X, a.Y))
		{
		}
		else if (editTool && BeginEdit(a.X, a.Y))
		{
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
#if !MOBILE
		if (rX != int.MinValue)
		{
			if (!rightMoved && Math.Abs(a.X - rX) + Math.Abs(a.Y - rY) < 4)
			{
				return;
			}
			rightMoved = true;
			map.MoveOrigin(rX - a.X, rY - a.Y);
			rX = a.X;
			rY = a.Y;
			return;
		}
#endif
		if (noteDrag)
		{
			if (!noteMoved && Math.Abs(a.X - downX) + Math.Abs(a.Y - downY) < 3)
			{
				return;
			}
			noteMoved = true;
			dragX = a.X + noteDX;
			dragY = a.Y + noteDY;
			Invalidate();
			return;
		}
		if (editing)
		{
			EditMove(a.X, a.Y);
			return;
		}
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
#if !MOBILE
		if (a.Button == MouseButtons.Right)
		{
			rX = int.MinValue;
			return;
		}
#endif
		if (noteDrag)
		{
			if (noteMoved)
			{
				DropNote();
			}
			CancelNote();
			Invalidate();
			mX = int.MinValue;
			return;
		}
		if (editing)
		{
			EndEdit();
		}
		else if (waiting)
		{
			waiting = false;
		}
		else if ((textTool || editTool) && mX != int.MinValue && !moved)
		{
#if !MOBILE
			if (a.Button == MouseButtons.Left)
#endif
			{
				if (textTool)
				{
					TextAt(a.X, a.Y);
				}
				else
				{
					EditTap(a.X, a.Y);
				}
			}
		}
		else if (pinTool && mX != int.MinValue && !moved)
		{
#if !MOBILE
			// The right button opens the menu.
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
			Invalidate();
		}
		EndLine();
		mX = int.MinValue;
	}

	protected override void OnPaintBackground(PaintEventArgs a)
	{
	}

#if !MOBILE
	protected override void OnMouseDoubleClick(MouseEventArgs a)
	{
		if (a.Button == MouseButtons.Left)
		{
			FitAll();
		}
	}
#endif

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
