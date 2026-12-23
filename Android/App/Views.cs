using System;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using Control = System.Windows.Forms.Control;

namespace PocketTopo;

/// <summary>
/// Map or sketch view. One finger draws or pans, two fingers pan
/// and change the scale, a long press opens the station menu. In the settings: stylus-only drawing
/// (the finger then pans) and switching off finger zoom (+ and - buttons instead).
/// The sketch can be rotated with two fingers after switching on the compass icon in the corner.
/// </summary>
internal class DrawView : View
{
	/// <summary>A movement smaller than 0.6 mm is still a tap.</summary>
	private const int Slop = 6;

	/// <summary>Size of the corner buttons [0.1 mm].</summary>
	private const int Button = 90;

	private readonly Control control;

	private readonly Action<AndroidGraphics> paint;

	private readonly AndroidGraphics graphics = new AndroidGraphics();

	private readonly Handler handler = new Handler(Looper.MainLooper);

	private readonly Paint overlay = new Paint(PaintFlags.AntiAlias);

	private readonly float k;

	private int downX;

	private int downY;

	private long startTime;

	private bool pending;

	private bool started;

	private bool gesture;

	/// <summary>Finger in stylus-only drawing: pans the view.</summary>
	private bool panning;

	/// <summary>Tap on a corner button.</summary>
	private bool button;

	/// <summary>The finger that is drawing or panning now.</summary>
	private int activeId = -1;

	private float startDist;

	private double startScale;

	private double startAngle;

	private float lastSX;

	private float lastSY;

	private Action longPress;

	internal Func<Mapping> CurrentMap;

	/// <summary>Whether one finger is drawing now (then a long press does not open the menu).</summary>
	internal Func<bool> Editing = () => false;

	/// <summary>Whether a drawing tool is selected (for "stylus only").</summary>
	internal Func<bool> PenTool = () => false;

	/// <summary>Which rotation: -1 view without rotation, 0 plan, 1 side view.</summary>
	internal Func<int> RotationSlot = () => -1;

	private readonly bool[] rotating = new bool[2];

	private readonly float[] angles = new float[2];

	/// <summary>Enlargement of the drawing area when rotated (so there are no empty corners) and the map it applies to.</summary>
	private int offX;

	private int offY;

	private Mapping offMap;

	internal Action<int, int> LongPressed;

	/// <summary>Time and place of the previous tap (a double tap centres the view).</summary>
	private long lastTapTime;

	private float lastTapX;

	private float lastTapY;

	/// <summary>Double tap: the whole survey in the middle. True - handled (it was not an ordinary tap).</summary>
	private bool DoubleTap(MotionEvent e)
	{
		bool near = Math.Abs(e.GetX() - lastTapX) + Math.Abs(e.GetY() - lastTapY) < 60f * k;
		bool quick = e.EventTime - lastTapTime < 350;
		lastTapTime = e.EventTime;
		lastTapX = e.GetX();
		lastTapY = e.GetY();
		if (!near || !quick)
		{
			return false;
		}
		lastTapTime = 0L;
		bool done = false;
		if (control is SketchView sketch)
		{
			done = sketch.FitAll();
		}
		else if (control is MapView map)
		{
			map.FitAll();
			done = true;
		}
		if (done)
		{
			Apply();
			Invalidate();
		}
		return done;
	}

	internal DrawView(Context context, Control control, Action<AndroidGraphics> paint)
		: base(context)
	{
		this.control = control;
		this.paint = paint;
		// The canvas has 10 points per millimetre regardless of the screen.
		k = (float)context.Resources.DisplayMetrics.DensityDpi / 254f;
		control.Invalidated += delegate
		{
			Invalidate();
		};
	}

	private int ViewW => Math.Max(1, (int)(Width / k));

	private int ViewH => Math.Max(1, (int)(Height / k));

	private float Angle
	{
		get
		{
			int slot = RotationSlot();
			return (slot >= 0 && rotating[slot]) ? angles[slot] : 0f;
		}
	}

	/// <summary>Control size and map offset matching the rotation of the current view.</summary>
	private void Apply()
	{
		Mapping map = CurrentMap();
		int slot = RotationSlot();
		bool on = slot >= 0 && rotating[slot];
		int w = ViewW;
		int h = ViewH;
		int d = (int)Math.Ceiling(Math.Sqrt((double)w * w + (double)h * h));
		int ox = on ? ((d - w) / 2) : 0;
		int oy = on ? ((d - h) / 2) : 0;
		if (offMap != map || ox != offX || oy != offY)
		{
			if (offMap != null && (offX != 0 || offY != 0))
			{
				offMap.MoveOrigin(offX, offY);
			}
			offX = ox;
			offY = oy;
			offMap = map;
			if (ox != 0 || oy != 0)
			{
				map.MoveOrigin(-ox, -oy);
			}
		}
		control.Width = w + 2 * ox;
		control.Height = h + 2 * oy;
		if (control is SketchView sketch)
		{
			sketch.rotated = on;
		}
	}

	protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
	{
		base.OnSizeChanged(w, h, oldw, oldh);
		control.Width = Math.Max(1, (int)(w / k));
		control.Height = Math.Max(1, (int)(h / k));
		if (offMap != null)
		{
			offMap.MoveOrigin(offX, offY);
		}
		offMap = null;
		offX = (offY = 0);
	}

	protected override void OnDraw(Canvas canvas)
	{
		Apply();
		float angle = Angle;
		canvas.Save();
		canvas.Scale(k, k);
		canvas.Save();
		if (angle != 0f)
		{
			canvas.Rotate(angle, ViewW / 2f, ViewH / 2f);
			canvas.Translate(-offX, -offY);
		}
		graphics.canvas = canvas;
		graphics.textAngle = angle;
		paint(graphics);
		canvas.Restore();
		graphics.textAngle = 0f;
		if (control is SketchView sketch && sketch.rotated && !sketch.plain)
		{
			System.Drawing.StringFormat format = new System.Drawing.StringFormat();
			format.Alignment = System.Drawing.StringAlignment.Center;
			float height = graphics.MeasureString(sketch.footer, MainForm.textFont).Height;
			graphics.DrawString(sketch.footer, MainForm.textFont, MainForm.grayBrush, ViewW / 2f, ViewH - height - 1f, format);
		}
		PaintButtons(canvas);
		canvas.Restore();
	}

	private System.Drawing.Rectangle CompassBox => new System.Drawing.Rectangle(ViewW - Button - 20, 20, Button, Button);

	private System.Drawing.Rectangle PlusBox => new System.Drawing.Rectangle(ViewW - Button - 20, ViewH - 2 * Button - 120, Button, Button);

	private System.Drawing.Rectangle MinusBox => new System.Drawing.Rectangle(ViewW - Button - 20, ViewH - Button - 100, Button, Button);

	private bool PlainPicture => control is SketchView sketch && sketch.plain;

	private bool exporting;

	private void PaintButtons(Canvas canvas)
	{
		if (PlainPicture || exporting)
		{
			return;
		}
		overlay.StrokeWidth = 6f;
		if (!Config.pinchZoom)
		{
			foreach (System.Drawing.Rectangle r in new System.Drawing.Rectangle[2] { PlusBox, MinusBox })
			{
				overlay.SetStyle(Paint.Style.Fill);
				overlay.Color = new Color(236, 239, 241, 220);
				canvas.DrawRoundRect(r.Left, r.Top, r.Right, r.Bottom, 12f, 12f, overlay);
				overlay.SetStyle(Paint.Style.Stroke);
				overlay.Color = new Color(38, 50, 56);
				canvas.DrawLine(r.Left + 22, r.Top + r.Height / 2f, r.Right - 22, r.Top + r.Height / 2f, overlay);
				if (r == PlusBox)
				{
					canvas.DrawLine(r.Left + r.Width / 2f, r.Top + 22, r.Left + r.Width / 2f, r.Bottom - 22, overlay);
				}
			}
		}
		int slot = RotationSlot();
		if (slot < 0)
		{
			return;
		}
		// Compass: the arrow shows north; grey - rotation off.
		System.Drawing.Rectangle c = CompassBox;
		float cx = c.Left + c.Width / 2f;
		float cy = c.Top + c.Height / 2f;
		overlay.SetStyle(Paint.Style.Fill);
		overlay.Color = new Color(236, 239, 241, 220);
		canvas.DrawCircle(cx, cy, c.Width / 2f, overlay);
		canvas.Save();
		canvas.Rotate(Angle, cx, cy);
		overlay.Color = rotating[slot] ? new Color(198, 40, 40) : new Color(144, 164, 174);
		Path arrow = new Path();
		arrow.MoveTo(cx, cy - c.Height * 0.4f);
		arrow.LineTo(cx + c.Width * 0.15f, cy);
		arrow.LineTo(cx - c.Width * 0.15f, cy);
		arrow.Close();
		canvas.DrawPath(arrow, overlay);
		overlay.Color = new Color(144, 164, 174);
		arrow.Reset();
		arrow.MoveTo(cx, cy + c.Height * 0.4f);
		arrow.LineTo(cx + c.Width * 0.15f, cy);
		arrow.LineTo(cx - c.Width * 0.15f, cy);
		arrow.Close();
		canvas.DrawPath(arrow, overlay);
		canvas.Restore();
	}

	/// <summary>Corner buttons; true = the tap was handled.</summary>
	private bool ButtonAt(int x, int y)
	{
		Mapping map = CurrentMap();
		if (!Config.pinchZoom && (PlusBox.Contains(x, y) || MinusBox.Contains(x, y)))
		{
			Apply();
			map.SetScale(map.ScaleFactor() * (PlusBox.Contains(x, y) ? (2.0 / 3.0) : 1.5), control.Width / 2, control.Height / 2);
			return true;
		}
		int slot = RotationSlot();
		if (slot >= 0 && CompassBox.Contains(x, y))
		{
			rotating[slot] = !rotating[slot];
			// Switching off returns to north up.
			angles[slot] = 0f;
			Apply();
			Invalidate();
			Toast.MakeText(Context, rotating[slot] ? L.T("Obracanie dwoma palcami włączone", "Two-finger rotation on") : L.T("Obracanie wyłączone, północ u góry", "Rotation off, north up"), ToastLength.Short).Show();
			return true;
		}
		return false;
	}

	internal Bitmap ToBitmap()
	{
		Bitmap bitmap = Bitmap.CreateBitmap(Width, Height, Bitmap.Config.Argb8888);
		exporting = true;
		OnDraw(new Canvas(bitmap));
		exporting = false;
		return bitmap;
	}

	private int Log(float v)
	{
		return (int)Math.Round(v / k);
	}

	/// <summary>Screen point [pixels] in the control coordinates (taking rotation into account).</summary>
	private void ToControl(float sx, float sy, out double x, out double y)
	{
		double px = sx / k;
		double py = sy / k;
		double a = (0f - Angle) * Math.PI / 180.0;
		double cx = ViewW / 2.0;
		double cy = ViewH / 2.0;
		double dx = px - cx;
		double dy = py - cy;
		x = cx + dx * Math.Cos(a) - dy * Math.Sin(a) + offX;
		y = cy + dx * Math.Sin(a) + dy * Math.Cos(a) + offY;
	}

	private void ToControl(MotionEvent e, int index, out int x, out int y)
	{
		ToControl(e.GetX(index), e.GetY(index), out var dx, out var dy);
		x = (int)Math.Round(dx);
		y = (int)Math.Round(dy);
	}

	private void Historical(MotionEvent e, int index, int h, out int x, out int y)
	{
		ToControl(e.GetHistoricalX(index, h), e.GetHistoricalY(index, h), out var dx, out var dy);
		x = (int)Math.Round(dx);
		y = (int)Math.Round(dy);
	}

	private void CancelLongPress2()
	{
		if (longPress != null)
		{
			handler.RemoveCallbacks(longPress);
			longPress = null;
		}
	}

	private void Begin()
	{
		if (pending)
		{
			pending = false;
			started = true;
			control.Down(downX, downY);
		}
	}

	private static bool IsStylus(MotionEvent e, int index)
	{
		MotionEventToolType type = e.GetToolType(index);
		return type == MotionEventToolType.Stylus || type == MotionEventToolType.Eraser;
	}

	/// <summary>Whether this pointer is to be treated as a finger that only pans the view.</summary>
	private bool FingerOnly(MotionEvent e, int index)
	{
		return Config.stylusOnly && PenTool() && !IsStylus(e, index);
	}

	private void StopDrawing(MotionEvent e)
	{
		CancelLongPress2();
		if (started)
		{
			if (control is SketchView sketch && sketch.LineStarted)
			{
				sketch.BreakLine(e.EventTime - startTime < 300);
			}
			started = false;
		}
		pending = false;
	}

	private void StartGesture(MotionEvent e)
	{
		StopDrawing(e);
		panning = false;
		gesture = true;
		Apply();
		startScale = CurrentMap().ScaleFactor();
		startDist = Math.Max(1f, Spread(e));
		startAngle = Twist(e);
		lastSX = (e.GetX(0) + e.GetX(1)) / 2f;
		lastSY = (e.GetY(0) + e.GetY(1)) / 2f;
	}

	private static float Spread(MotionEvent e)
	{
		float num = e.GetX(0) - e.GetX(1);
		float num2 = e.GetY(0) - e.GetY(1);
		return (float)Math.Sqrt(num * num + num2 * num2);
	}

	private static double Twist(MotionEvent e)
	{
		return Math.Atan2(e.GetY(1) - e.GetY(0), e.GetX(1) - e.GetX(0)) * 180.0 / Math.PI;
	}

	/// <summary>Start of drawing (or touch) with pointer number index.</summary>
	private void StartPointer(MotionEvent e, int index)
	{
		activeId = e.GetPointerId(index);
		ToControl(e, index, out downX, out downY);
		startTime = e.EventTime;
		pending = true;
		started = false;
		gesture = false;
		panning = FingerOnly(e, index);
		lastSX = e.GetX(index);
		lastSY = e.GetY(index);
		if (!Editing() || panning)
		{
			longPress = delegate
			{
				longPress = null;
				if (pending)
				{
					pending = false;
					PerformHapticFeedback(FeedbackConstants.LongPress);
					LongPressed?.Invoke(downX, downY);
				}
			};
			handler.PostDelayed(longPress, ViewConfiguration.LongPressTimeout + 100);
		}
	}

	public override bool OnTouchEvent(MotionEvent e)
	{
		Apply();
		switch (e.ActionMasked)
		{
		case MotionEventActions.Down:
		{
			Parent.RequestDisallowInterceptTouchEvent(true);
			int bx = Log(e.GetX());
			int by = Log(e.GetY());
			button = ButtonAt(bx, by);
			if (button)
			{
				pending = (started = (gesture = (panning = false)));
				break;
			}
			StartPointer(e, 0);
			break;
		}
		case MotionEventActions.PointerDown:
		{
			if (button)
			{
				break;
			}
			int index = e.ActionIndex;
			if (Config.stylusOnly && PenTool() && IsStylus(e, index))
			{
				// Stylus after placing the palm: the palm stops panning, the stylus starts drawing.
				StopDrawing(e);
				gesture = false;
				StartPointer(e, index);
			}
			else if (activeId >= 0 && e.FindPointerIndex(activeId) >= 0 && IsStylus(e, e.FindPointerIndex(activeId)) && Config.stylusOnly && PenTool())
			{
				// The stylus is already drawing: fingers do nothing.
			}
			else if (e.PointerCount == 2)
			{
				StartGesture(e);
			}
			break;
		}
		case MotionEventActions.Move:
		{
			if (button)
			{
				break;
			}
			if (gesture)
			{
				if (e.PointerCount >= 2)
				{
					MoveGesture(e);
				}
				break;
			}
			int index = e.FindPointerIndex(activeId);
			if (index < 0)
			{
				break;
			}
			ToControl(e, index, out var x, out var y);
			if (pending && Math.Abs(x - downX) + Math.Abs(y - downY) >= Slop)
			{
				CancelLongPress2();
				if (panning)
				{
					pending = false;
				}
				else
				{
					Begin();
				}
			}
			if (panning && !pending)
			{
				Pan(e.GetX(index), e.GetY(index));
			}
			else if (started)
			{
				for (int i = 0; i < e.HistorySize; i++)
				{
					Historical(e, index, i, out var hx, out var hy);
					control.Move(hx, hy);
				}
				control.Move(x, y);
			}
			break;
		}
		case MotionEventActions.PointerUp:
			if (!gesture && e.GetPointerId(e.ActionIndex) == activeId)
			{
				// Stylus lifted with the palm on the screen: end of the line.
				Finish();
				activeId = -1;
			}
			break;
		case MotionEventActions.Up:
			if (!button)
			{
				// A short tap without movement may be the second of a double tap.
				bool tap = pending && !gesture && e.EventTime - startTime < 300;
				if (tap && DoubleTap(e))
				{
					CancelLongPress2();
					pending = false;
				}
				else
				{
					if (!tap)
					{
						lastTapTime = 0L;
					}
					Finish();
				}
			}
			button = false;
			started = false;
			gesture = false;
			panning = false;
			activeId = -1;
			break;
		case MotionEventActions.Cancel:
			CancelLongPress2();
			if (started)
			{
				control.Up(downX, downY);
			}
			pending = false;
			started = false;
			gesture = false;
			panning = false;
			button = false;
			activeId = -1;
			break;
		}
		return true;
	}

	private void Finish()
	{
		CancelLongPress2();
		if (!gesture && !panning)
		{
			Begin();
			if (started)
			{
				control.Up(downX, downY);
			}
		}
		pending = false;
		started = false;
	}

	/// <summary>Panning the view with a finger (the control draws nothing itself).</summary>
	private void Pan(float sx, float sy)
	{
		ToControl(lastSX, lastSY, out var x0, out var y0);
		ToControl(sx, sy, out var x1, out var y1);
		CurrentMap().MoveOrigin((int)Math.Round(x0 - x1), (int)Math.Round(y0 - y1));
		lastSX = sx;
		lastSY = sy;
	}

	private void MoveGesture(MotionEvent e)
	{
		float sx = (e.GetX(0) + e.GetX(1)) / 2f;
		float sy = (e.GetY(0) + e.GetY(1)) / 2f;
		Mapping map = CurrentMap();
		ToControl(lastSX, lastSY, out var x0, out var y0);
		int slot = RotationSlot();
		if (slot >= 0 && rotating[slot])
		{
			double twist = Twist(e);
			angles[slot] = (float)((angles[slot] + twist - startAngle + 540.0) % 360.0 - 180.0);
			startAngle = twist;
		}
		ToControl(sx, sy, out var x1, out var y1);
		map.MoveOrigin((int)Math.Round(x0 - x1), (int)Math.Round(y0 - y1));
		if (Config.pinchZoom)
		{
			map.SetScale(startScale * startDist / Math.Max(1f, Spread(e)), (int)Math.Round(x1), (int)Math.Round(y1));
		}
		lastSX = sx;
		lastSY = sy;
		Invalidate();
	}
}

/// <summary>Sketch tool button: panning, colour or eraser.</summary>
internal class ToolButton : View
{
	internal enum Kind
	{
		Move,
		Pen,
		Erase,
		Pin,
		Text,
		Edit
	}

	private readonly Kind kind;

	private readonly Paint paint = new Paint(PaintFlags.AntiAlias);

	internal System.Drawing.Pen Pen { get; }

	internal Kind Tool => kind;

	internal ToolButton(Context context, Kind kind, System.Drawing.Pen pen)
		: base(context)
	{
		this.kind = kind;
		Pen = pen;
	}

	protected override void OnDraw(Canvas canvas)
	{
		float cx = Width / 2f;
		float cy = Height / 2f;
		float r = Math.Min(Width, Height) * 0.28f;
		if (Selected)
		{
			paint.SetStyle(Paint.Style.Fill);
			paint.Color = new Color(176, 190, 197);
			canvas.DrawRoundRect(2f, 2f, Width - 2f, Height - 2f, r / 2f, r / 2f, paint);
		}
		switch (kind)
		{
		case Kind.Pen:
			paint.SetStyle(Paint.Style.Fill);
			paint.Color = new Color(Pen.Color.R, Pen.Color.G, Pen.Color.B);
			canvas.DrawCircle(cx, cy, r, paint);
			break;
		case Kind.Move:
		{
			// Hand: panning the view.
			paint.SetStyle(Paint.Style.Fill);
			paint.Color = new Color(38, 50, 56);
			float x0 = cx - r * 0.75f;
			float[] tops = { 0.7f, 1f, 0.95f, 0.75f };
			for (int i = 0; i < 4; i++)
			{
				float fx = x0 + i * r * 0.42f;
				canvas.DrawRoundRect(fx, cy - r * tops[i], fx + r * 0.36f, cy + r * 0.2f, r * 0.18f, r * 0.18f, paint);
			}
			canvas.DrawRoundRect(x0, cy - r * 0.1f, x0 + r * 1.62f, cy + r, r * 0.35f, r * 0.35f, paint);
			canvas.Save();
			canvas.Rotate(40, x0 + r * 0.15f, cy + r * 0.45f);
			canvas.DrawRoundRect(x0 - r * 0.55f, cy + r * 0.27f, x0 + r * 0.3f, cy + r * 0.63f, r * 0.18f, r * 0.18f, paint);
			canvas.Restore();
			break;
		}
		case Kind.Edit:
			// Four-way arrow: editing and moving elements.
			paint.SetStyle(Paint.Style.Stroke);
			paint.Color = new Color(38, 50, 56);
			paint.StrokeWidth = r / 5f;
			canvas.DrawLine(cx - r, cy, cx + r, cy, paint);
			canvas.DrawLine(cx, cy - r, cx, cy + r, paint);
			for (int i = 0; i < 4; i++)
			{
				canvas.Save();
				canvas.Rotate(90 * i, cx, cy);
				canvas.DrawLine(cx - r * 0.35f, cy - r * 0.65f, cx, cy - r, paint);
				canvas.DrawLine(cx + r * 0.35f, cy - r * 0.65f, cx, cy - r, paint);
				canvas.Restore();
			}
			break;
		case Kind.Pin:
			paint.SetStyle(Paint.Style.Fill);
			paint.Color = new Color(0, 90, 200);
			canvas.DrawRect(cx - r * 0.4f, cy - r, cx + r * 0.4f, cy - r * 0.7f, paint);
			canvas.DrawRect(cx - r * 0.22f, cy - r * 0.7f, cx + r * 0.22f, cy - r * 0.1f, paint);
			canvas.DrawRect(cx - r * 0.65f, cy - r * 0.1f, cx + r * 0.65f, cy + r * 0.15f, paint);
			canvas.DrawRect(cx - r * 0.07f, cy + r * 0.15f, cx + r * 0.07f, cy + r, paint);
			break;
		case Kind.Text:
			// Small letter "t".
			paint.SetStyle(Paint.Style.Fill);
			paint.Color = new Color(38, 50, 56);
			paint.TextAlign = Paint.Align.Center;
			paint.TextSize = r * 2.6f;
			paint.SetTypeface(Typeface.DefaultBold);
			canvas.DrawText("t", cx, cy + r * 0.85f, paint);
			paint.SetTypeface(Typeface.Default);
			break;
		case Kind.Erase:
		{
			// Trash can: lid with a handle and a bin with three grooves.
			paint.SetStyle(Paint.Style.Stroke);
			paint.Color = new Color(38, 50, 56);
			paint.StrokeWidth = r / 6f;
			canvas.DrawLine(cx - r, cy - r * 0.6f, cx + r, cy - r * 0.6f, paint);
			canvas.DrawRect(cx - r * 0.3f, cy - r, cx + r * 0.3f, cy - r * 0.6f, paint);
			Path bin = new Path();
			bin.MoveTo(cx - r * 0.75f, cy - r * 0.45f);
			bin.LineTo(cx - r * 0.6f, cy + r);
			bin.LineTo(cx + r * 0.6f, cy + r);
			bin.LineTo(cx + r * 0.75f, cy - r * 0.45f);
			canvas.DrawPath(bin, paint);
			for (int i = -1; i <= 1; i++)
			{
				canvas.DrawLine(cx + i * r * 0.3f, cy - r * 0.2f, cx + i * r * 0.27f, cy + r * 0.75f, paint);
			}
			break;
		}
		}
	}
}

/// <summary>Table column description: index in the program core, header and relative width.</summary>
internal record TableColumn(int Col, string Title, float Weight);

/// <summary>Table of shots or stations. The comment is in the second line of the row.</summary>
internal class TableAdapter : BaseAdapter
{
	internal const int CommentCol = 5;

	private readonly Context context;

	private readonly System.Windows.Forms.BindingSource data;

	private readonly TableColumn[] columns;

	private readonly bool shots;

	internal Func<int, bool> IsSelected = (int row) => false;

	internal Action<int, int> Clicked;

	internal Action<int, int> LongClicked;

	/// <summary>Collapsible lines of the shot table; null - one line per row (reference points).</summary>
	internal TableRows rows;

	internal TableAdapter(Context context, System.Windows.Forms.BindingSource data, TableColumn[] columns, bool shots)
	{
		this.context = context;
		this.data = data;
		this.columns = columns;
		this.shots = shots;
	}

	private class Holder : Java.Lang.Object
	{
		internal int Row;

		/// <summary>The line shows a collapsed group: a tap expands it.</summary>
		internal bool Collapsed;

		/// <summary>The "To" cell spans the measurement columns (collapsed splays).</summary>
		internal bool Spanned;

		internal TextView[] Cells;

		internal TextView Comment;
	}

	public override int Count => (rows == null) ? data.Count : Rows().Count;

	private TableRows Rows()
	{
		if (rows.builtCount != data.Count)
		{
			rows.Build(data);
		}
		return rows;
	}

	/// <summary>Groups the rows again and redraws the table.</summary>
	internal void Refresh()
	{
		rows?.Build(data);
		NotifyDataSetChanged();
	}

	/// <summary>Line of the list that shows table row "row".</summary>
	internal int PositionOf(int row)
	{
		return (rows == null) ? row : Rows().PositionOf(row);
	}

	/// <summary>Expands the collapsed group that starts at table row "row".</summary>
	private void Expand(int row)
	{
		rows.expanded.Add((Station)data[row]);
		Refresh();
	}

	public override Java.Lang.Object GetItem(int position)
	{
		return null;
	}

	public override long GetItemId(int position)
	{
		return position;
	}

	private int Dp(float v)
	{
		return (int)(v * context.Resources.DisplayMetrics.Density + 0.5f);
	}

	internal View Header()
	{
		LinearLayout layout = new LinearLayout(context);
		layout.SetBackgroundColor(new Color(207, 216, 220));
		foreach (TableColumn column in columns)
		{
			TextView view = new TextView(context);
			view.Text = column.Title;
			view.Gravity = GravityFlags.Center;
			view.SetTextSize(Android.Util.ComplexUnitType.Sp, 12f);
			view.SetTextColor(Color.Black);
			view.SetSingleLine(true);
			view.SetPadding(0, Dp(4), 0, Dp(4));
			layout.AddView(view, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, column.Weight));
		}
		return layout;
	}

	public override View GetView(int position, View convertView, ViewGroup parent)
	{
		if (convertView == null)
		{
			convertView = Create();
		}
		Holder holder = (Holder)convertView.Tag;
		TableRows.Row line = (rows == null) ? new TableRows.Row { First = position, Last = position } : Rows()[position];
		holder.Row = line.First;
		holder.Collapsed = line.Collapsed;
		if (line.Collapsed)
		{
			return Collapsed(convertView, holder, line);
		}
		position = line.First;
		Span(holder, false);
		Station station = (Station)data[position];
		bool leg = shots && station.to != ID.UNDEF;
		bool splay = shots && station.from != ID.UNDEF && station.to == ID.UNDEF;
		// Splays dark grey, shots from other files light grey.
		Color color = station.readOnly ? new Color(130, 130, 130) : (splay ? new Color(96, 96, 96) : Color.Black);
		Checks.Wrong wrong = shots ? Checks.Get(data, position) : Checks.Wrong.None;
		for (int i = 0; i < columns.Length; i++)
		{
			TextView cell = holder.Cells[i];
			cell.Text = station.Get(columns[i].Col);
			cell.SetTextColor(color);
			cell.SetTypeface(null, leg ? TypefaceStyle.Bold : TypefaceStyle.Normal);
			Checks.Wrong mine = columns[i].Col switch
			{
				2 => Checks.Wrong.Dist,
				3 => Checks.Wrong.Azimuth,
				4 => Checks.Wrong.Incl,
				_ => Checks.Wrong.None,
			};
			// A reused cell must lose its old background.
			cell.SetBackgroundColor(((wrong & mine) != 0) ? new Color(255, 180, 180) : Color.Transparent);
		}
		string comment = station.Get(CommentCol);
		holder.Comment.Text = comment;
		holder.Comment.Visibility = (comment == "") ? ViewStates.Gone : ViewStates.Visible;
		convertView.SetBackgroundColor(IsSelected(position) ? new Color(243, 214, 250) : (leg ? new Color(245, 245, 245) : Color.White));
		return convertView;
	}

	/// <summary>A collapsed group: averaged leg or a number of splays, in a tinted line.</summary>
	private View Collapsed(View view, Holder holder, TableRows.Row line)
	{
		Station station = (Station)data[line.First];
		bool leg = station.to != ID.UNDEF;
		Color color = station.readOnly ? new Color(130, 130, 130) : (leg ? Color.Black : new Color(96, 96, 96));
		Span(holder, !leg);
		for (int i = 0; i < columns.Length; i++)
		{
			TextView cell = holder.Cells[i];
			cell.Text = TableRows.Text(data, line, columns[i].Col);
			cell.SetTextColor(color);
			cell.SetTypeface(null, leg ? TypefaceStyle.Bold : TypefaceStyle.Normal);
			cell.SetBackgroundColor(Color.Transparent);
			if (!leg && columns[i].Col == 1)
			{
				// Splays: the number goes right after the station, in the same line.
				cell.Text = TableRows.Number(data, line);
				cell.SetTextColor(new Color(21, 101, 192));
			}
		}
		string info = TableRows.Info(data, line);
		holder.Comment.Text = info;
		holder.Comment.Visibility = (info == "") ? ViewStates.Gone : ViewStates.Visible;
		bool selected = false;
		for (int k = line.First; k <= line.Last; k++)
		{
			selected |= IsSelected(k);
		}
		view.SetBackgroundColor(selected ? new Color(243, 214, 250) : new Color(232, 240, 248));
		return view;
	}

	/// <summary>
	/// Collapsed splays: the "To" cell takes the room of the length, azimuth and inclination
	/// (those cells are hidden); otherwise every cell gets its normal width back.
	/// </summary>
	private void Span(Holder holder, bool on)
	{
		if (holder.Spanned == on)
		{
			return;
		}
		holder.Spanned = on;
		float wide = 0f;
		for (int i = 0; i < columns.Length; i++)
		{
			if (columns[i].Col >= 1 && columns[i].Col <= 4)
			{
				wide += columns[i].Weight;
			}
		}
		for (int i = 0; i < columns.Length; i++)
		{
			int col = columns[i].Col;
			TextView cell = holder.Cells[i];
			if (col == 1)
			{
				cell.LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, on ? wide : columns[i].Weight);
				cell.Gravity = on ? (GravityFlags.Left | GravityFlags.CenterVertical) : GravityFlags.Center;
				cell.SetPadding(on ? Dp(8) : 0, 0, 0, 0);
				// The number of splays in the smaller font of comments.
				cell.SetTextSize(Android.Util.ComplexUnitType.Sp, on ? 12f : 14f);
			}
			else if (col >= 2 && col <= 4)
			{
				cell.Visibility = on ? ViewStates.Gone : ViewStates.Visible;
			}
		}
	}

	private View Create()
	{
		Holder holder = new Holder();
		LinearLayout row = new LinearLayout(context);
		holder.Cells = new TextView[columns.Length];
		for (int i = 0; i < columns.Length; i++)
		{
			int col = columns[i].Col;
			TextView view = new TextView(context);
			view.Gravity = GravityFlags.Center;
			view.SetSingleLine(true);
			view.SetTextSize(Android.Util.ComplexUnitType.Sp, (col == Station.DateCol) ? 12f : 14f);
			view.SetMinHeight(Dp(40));
			view.Click += delegate
			{
				if (holder.Collapsed)
				{
					Expand(holder.Row);
				}
				else
				{
					Clicked(holder.Row, col);
				}
			};
			view.LongClick += delegate
			{
				LongClicked(holder.Row, col);
			};
			holder.Cells[i] = view;
			row.AddView(view, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, columns[i].Weight));
		}
		holder.Comment = new TextView(context);
		holder.Comment.SetTextSize(Android.Util.ComplexUnitType.Sp, 12f);
		holder.Comment.SetTextColor(new Color(21, 101, 192));
		holder.Comment.SetPadding(Dp(8), 0, Dp(8), Dp(6));
		holder.Comment.Click += delegate
		{
			if (holder.Collapsed)
			{
				Expand(holder.Row);
			}
			else
			{
				Clicked(holder.Row, CommentCol);
			}
		};
		holder.Comment.LongClick += delegate
		{
			LongClicked(holder.Row, CommentCol);
		};
		LinearLayout layout = new LinearLayout(context);
		layout.Orientation = Orientation.Vertical;
		layout.AddView(row);
		layout.AddView(holder.Comment);
		layout.Tag = holder;
		return layout;
	}
}
