using System.Drawing;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Table column with the data of the trip the shot belongs to (declination, date).
/// The first row of each trip is highlighted in colour, and in the following rows
/// of the same trip the value is grey - you can see at once where a new trip begins.
/// </summary>
internal class TripColumn : DataGridTextBoxColumn
{
#if !POCKETPC
	private static readonly Brush startBack = new SolidBrush(Color.FromArgb(255, 236, 160));

	protected override void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum, Brush backBrush, Brush foreBrush, bool alignToRight)
	{
		Station station = source.List[rowNum] as Station;
		Station prev = (rowNum > 0) ? (source.List[rowNum - 1] as Station) : null;
		if (station != null && station.trip >= 0)
		{
			if (prev == null || prev.trip != station.trip)
			{
				backBrush = startBack;
				foreBrush = Brushes.Black;
			}
			else
			{
				foreBrush = Brushes.Gray;
				if (TableRows.Shown != null && TableRows.Shown.IsCollapsed(rowNum))
				{
					backBrush = ShotColumn.Back(this, backBrush);
				}
			}
		}
		else if (TableRows.Shown != null && TableRows.Shown.IsCollapsed(rowNum))
		{
			backBrush = ShotColumn.Back(this, backBrush);
		}
		base.Paint(g, bounds, source, rowNum, backBrush, foreBrush, alignToRight);
	}
#endif
}
