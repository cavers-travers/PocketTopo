using System;
using Android.Content;
using Android.Graphics;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;

namespace PocketTopo;

/// <summary>
/// 3D preview: one finger rotates, two fingers zoom in, zoom out and pan,
/// a tap on a station shows its description, a double tap restores the whole view.
/// </summary>
internal class ModelView : View
{
	private readonly View3D model;

	private readonly AndroidGraphics graphics = new AndroidGraphics();

	private readonly float k;

	private float lastX;

	private float lastY;

	private float lastDist;

	private float path;

	private long lastTap;

	/// <summary>There were two fingers: the rest of the gesture with one finger no longer rotates.</summary>
	private bool gesture;

	/// <summary>A finger grabbed a grid handle.</summary>
	private bool dragHandle;

	/// <summary>Long press on a station: station menu.</summary>
	internal Action<Station> LongPressed;

	private readonly Android.OS.Handler handler = new Android.OS.Handler(Android.OS.Looper.MainLooper);

	private Java.Lang.Runnable longPress;

	/// <summary>The menu was already shown: lifting the finger is not a tap.</summary>
	private bool longDone;

	private void CancelLongPress()
	{
		if (longPress != null)
		{
			handler.RemoveCallbacks(longPress);
			longPress = null;
		}
	}

	/// <summary>Grid height box above the view.</summary>
	private LinearLayout box;

	private TextView boxLabel;

	private EditText boxText;

	/// <summary>The text is changed by the program, not by the user.</summary>
	private bool updating;

	internal ModelView(Context context, View3D model)
		: base(context)
	{
		this.model = model;
		// The canvas has 10 points per millimetre, the same as the map and sketches.
		k = (float)context.Resources.DisplayMetrics.DensityDpi / 254f;
		model.Invalidated += delegate
		{
			Invalidate();
		};
	}

	/// <summary>Creates the grid height box in the same FrameLayout as the view.</summary>
	internal void AttachHeightBox(FrameLayout parent)
	{
		float dp = Context.Resources.DisplayMetrics.Density;
		box = new LinearLayout(Context);
		box.Orientation = Orientation.Vertical;
		box.SetBackgroundColor(new Color(255, 255, 225));
		box.SetPadding((int)(8 * dp), (int)(4 * dp), (int)(8 * dp), (int)(4 * dp));
		box.Elevation = 4 * dp;
		boxLabel = new TextView(Context);
		boxLabel.SetTextColor(Color.Black);
		boxLabel.SetTextSize(Android.Util.ComplexUnitType.Sp, 13f);
		box.AddView(boxLabel);
		boxText = new EditText(Context);
		boxText.InputType = InputTypes.ClassNumber | InputTypes.NumberFlagDecimal | InputTypes.NumberFlagSigned;
		boxText.KeyListener = Android.Text.Method.DigitsKeyListener.GetInstance("0123456789.,-");
		boxText.SetSingleLine(true);
		boxText.ImeOptions = ImeAction.Done;
		boxText.SetMinWidth((int)(110 * dp));
		boxText.SetTextColor(Color.Black);
		boxText.TextChanged += delegate
		{
			if (!updating)
			{
				boxText.SetTextColor(model.SetGridHeight(boxText.Text) ? Color.Black : Color.Red);
			}
		};
		boxText.EditorAction += delegate(object sender, TextView.EditorActionEventArgs e)
		{
			e.Handled = true;
			model.EndGridEdit();
		};
		box.AddView(boxText);
		box.Visibility = ViewStates.Gone;
		parent.AddView(box, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.Left));
		model.GridBox = ShowHeightBox;
	}

	private void ShowHeightBox(bool show)
	{
		if (!show)
		{
			if (box.Visibility != ViewStates.Gone)
			{
				if (boxText.HasFocus)
				{
					((InputMethodManager)Context.GetSystemService(Context.InputMethodService)).HideSoftInputFromWindow(boxText.WindowToken, HideSoftInputFlags.None);
					boxText.ClearFocus();
				}
				box.Visibility = ViewStates.Gone;
			}
			return;
		}
		boxLabel.Text = model.GridHeightLabel;
		if (!boxText.HasFocus)
		{
			updating = true;
			boxText.Text = model.GridHeightText();
			boxText.SetTextColor(Color.Black);
			updating = false;
		}
		FrameLayout.LayoutParams lp = (FrameLayout.LayoutParams)box.LayoutParameters;
		int w = Math.Max(box.Width, 1);
		int h = Math.Max(box.Height, 1);
		lp.LeftMargin = Math.Max(0, Math.Min((int)(model.gridBoxX * k), Width - w));
		lp.TopMargin = Math.Max(0, Math.Min((int)(model.gridBoxY * k), Height - h));
		box.LayoutParameters = lp;
		box.Visibility = ViewStates.Visible;
	}

	protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
	{
		base.OnSizeChanged(w, h, oldw, oldh);
		model.Width = Math.Max(1, (int)(w / k));
		model.Height = Math.Max(1, (int)(h / k));
	}

	protected override void OnDraw(Canvas canvas)
	{
		canvas.Save();
		canvas.Scale(k, k);
		graphics.canvas = canvas;
		model.PaintDirect(graphics);
		canvas.Restore();
	}

	internal Bitmap ToBitmap()
	{
		Bitmap bitmap = Bitmap.CreateBitmap(Width, Height, Bitmap.Config.Argb8888);
		OnDraw(new Canvas(bitmap));
		return bitmap;
	}

	/// <summary>Middle between the fingers and their distance, in canvas points.</summary>
	private void GetFingers(MotionEvent e, out float x, out float y, out float dist)
	{
		x = (e.GetX(0) + e.GetX(1)) / 2f / k;
		y = (e.GetY(0) + e.GetY(1)) / 2f / k;
		float dx = (e.GetX(0) - e.GetX(1)) / k;
		float dy = (e.GetY(0) - e.GetY(1)) / k;
		dist = Math.Max(1f, (float)Math.Sqrt(dx * dx + dy * dy));
	}

	public override bool OnTouchEvent(MotionEvent e)
	{
		switch (e.ActionMasked)
		{
		case MotionEventActions.Down:
			Parent.RequestDisallowInterceptTouchEvent(true);
			lastX = e.GetX() / k;
			lastY = e.GetY() / k;
			path = 0f;
			gesture = false;
			dragHandle = model.GrabGrid(lastX, lastY);
			longDone = false;
			CancelLongPress();
			if (!dragHandle)
			{
				float px = lastX;
				float py = lastY;
				longPress = new Java.Lang.Runnable(delegate
				{
					longPress = null;
					if (gesture || path > 20f)
					{
						return;
					}
					Station s = model.StationAt(px, py);
					if (s != null)
					{
						longDone = true;
						PerformHapticFeedback(FeedbackConstants.LongPress);
						LongPressed?.Invoke(s);
					}
				});
				handler.PostDelayed(longPress, ViewConfiguration.LongPressTimeout + 100);
			}
			break;
		case MotionEventActions.PointerDown:
			CancelLongPress();
			if (e.PointerCount == 2)
			{
				dragHandle = false;
				gesture = true;
				GetFingers(e, out lastX, out lastY, out lastDist);
			}
			break;
		case MotionEventActions.Move:
			if (dragHandle)
			{
				float y = e.GetY() / k;
				model.DragGrid(y - lastY);
				lastY = y;
			}
			else if (gesture)
			{
				if (e.PointerCount == 2)
				{
					GetFingers(e, out var x, out var y, out var dist);
					model.Pan(x - lastX, y - lastY);
					model.Zoom(dist / lastDist, x, y);
					lastX = x;
					lastY = y;
					lastDist = dist;
				}
			}
			else
			{
				float x = e.GetX() / k;
				float y = e.GetY() / k;
				path += Math.Abs(x - lastX) + Math.Abs(y - lastY);
				model.Rotate(x - lastX, y - lastY);
				lastX = x;
				lastY = y;
			}
			break;
		case MotionEventActions.PointerUp:
			// Of three fingers two remain, perhaps different ones than before.
			if (e.PointerCount == 3)
			{
				int up = e.ActionIndex;
				int a = (up == 0) ? 1 : 0;
				int b = (up == 2) ? 1 : 2;
				float dx = (e.GetX(a) - e.GetX(b)) / k;
				float dy = (e.GetY(a) - e.GetY(b)) / k;
				lastX = (e.GetX(a) + e.GetX(b)) / 2f / k;
				lastY = (e.GetY(a) + e.GetY(b)) / 2f / k;
				lastDist = Math.Max(1f, (float)Math.Sqrt(dx * dx + dy * dy));
			}
			break;
		case MotionEventActions.Up:
			// A movement shorter than 2 mm is a tap.
			CancelLongPress();
			if (longDone)
			{
				longDone = false;
				lastTap = 0L;
			}
			else if (dragHandle)
			{
				// The height box stays until a tap elsewhere.
				dragHandle = false;
				lastTap = 0L;
			}
			else if (gesture || path > 20f)
			{
				lastTap = 0L;
			}
			else if (lastTap != 0L && e.EventTime - lastTap < 350)
			{
				lastTap = 0L;
				model.ResetView();
			}
			else
			{
				lastTap = e.EventTime;
				model.Tap(lastX, lastY);
			}
			break;
		case MotionEventActions.Cancel:
			CancelLongPress();
			lastTap = 0L;
			break;
		}
		return true;
	}
}
