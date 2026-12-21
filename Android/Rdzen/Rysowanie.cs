// Zastepstwo czesci System.Drawing, ktorej na Androidzie nie ma.
// Point, Rectangle i Color pochodza z .NET; tutaj sa tylko piora, czcionki i plotno.
namespace System.Drawing.Drawing2D
{
	public enum DashStyle
	{
		Solid,
		Dash
	}
}

namespace System.Drawing
{
	using System.Drawing.Drawing2D;

	public enum FontStyle
	{
		Regular
	}

	public enum StringAlignment
	{
		Near,
		Center,
		Far
	}

	public class StringFormat
	{
		public StringAlignment Alignment { get; set; }
	}

	public class Pen
	{
		public Color Color { get; set; }

		public float Width { get; set; } = 1f;

		public DashStyle DashStyle { get; set; }

		public Pen(Color color)
		{
			Color = color;
		}
	}

	public abstract class Brush
	{
	}

	public class SolidBrush : Brush
	{
		public Color Color { get; }

		public SolidBrush(Color color)
		{
			Color = color;
		}
	}

	public class Font
	{
		/// <summary>Wysokosc w punktach plotna (10 na mm).</summary>
		public float Pixels { get; }

		public Font(string name, float points, FontStyle style)
		{
			Pixels = points * 254f / 72f;
		}
	}

	/// <summary>Plotno. Na Androidzie rysuje AndroidGraphics, w testach klasa zliczajaca.</summary>
	public abstract class Graphics
	{
		public abstract void Clear(Color color);

		public abstract void DrawLine(Pen pen, int x1, int y1, int x2, int y2);

		public abstract void DrawLines(Pen pen, Point[] points);

		public abstract void DrawEllipse(Pen pen, int x, int y, int w, int h);

		public abstract void FillPolygon(Brush brush, Point[] points);

		public abstract void DrawString(string s, Font font, Brush brush, float x, float y, StringFormat format);

		public abstract SizeF MeasureString(string s, Font font);

		public void DrawString(string s, Font font, Brush brush, float x, float y)
		{
			DrawString(s, font, brush, x, y, null);
		}
	}
}
