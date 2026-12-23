using System.Drawing;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Table column with a shot value. Splays have grey letters, and values that disagree with other
/// shots of the same leg - a light red background. A collapsed line (TableRows) shows the averaged
/// leg, or for splays their number in small blue letters right after the station.
/// </summary>
internal class ShotColumn : DataGridTextBoxColumn
{
#if !POCKETPC
	private static readonly Brush splayText = new SolidBrush(Color.FromArgb(96, 96, 96));

	private static readonly Brush wrongBack = new SolidBrush(Color.FromArgb(255, 180, 180));

	internal static readonly Brush collapsedBack = new SolidBrush(Color.FromArgb(232, 240, 248));

	private static readonly Brush numberText = new SolidBrush(Color.FromArgb(21, 101, 192));

	private Font small;

	/// <summary>Column of the program core (Station.Get), -1 - another one.</summary>
	private int Col => MappingName switch
	{
		"From" => 0,
		"To" => 1,
		"Dist" => 2,
		"Azimuth" => 3,
		"Incl" => 4,
		"Comment" => 5,
		_ => -1,
	};

	/// <summary>Background of a collapsed line, but the selection stays visible.</summary>
	internal static Brush Back(DataGridColumnStyle column, Brush backBrush)
	{
		DataGridTableStyle style = column.DataGridTableStyle;
		if (backBrush is SolidBrush solid && style != null && solid.Color == style.SelectionBackColor)
		{
			return backBrush;
		}
		return collapsedBack;
	}

	protected override object GetColumnValueAtRow(CurrencyManager source, int rowNum)
	{
		TableRows view = TableRows.Shown;
		int col = Col;
		if (view != null && col >= 0 && view.IsCollapsed(rowNum))
		{
			if (col == 5)
			{
				// On the PC the column only marks a comment ("*"), here: a comment of any shot of the group.
				Station first = (Station)view.data[view[rowNum].First];
				if (TableRows.Info(view.data, view[rowNum]) != "")
				{
					return first.readOnly ? "+" : "*";
				}
				return first.readOnly ? "-" : "";
			}
			return TableRows.Text(view.data, view[rowNum], col);
		}
		return base.GetColumnValueAtRow(source, rowNum);
	}

	protected override void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum, Brush backBrush, Brush foreBrush, bool alignToRight)
	{
		Station station = source.List[rowNum] as Station;
		TableRows view = TableRows.Shown;
		int col = Col;
		if (view != null && view.IsCollapsed(rowNum))
		{
			backBrush = Back(this, backBrush);
			if (station != null && station.to == ID.UNDEF && col >= 1 && col <= 4)
			{
				PaintNumber(g, bounds, view, rowNum, backBrush);
				return;
			}
		}
		if (station != null && station.from != ID.UNDEF && station.to == ID.UNDEF)
		{
			foreBrush = splayText;
		}
		Checks.Wrong mine = col switch
		{
			2 => Checks.Wrong.Dist,
			3 => Checks.Wrong.Azimuth,
			4 => Checks.Wrong.Incl,
			_ => Checks.Wrong.None,
		};
		int row = (view == null) ? rowNum : view.DataRowOf(rowNum);
		if (mine != Checks.Wrong.None && station != null && (Checks.Get(Station.survey.database, row) & mine) != 0)
		{
			backBrush = wrongBack;
		}
		base.Paint(g, bounds, source, rowNum, backBrush, foreBrush, alignToRight);
	}

	/// <summary>
	/// Collapsed splays: "8 domiarów" goes across the To, length, azimuth and inclination cells.
	/// Each of these columns paints its own piece of the text.
	/// </summary>
	private void PaintNumber(Graphics g, Rectangle bounds, TableRows view, int rowNum, Brush backBrush)
	{
		g.FillRectangle(backBrush, bounds);
		GridColumnStylesCollection columns = DataGridTableStyle.GridColumnStyles;
		int left = bounds.X;
		int width = 0;
		bool before = true;
		foreach (DataGridColumnStyle column in columns)
		{
			int c = (column is ShotColumn shot) ? shot.Col : -1;
			if (c < 1 || c > 4)
			{
				continue;
			}
			if (column == this)
			{
				before = false;
			}
			else if (before)
			{
				left -= column.Width;
			}
			width += column.Width;
		}
		Font font = DataGridTableStyle.DataGrid?.Font ?? Control.DefaultFont;
		if (small == null || small.FontFamily.Name != font.FontFamily.Name)
		{
			small = new Font(font.FontFamily, font.Size * 0.85f);
		}
		Region clip = g.Clip;
		g.SetClip(bounds);
		RectangleF place = new RectangleF(left + 4, bounds.Y, width - 4, bounds.Height);
		using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap))
		{
			format.LineAlignment = StringAlignment.Center;
			g.DrawString(TableRows.Number(view.data, view[rowNum]), small, numberText, place, format);
		}
		g.Clip = clip;
	}
#endif
}
