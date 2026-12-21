// Replacement for the part of System.Drawing that Android does not have.
// Point, Rectangle and Color come from .NET; here are only pens, fonts and the canvas.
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
		/// <summary>Height in canvas points (10 per mm).</summary>
		public float Pixels { get; }

		public Font(string name, float points, FontStyle style)
		{
			Pixels = points * 254f / 72f;
		}
	}

	/// <summary>Canvas. On Android AndroidGraphics draws, in tests a counting class.</summary>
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
