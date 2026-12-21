using System;
using System.Globalization;
using Android.Content;
using Android.Graphics;
using DashStyle = System.Drawing.Drawing2D.DashStyle;

namespace PocketTopo;

/// <summary>Program texts: Polish, English or from the dictionary (PocketTopo/Lang.cs).</summary>
internal static class L
{
	internal static string T(string pl, string en)
	{
		return Lang.T(pl, en);
	}
}

/// <summary>Program settings (on the PC they are in the registry).</summary>
internal class PrefsStore : ISettingsStore
{
	private readonly ISharedPreferences prefs;

	internal PrefsStore(Context context)
	{
		prefs = context.GetSharedPreferences("PocketTopo", FileCreationMode.Private);
	}

	public string Load(string name)
	{
		return prefs.GetString(name, null);
	}

	public void Save(string name, string value)
	{
		prefs.Edit().PutString(name, value).Apply();
	}
}

/// <summary>Drawing of the program core on the Android canvas.</summary>
internal class AndroidGraphics : System.Drawing.Graphics
{
	/// <summary>One canvas point is 0.1 mm - too thin for a line, hence the thickening.</summary>
	private const float LineFactor = 1.8f;

	internal Canvas canvas;

	/// <summary>Canvas rotation [degrees]; text is rotated back so it stays upright.</summary>
	internal float textAngle;

	private readonly Paint line = new Paint(PaintFlags.AntiAlias);

	private readonly Paint text = new Paint(PaintFlags.AntiAlias);

	private readonly Paint fill = new Paint(PaintFlags.AntiAlias);

	private readonly Path path = new Path();

	private readonly DashPathEffect dash = new DashPathEffect(new float[2] { 12f, 8f }, 0f);

	internal AndroidGraphics()
	{
		line.SetStyle(Paint.Style.Stroke);
		line.StrokeCap = Paint.Cap.Round;
		line.StrokeJoin = Paint.Join.Round;
		fill.SetStyle(Paint.Style.Fill);
	}

	private static Color Convert(System.Drawing.Color c)
	{
		return new Color(c.R, c.G, c.B);
	}

	private Paint Setup(System.Drawing.Pen pen)
	{
		line.Color = Convert(pen.Color);
		line.StrokeWidth = pen.Width * LineFactor;
		line.SetPathEffect((pen.DashStyle == DashStyle.Dash) ? dash : null);
		return line;
	}

	public override void Clear(System.Drawing.Color color)
	{
		canvas.DrawColor(Convert(color));
	}

	public override void DrawLine(System.Drawing.Pen pen, int x1, int y1, int x2, int y2)
	{
		if (pen.DashStyle == DashStyle.Dash)
		{
			path.Rewind();
			path.MoveTo(x1, y1);
			path.LineTo(x2, y2);
			canvas.DrawPath(path, Setup(pen));
		}
		else
		{
			canvas.DrawLine(x1, y1, x2, y2, Setup(pen));
		}
	}

	public override void DrawLines(System.Drawing.Pen pen, System.Drawing.Point[] points)
	{
		path.Rewind();
		path.MoveTo(points[0].X, points[0].Y);
		for (int i = 1; i < points.Length; i++)
		{
			path.LineTo(points[i].X, points[i].Y);
		}
		canvas.DrawPath(path, Setup(pen));
	}

	public override void DrawEllipse(System.Drawing.Pen pen, int x, int y, int w, int h)
	{
		canvas.DrawCircle(x + w / 2f, y + h / 2f, w * 0.9f, Setup(pen));
	}

	public override void FillPolygon(System.Drawing.Brush brush, System.Drawing.Point[] points)
	{
		path.Rewind();
		path.MoveTo(points[0].X, points[0].Y);
		for (int i = 1; i < points.Length; i++)
		{
			path.LineTo(points[i].X, points[i].Y);
		}
		path.Close();
		fill.Color = Convert(((System.Drawing.SolidBrush)brush).Color);
		canvas.DrawPath(path, fill);
	}

	public override void DrawString(string s, System.Drawing.Font font, System.Drawing.Brush brush, float x, float y, System.Drawing.StringFormat format)
	{
		text.TextSize = font.Pixels;
		text.Color = Convert(((System.Drawing.SolidBrush)brush).Color);
		bool center = format != null && format.Alignment == System.Drawing.StringAlignment.Center;
		text.TextAlign = center ? Paint.Align.Center : Paint.Align.Left;
		if (textAngle != 0f)
		{
			canvas.Save();
			canvas.Rotate(0f - textAngle, x, y);
		}
		canvas.DrawText(s, x + (center ? 0 : 4), y - text.Ascent(), text);
		if (textAngle != 0f)
		{
			canvas.Restore();
		}
	}

	public override System.Drawing.SizeF MeasureString(string s, System.Drawing.Font font)
	{
		text.TextSize = font.Pixels;
		return new System.Drawing.SizeF(text.MeasureText(s), text.Descent() - text.Ascent());
	}
}
