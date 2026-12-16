using System;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using Control = System.Windows.Forms.Control;

namespace PocketTopo;

/// <summary>
/// Widok mapy lub szkicu. Jeden palec rysuje albo przesuwa, dwa palce przesuwaja
/// i zmieniaja skale, przytrzymanie otwiera menu stacji.
/// </summary>
internal class DrawView : View
{
	/// <summary>Ruch mniejszy niz 0,6 mm to jeszcze dotkniecie.</summary>
	private const int Slop = 6;

	private readonly Control control;

	private readonly Action<AndroidGraphics> paint;

	private readonly AndroidGraphics graphics = new AndroidGraphics();

	private readonly Handler handler = new Handler(Looper.MainLooper);

	private readonly float k;

	private int downX;

	private int downY;

	private long startTime;

	private bool pending;

	private bool started;

	private bool gesture;

	private float startDist;

	private double startScale;

	private int lastX;

	private int lastY;

	private Action longPress;

	internal Func<Mapping> CurrentMap;

	/// <summary>Czy jeden palec teraz rysuje (wtedy przytrzymanie nie otwiera menu).</summary>
	internal Func<bool> Editing = () => false;

	internal Action<int, int> LongPressed;

	internal DrawView(Context context, Control control, Action<AndroidGraphics> paint)
		: base(context)
	{
		this.control = control;
		this.paint = paint;
		// Plotno ma 10 punktow na milimetr niezaleznie od ekranu.
		k = (float)context.Resources.DisplayMetrics.DensityDpi / 254f;
		control.Invalidated += delegate
		{
			Invalidate();
		};
	}

	protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
	{
		base.OnSizeChanged(w, h, oldw, oldh);
		control.Width = Math.Max(1, (int)(w / k));
		control.Height = Math.Max(1, (int)(h / k));
	}

	protected override void OnDraw(Canvas canvas)
	{
		canvas.Save();
		canvas.Scale(k, k);
		graphics.canvas = canvas;
		paint(graphics);
		canvas.Restore();
	}

	internal Bitmap ToBitmap()
	{
		Bitmap bitmap = Bitmap.CreateBitmap(Width, Height, Bitmap.Config.Argb8888);
		OnDraw(new Canvas(bitmap));
		return bitmap;
	}

	private int Log(float v)
	{
		return (int)Math.Round(v / k);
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

	private void StartGesture(MotionEvent e)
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
		gesture = true;
		Mapping map = CurrentMap();
		startScale = map.ScaleFactor();
		startDist = Math.Max(1f, Spread(e));
		lastX = Log((e.GetX(0) + e.GetX(1)) / 2f);
		lastY = Log((e.GetY(0) + e.GetY(1)) / 2f);
	}

	private static float Spread(MotionEvent e)
	{
		float num = e.GetX(0) - e.GetX(1);
		float num2 = e.GetY(0) - e.GetY(1);
		return (float)Math.Sqrt(num * num + num2 * num2);
	}

	public override bool OnTouchEvent(MotionEvent e)
	{
		switch (e.ActionMasked)
		{
		case MotionEventActions.Down:
			Parent.RequestDisallowInterceptTouchEvent(true);
			downX = Log(e.GetX());
			downY = Log(e.GetY());
			startTime = e.EventTime;
			pending = true;
			started = false;
			gesture = false;
			if (!Editing())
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
			break;
		case MotionEventActions.PointerDown:
			if (e.PointerCount == 2)
			{
				StartGesture(e);
			}
			break;
		case MotionEventActions.Move:
			if (gesture)
			{
				if (e.PointerCount >= 2)
				{
					int x = Log((e.GetX(0) + e.GetX(1)) / 2f);
					int y = Log((e.GetY(0) + e.GetY(1)) / 2f);
					Mapping map = CurrentMap();
					map.MoveOrigin(lastX - x, lastY - y);
					map.SetScale(startScale * startDist / Math.Max(1f, Spread(e)), x, y);
					lastX = x;
					lastY = y;
				}
				break;
			}
			if (pending && Math.Abs(Log(e.GetX()) - downX) + Math.Abs(Log(e.GetY()) - downY) >= Slop)
			{
				CancelLongPress2();
				Begin();
			}
			if (started)
			{
				for (int i = 0; i < e.HistorySize; i++)
				{
					control.Move(Log(e.GetHistoricalX(i)), Log(e.GetHistoricalY(i)));
				}
				control.Move(Log(e.GetX()), Log(e.GetY()));
			}
			break;
		case MotionEventActions.Up:
			CancelLongPress2();
			if (!gesture)
			{
				Begin();
				if (started)
				{
					control.Up(downX, downY);
				}
			}
			started = false;
			gesture = false;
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
			break;
		}
		return true;
	}
}

/// <summary>Przycisk narzedzia szkicu: przesuwanie, kolor albo gumka.</summary>
internal class ToolButton : View
{
	internal enum Kind
	{
		Move,
		Pen,
		Erase,
		Pin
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
		case Kind.Erase:
			canvas.Save();
			canvas.Rotate(-40f, cx, cy);
			paint.SetStyle(Paint.Style.Fill);
			paint.Color = new Color(240, 150, 160);
			canvas.DrawRect(cx - r, cy - r * 0.5f, cx, cy + r * 0.5f, paint);
			paint.SetStyle(Paint.Style.Stroke);
			paint.Color = new Color(38, 50, 56);
			paint.StrokeWidth = r / 6f;
			canvas.DrawRect(cx - r, cy - r * 0.5f, cx + r, cy + r * 0.5f, paint);
			canvas.Restore();
			break;
		}
	}
}

/// <summary>Opis kolumny tabeli: numer w rdzeniu programu, naglowek i wzgledna szerokosc.</summary>
internal record TableColumn(int Col, string Title, float Weight);

/// <summary>Tabela pomiarow lub punktow. Komentarz jest w drugiej linii wiersza.</summary>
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

		internal TextView[] Cells;

		internal TextView Comment;
	}

	public override int Count => data.Count;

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
		holder.Row = position;
		Station station = (Station)data[position];
		bool leg = shots && station.to != ID.UNDEF;
		Color color = station.readOnly ? new Color(130, 130, 130) : Color.Black;
		for (int i = 0; i < columns.Length; i++)
		{
			TextView cell = holder.Cells[i];
			cell.Text = station.Get(columns[i].Col);
			cell.SetTextColor(color);
			cell.SetTypeface(null, leg ? TypefaceStyle.Bold : TypefaceStyle.Normal);
		}
		string comment = station.Get(CommentCol);
		holder.Comment.Text = comment;
		holder.Comment.Visibility = (comment == "") ? ViewStates.Gone : ViewStates.Visible;
		convertView.SetBackgroundColor(IsSelected(position) ? new Color(243, 214, 250) : (leg ? new Color(245, 245, 245) : Color.White));
		return convertView;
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
				Clicked(holder.Row, col);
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
			Clicked(holder.Row, CommentCol);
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
