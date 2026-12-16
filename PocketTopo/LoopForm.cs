using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>Okno zamykania petli: bledy petli, wybor metody i wskazanie zakloconych odcinkow.</summary>
internal class LoopForm : Form
{
	private readonly Survey survey;

	private readonly Action changed;

	private readonly ListView listLoops = new ListView();

	private readonly ListView listLegs = new ListView();

	private readonly RadioButton[] methods = new RadioButton[3];

	private readonly CheckBox checkAll = new CheckBox();

	private readonly Label info = new Label();

	private readonly Label labelLegs = new Label();

	private List<Loop> loops = new List<Loop>();

	private bool filling;

	private static string L(string pl, string en)
	{
		return MainForm.Local(pl, en, en, en, en);
	}

	internal LoopForm(Survey survey, Action changed)
	{
		this.survey = survey;
		this.changed = changed;
		Text = L("Zamykanie pętli", "Loop closure");
		Font = SystemFonts.MessageBoxFont;
		StartPosition = FormStartPosition.CenterParent;
		FormBorderStyle = FormBorderStyle.Sizable;
		MinimizeBox = false;
		MaximizeBox = false;
		ShowInTaskbar = false;
		TableLayoutPanel table = new TableLayoutPanel();
		table.Dock = DockStyle.Fill;
		table.Padding = new Padding(10);
		table.ColumnCount = 1;
		table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		Controls.Add(table);

		table.Controls.Add(MakeLabel(L("Pętle (od największego błędu):", "Loops (worst first):")));
		Prepare(listLoops, L("Zamyka się w", "Closes at"), 130, L("Odcinki", "Legs"), 70, L("Długość", "Length"), 80, L("Błąd", "Error"), 80, L("Błąd %", "Error %"), 70, L("Ocena", "Rating"), 170);
		listLoops.MultiSelect = false;
		listLoops.SelectedIndexChanged += delegate
		{
			if (!filling)
			{
				FillLegs();
			}
		};
		table.Controls.Add(listLoops);

		string[] names = new string[3]
		{
			L("Skręcanie odcinków (zmienia głównie azymuty, długości prawie wcale)", "Twist the legs (mostly azimuths, hardly any length change)"),
			L("Zakłócony odcinek (zaznaczone niżej przejmują większość błędu)", "Disturbed leg (those ticked below take most of the error)"),
			L("Dotychczasowa metoda PocketTopo (zmienia też długości)", "Original PocketTopo method (changes lengths too)")
		};
		for (int i = 0; i < 3; i++)
		{
			methods[i] = new RadioButton();
			methods[i].Text = names[i];
			methods[i].AutoSize = true;
			methods[i].Checked = i == Config.loopMethod;
			methods[i].CheckedChanged += delegate(object sender, EventArgs e)
			{
				if (((RadioButton)sender).Checked)
				{
					Preview();
				}
			};
			table.Controls.Add(methods[i]);
		}

		labelLegs.AutoSize = true;
		labelLegs.Margin = new Padding(3, 8, 3, 3);
		table.Controls.Add(labelLegs);
		Prepare(listLegs, L("Odcinek", "Leg"), 170, L("Trzeba skręcić o", "Twist needed"), 130, L("Wyjaśnia błąd w", "Explains the error"), 130, "", 170);
		listLegs.CheckBoxes = true;
		listLegs.ItemChecked += listLegs_ItemChecked;
		table.Controls.Add(listLegs);

		checkAll.Text = L("Także inne pliki z folderu", "Other files of the folder, too");
		checkAll.AutoSize = true;
		checkAll.Checked = true;
		checkAll.CheckedChanged += delegate
		{
			Fill();
		};
		table.Controls.Add(checkAll);

		info.AutoSize = true;
		info.Margin = new Padding(3, 8, 3, 8);
		info.MinimumSize = new Size(0, info.Font.Height * 4 + 4);
		table.Controls.Add(info);

		FlowLayoutPanel buttons = new FlowLayoutPanel();
		buttons.AutoSize = true;
		buttons.Dock = DockStyle.Fill;
		buttons.Controls.Add(MakeButton(L("Wyrównaj", "Close loops"), delegate
		{
			Close(close: true);
		}));
		buttons.Controls.Add(MakeButton(L("Cofnij wyrównanie", "Reset"), delegate
		{
			Close(close: false);
		}));
		Button exit = MakeButton(L("Zamknij okno", "Close window"), delegate
		{
			Close();
		});
		CancelButton = exit;
		buttons.Controls.Add(exit);
		table.Controls.Add(buttons);

		table.RowCount = table.Controls.Count;
		for (int i = 0; i < table.Controls.Count; i++)
		{
			bool list = table.Controls[i] is ListView;
			table.RowStyles.Add(list ? new RowStyle(SizeType.Percent, 50f) : new RowStyle(SizeType.AutoSize));
		}
		int num = Font.Height;
		ClientSize = new Size(num * 44, num * 40);
		MinimumSize = new Size(num * 30, num * 34);
		Fill();
	}

	private static Label MakeLabel(string text)
	{
		Label label = new Label();
		label.Text = text;
		label.AutoSize = true;
		return label;
	}

	private static Button MakeButton(string text, EventHandler click)
	{
		Button button = new Button();
		button.Text = text;
		button.AutoSize = true;
		button.Click += click;
		return button;
	}

	private void Prepare(ListView list, params object[] columns)
	{
		list.View = View.Details;
		list.FullRowSelect = true;
		list.HideSelection = false;
		list.GridLines = true;
		list.Dock = DockStyle.Fill;
		for (int i = 0; i < columns.Length; i += 2)
		{
			list.Columns.Add((string)columns[i], (int)columns[i + 1] * Font.Height / 15);
		}
	}

	private int Method => methods[0].Checked ? 0 : (methods[1].Checked ? 1 : 2);

	private static string Length(double mm)
	{
		return (mm / Config.unit).ToString("f2") + " " + Config.unitCh;
	}

	private void Fill()
	{
		Cursor.Current = Cursors.WaitCursor;
		filling = true;
		listLoops.Items.Clear();
		loops = survey.GetLoops(checkAll.Checked);
		List<KeyValuePair<double, ListViewItem>> items = new List<KeyValuePair<double, ListViewItem>>();
		foreach (Loop loop in loops)
		{
			double ratio = LoopSolver.Ratio(loop);
			ListViewItem item = new ListViewItem(loop.Name);
			item.Tag = loop;
			item.SubItems.Add(loop.Legs().Count.ToString());
			item.SubItems.Add(Length(loop.Length));
			item.SubItems.Add(Length(loop.Misclosure));
			item.SubItems.Add((100.0 * loop.Misclosure / loop.Length).ToString("f1"));
			item.SubItems.Add(LoopSolver.IsGross(loop) ? L("sprawdź numery punktów", "check the station IDs") : (ratio > 2.0) ? L("duży błąd - coś zakłócone", "large - something is wrong") : L("w normie", "normal"));
			if (ratio > 2.0)
			{
				item.ForeColor = Color.Firebrick;
			}
			items.Add(new KeyValuePair<double, ListViewItem>(ratio, item));
		}
		items.Sort((KeyValuePair<double, ListViewItem> a, KeyValuePair<double, ListViewItem> b) => b.Key.CompareTo(a.Key));
		foreach (KeyValuePair<double, ListViewItem> item in items)
		{
			listLoops.Items.Add(item.Value);
		}
		if (listLoops.Items.Count > 0)
		{
			listLoops.Items[0].Selected = true;
		}
		filling = false;
		FillLegs();
		Cursor.Current = null;
	}

	private void FillLegs()
	{
		filling = true;
		listLegs.Items.Clear();
		labelLegs.Text = L("Odcinki wybranej pętli, od najbardziej podejrzanego:", "Legs of the selected loop, most suspicious first:");
		if (listLoops.SelectedItems.Count > 0)
		{
			Loop loop = (Loop)listLoops.SelectedItems[0].Tag;
			bool bad = listLoops.SelectedItems[0].ForeColor == Color.Firebrick;
			int num = 0;
			foreach (LoopSolver.Suspect suspect in LoopSolver.FindSuspects(loop, loops, survey.disturbed))
			{
				ListViewItem item = new ListViewItem(LoopSolver.LegName(suspect.station));
				item.Tag = suspect.station;
				item.SubItems.Add(LoopSolver.TwistText(suspect.twist));
				item.SubItems.Add((100.0 * suspect.explained).ToString("f0") + " %");
				item.SubItems.Add((bad && num < 3 && suspect.Likely) ? L("podejrzany", "suspect") : "");
				item.Checked = survey.disturbed.Contains(suspect.station);
				listLegs.Items.Add(item);
				num++;
			}
			if (bad && num > 0 && listLegs.Items[0].SubItems[3].Text == "")
			{
				labelLegs.Text = L("Żaden pojedynczy azymut nie tłumaczy tego błędu. Sprawdź też długości, nachylenia i numery punktów.", "No single azimuth explains this error. Check lengths, inclinations and station IDs, too.");
			}
		}
		filling = false;
		Preview();
	}

	private void listLegs_ItemChecked(object sender, ItemCheckedEventArgs e)
	{
		if (filling)
		{
			return;
		}
		Station station = (Station)e.Item.Tag;
		if (e.Item.Checked)
		{
			survey.disturbed.Add(station);
			if (!methods[1].Checked)
			{
				methods[1].Checked = true;
				return;
			}
		}
		else
		{
			survey.disturbed.Remove(station);
		}
		Preview();
	}

	private void Preview()
	{
		if (!filling)
		{
			info.Text = Describe(survey, loops, Method);
		}
	}

	/// <summary>Co zrobi wyrownanie.</summary>
	private static string Describe(Survey survey, List<Loop> loops, int method)
	{
		if (loops.Count == 0)
		{
			return L("W pomiarach nie ma zamkniętych pętli.", "There are no closed loops in the data.");
		}
		if (method == LoopSolver.Classic)
		{
			return L("Błąd zostanie rozłożony według długości odcinków.", "The error will be distributed by leg length.");
		}
		if (method == LoopSolver.Disturbed && survey.disturbed.Count == 0)
		{
			return L("Zaznacz na liście odcinek, przy którym było zakłócenie.", "Tick the leg that was disturbed.");
		}
		LoopSolver solver = new LoopSolver(loops, (method == LoopSolver.Disturbed) ? survey.disturbed : null);
		solver.Solve();
		LoopSolver.Leg leg = solver.LargestTwist();
		string text = loops.Exists(LoopSolver.IsGross) ? L("Uwaga: w niektórych pętlach błąd jest ogromny. Najpierw sprawdź tam numery punktów.\n", "Warning: some loops have a huge error. Check the station IDs there first.\n") : "";
		text += (leg == null) ? "" : (L("Największe skręcenie: ", "Largest twist: ") + LoopSolver.LegName(leg.station) + L(" o ", " by ") + LoopSolver.TwistText(leg.TwistDegrees) + "\n");
		text = text + L("Największa zmiana długości: ", "Largest length change: ") + Length(solver.LargestStretch());
		if (solver.Residual > 10.0)
		{
			text = text + "\n" + L("Samo skręcanie nie domyka wszystkich pętli; reszta będzie rozłożona dotychczasową metodą: ", "Twisting alone does not close all loops; the rest will be distributed the original way: ") + Length(solver.Residual);
		}
		return text;
	}

	private void Close(bool close)
	{
		Cursor.Current = Cursors.WaitCursor;
		Config.loopMethod = Method;
		survey.CloseLoops(close, checkAll.Checked);
		changed();
		Loop selected = (listLoops.SelectedItems.Count > 0) ? ((Loop)listLoops.SelectedItems[0].Tag) : null;
		string name = selected?.Name;
		Fill();
		foreach (ListViewItem item in listLoops.Items)
		{
			if (((Loop)item.Tag).Name == name)
			{
				item.Selected = true;
				break;
			}
		}
		info.Text = (close ? L("Wyrównane. Wartości w tabeli pozostały bez zmian.", "Closed. The table values are unchanged.") : L("Wyrównanie cofnięte.", "Closure removed.")) + "\n" + info.Text;
		Cursor.Current = null;
	}
}
