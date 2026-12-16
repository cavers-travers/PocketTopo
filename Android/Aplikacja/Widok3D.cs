using System;
using Android.Content;
using Android.Graphics;
using Android.Views;

namespace PocketTopo;

/// <summary>
/// Podgląd 3D: jeden palec obraca, dwa palce przybliżają, oddalają i przesuwają,
/// podwójne dotknięcie przywraca widok całości.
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

	/// <summary>Byly dwa palce: reszta gestu jednym palcem juz nie obraca.</summary>
	private bool gesture;

	internal ModelView(Context context, View3D model)
		: base(context)
	{
		this.model = model;
		// Plotno ma 10 punktow na milimetr, tak jak mapa i szkice.
		k = (float)context.Resources.DisplayMetrics.DensityDpi / 254f;
		model.Invalidated += delegate
		{
			Invalidate();
		};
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

	/// <summary>Srodek miedzy palcami i ich odleglosc, w punktach plotna.</summary>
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
			break;
		case MotionEventActions.PointerDown:
			if (e.PointerCount == 2)
			{
				gesture = true;
				GetFingers(e, out lastX, out lastY, out lastDist);
			}
			break;
		case MotionEventActions.Move:
			if (gesture)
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
			// Z trzech palcow zostaja dwa, byc moze inne niz przedtem.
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
			// Ruch krotszy niz 2 mm to dotkniecie.
			if (gesture || path > 20f)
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
			}
			break;
		case MotionEventActions.Cancel:
			lastTap = 0L;
			break;
		}
		return true;
	}
}
