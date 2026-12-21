using System.Drawing;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Table column with a shot value. Splays have grey letters, and values that disagree with other
/// shots of the same leg - a light red background.
/// </summary>
internal class ShotColumn : DataGridTextBoxColumn
{
#if !POCKETPC
	private static readonly Brush splayText = new SolidBrush(Color.FromArgb(96, 96, 96));

	private static readonly Brush wrongBack = new SolidBrush(Color.FromArgb(255, 180, 180));

	protected override void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum, Brush backBrush, Brush foreBrush, bool alignToRight)
	{
		Station station = source.List[rowNum] as Station;
		if (station != null && station.from != ID.UNDEF && station.to == ID.UNDEF)
		{
			foreBrush = splayText;
		}
		Checks.Wrong mine = MappingName switch
		{
			"Dist" => Checks.Wrong.Dist,
			"Azimuth" => Checks.Wrong.Azimuth,
			"Incl" => Checks.Wrong.Incl,
			_ => Checks.Wrong.None,
		};
		if (mine != Checks.Wrong.None && station != null && (Checks.Get(Station.survey.database, rowNum) & mine) != 0)
		{
			backBrush = wrongBack;
		}
		base.Paint(g, bounds, source, rowNum, backBrush, foreBrush, alignToRight);
	}
#endif
}
