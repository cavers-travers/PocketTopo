using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>Simple dialogs of the new functions (PC only): text, shot agreement, declination, coordinate system, markers.</summary>
internal static class Dialogs
{
	internal static string L(string pl, string en)
	{
		return Note.L(pl, en);
	}

	/// <summary>Window with OK and Cancel buttons at the bottom; returns the y position of the next row.</summary>
	private static Form NewForm(string title, int width)
	{
		Form form = new Form();
		form.Text = title;
		form.FormBorderStyle = FormBorderStyle.FixedDialog;
		form.MaximizeBox = false;
		form.MinimizeBox = false;
		form.ShowInTaskbar = false;
		form.StartPosition = FormStartPosition.CenterParent;
		form.AutoScaleMode = AutoScaleMode.Font;
		form.ClientSize = new Size(width, 100);
		form.Font = SystemFonts.MessageBoxFont;
		return form;
	}

	private static void Buttons(Form form, int y)
	{
		Button ok = new Button();
		ok.Text = "OK";
		ok.DialogResult = DialogResult.OK;
		ok.SetBounds(form.ClientSize.Width - 170, y, 75, 26);
		Button cancel = new Button();
		cancel.Text = L("Anuluj", "Cancel");
		cancel.DialogResult = DialogResult.Cancel;
		cancel.SetBounds(form.ClientSize.Width - 88, y, 75, 26);
		form.Controls.Add(ok);
		form.Controls.Add(cancel);
		form.AcceptButton = ok;
		form.CancelButton = cancel;
		form.ClientSize = new Size(form.ClientSize.Width, y + 38);
	}

	private static Label AddLabel(Form form, string text, int x, int y, int width)
	{
		Label label = new Label();
		label.Text = text;
		label.AutoSize = false;
		label.SetBounds(x, y + 3, width, 20);
		form.Controls.Add(label);
		return label;
	}

	/// <summary>In a number field a comma is entered as a point.</summary>
	internal static void DecimalPoint(TextBox box)
	{
		box.KeyPress += delegate(object sender, KeyPressEventArgs e)
		{
			if (e.KeyChar == ',')
			{
				e.KeyChar = '.';
			}
		};
	}

	private static TextBox AddText(Form form, string text, int x, int y, int width)
	{
		TextBox box = new TextBox();
		box.Text = text;
		box.SetBounds(x, y, width, 23);
		form.Controls.Add(box);
		return box;
	}

	/// <summary>Asks for one line of text; null = cancelled.</summary>
	internal static string InputText(IWin32Window owner, string title, string prompt, string initial)
	{
		using Form form = NewForm(title, 380);
		AddLabel(form, prompt, 12, 10, 356);
		TextBox box = AddText(form, initial, 12, 34, 356);
		Buttons(form, 70);
		box.SelectAll();
		return (form.ShowDialog(owner) == DialogResult.OK) ? box.Text : null;
	}

	private static bool ParseNumber(string s, out double value)
	{
		return double.TryParse(s.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, Exporter.inv, out value);
	}

	/// <summary>Agreement limits for shots of the same leg.</summary>
	internal static void Tolerance(IWin32Window owner)
	{
		using Form form = NewForm(L("Zgodność pomiarów", "Shot agreement"), 380);
		AddLabel(form, L("Pomiary tego samego ciągu (powtórzone lub wstecz) uznaje się za zgodne, gdy różnią się najwyżej o:", "Repeated or backsight shots of one leg agree when they differ by at most:"), 12, 8, 356).Height = 40;
		AddLabel(form, L("odległość [cm]:", "distance [cm]:"), 12, 52, 200);
		TextBox dist = AddText(form, (Config.tolDist / 10.0).ToString("0.#", Exporter.inv), 220, 52, 80);
		AddLabel(form, L("lub % długości (gdy więcej):", "or % of length (if more):"), 12, 82, 200);
		TextBox percent = AddText(form, (Config.tolPercent / 10.0).ToString("0.#", Exporter.inv), 220, 82, 80);
		AddLabel(form, L("kierunek [°]:", "direction [°]:"), 12, 112, 200);
		TextBox angle = AddText(form, (Config.tolAngle / 10.0).ToString("0.0#", Exporter.inv), 220, 112, 80);
		DecimalPoint(dist);
		DecimalPoint(percent);
		DecimalPoint(angle);
		Label example = AddLabel(form, "", 12, 140, 356);
		example.ForeColor = Color.DimGray;
		void Example(object sender, EventArgs e)
		{
			example.Text = (ParseNumber(dist.Text, out var d) && ParseNumber(percent.Text, out var p)) ? (L("Np. przy 2 m: ", "E.g. at 2 m: ") + ToleranceAt(d, p, 2.0) + L(", przy 50 m: ", ", at 50 m: ") + ToleranceAt(d, p, 50.0)) : "";
		}
		dist.TextChanged += Example;
		percent.TextChanged += Example;
		Example(null, EventArgs.Empty);
		CheckBox warn = new CheckBox();
		warn.Text = L("Zaznaczaj niezgodne pomiary na czerwono", "Mark disagreeing shots red");
		warn.Checked = Config.warnings;
		warn.SetBounds(12, 166, 356, 22);
		form.Controls.Add(warn);
		AddLabel(form, L("Te same granice decydują, które pomiary są łączone w ciąg.", "The same limits decide which shots are joined into a leg."), 12, 192, 356).ForeColor = Color.DimGray;
		Buttons(form, 224);
		while (form.ShowDialog(owner) == DialogResult.OK)
		{
			if (ParseNumber(dist.Text, out var d) && ParseNumber(percent.Text, out var p) && ParseNumber(angle.Text, out var a) && d >= 0.5 && d <= 100.0 && p >= 0.0 && p <= 10.0 && a >= 0.2 && a <= 20.0)
			{
				Config.tolDist = (int)Math.Round(d * 10.0);
				Config.tolPercent = (int)Math.Round(p * 10.0);
				Config.tolAngle = (int)Math.Round(a * 10.0);
				Config.warnings = warn.Checked;
				return;
			}
			MessageBox.Show(owner, L("Odległość: 0,5–100 cm, procent: 0–10%, kierunek: 0,2–20°.", "Distance: 0.5–100 cm, percent: 0–10%, direction: 0.2–20°."), form.Text);
		}
	}

	/// <summary>Description of the length limit for a shot of length meters, e.g. "10 cm".</summary>
	internal static string ToleranceAt(double cm, double percent, double meters)
	{
		return Math.Max(cm, meters * percent).ToString("0.#", Exporter.inv) + " cm";
	}

	/// <summary>Choice of the coordinate system of the reference points. Those matching the position are at the top of the list.</summary>
	internal static bool ChooseCrs(IWin32Window owner, double lat, double lon, bool known)
	{
		using Form form = NewForm(L("Układ współrzędnych", "Coordinate system"), 380);
		AddLabel(form, L("Współrzędne w tabeli punktów odniesienia są w układzie:", "Coordinates in the fixed point table are in:"), 12, 10, 356);
		ComboBox combo = new ComboBox();
		combo.DropDownStyle = ComboBoxStyle.DropDownList;
		combo.SetBounds(12, 36, 356, 24);
		List<Crs> list = known ? Crs.For(lat, lon) : new List<Crs>();
		foreach (Crs c in Crs.All())
		{
			if (!list.Exists((Crs x) => x.epsg == c.epsg))
			{
				list.Add(c);
			}
		}
		foreach (Crs c in list)
		{
			combo.Items.Add(c);
		}
		int index = list.FindIndex((Crs c) => c.epsg == Config.crs);
		combo.SelectedIndex = Math.Max(0, index);
		form.Controls.Add(combo);
		Buttons(form, 72);
		if (form.ShowDialog(owner) != DialogResult.OK)
		{
			return false;
		}
		Config.crs = ((Crs)combo.SelectedItem).epsg;
		return true;
	}

	/// <summary>Declination from the IGRF model. Returns degrees to enter in the trip, or null.</summary>
	internal static double? Declination(IWin32Window owner, Survey survey, DateTime date)
	{
		bool known = Crs.StartPosition(survey, out var lat0, out var lon0);
		using Form form = NewForm(L("Obliczenie deklinacji", "Compute declination"), 400);
		AddLabel(form, L("Szerokość geogr. [°, N dodatnia]:", "Latitude [°, N positive]:"), 12, 10, 230);
		TextBox lat = AddText(form, known ? lat0.ToString("0.#####", Exporter.inv) : "", 250, 10, 130);
		AddLabel(form, L("Długość geogr. [°, E dodatnia]:", "Longitude [°, E positive]:"), 12, 40, 230);
		TextBox lon = AddText(form, known ? lon0.ToString("0.#####", Exporter.inv) : "", 250, 40, 130);
		DecimalPoint(lat);
		DecimalPoint(lon);
		AddLabel(form, L("Data pomiaru:", "Survey date:"), 12, 70, 230);
		DateTimePicker picker = new DateTimePicker();
		picker.Format = DateTimePickerFormat.Short;
		picker.Value = date;
		picker.SetBounds(250, 70, 130, 23);
		form.Controls.Add(picker);
		CheckBox grid = new CheckBox();
		grid.Text = L("Azymuty względem siatki mapy (odejmij zbieżność południków)", "Azimuths to map grid north (subtract convergence)");
		grid.SetBounds(12, 100, 380, 22);
		grid.Enabled = Crs.Current != null;
		form.Controls.Add(grid);
		Label result = AddLabel(form, "", 12, 128, 380);
		result.Height = 60;
		double value = double.NaN;
		void Compute(object sender, EventArgs e)
		{
			value = double.NaN;
			if (!Crs.ParseGeo(lat.Text, 90.0, out var la) || !Crs.ParseGeo(lon.Text, 180.0, out var lo))
			{
				result.Text = L("Podaj położenie jaskini (wystarczy z dokładnością do kilku km).", "Enter the cave location (a few km accuracy is enough).");
				return;
			}
			if (!Geomag.Covers(picker.Value))
			{
				result.Text = L("Model obejmuje lata 1980–2029.", "The model covers 1980–2029.");
				return;
			}
			double d = Geomag.Declination(la, lo, 0.0, picker.Value);
			string text = L("Deklinacja magnetyczna: ", "Magnetic declination: ") + d.ToString("0.00", Exporter.inv) + "°";
			value = d;
			Crs crs = Crs.Current;
			if (crs != null)
			{
				double g = crs.Convergence(la, lo);
				text += "\n" + L("Zbieżność południków (", "Grid convergence (") + crs.name + "): " + g.ToString("0.00", Exporter.inv) + "°";
				if (grid.Checked)
				{
					value = d - g;
					text += "\n" + L("Do wpisania: ", "To enter: ") + value.ToString("0.00", Exporter.inv) + "°";
				}
			}
			result.Text = text;
		}
		lat.TextChanged += Compute;
		lon.TextChanged += Compute;
		picker.ValueChanged += Compute;
		grid.CheckedChanged += Compute;
		Compute(null, EventArgs.Empty);
		AddLabel(form, L("Model IGRF-14; lokalne zakłócenia (np. żelazo) nie są uwzględnione.", "IGRF-14 model; local disturbances are not included."), 12, 192, 380).ForeColor = Color.DimGray;
		Buttons(form, 222);
		while (form.ShowDialog(owner) == DialogResult.OK)
		{
			if (!double.IsNaN(value))
			{
				Crs.ParseGeo(lat.Text, 90.0, out var la);
				Crs.ParseGeo(lon.Text, 180.0, out var lo);
				Crs.SavePosition(la, lo);
				return value;
			}
			MessageBox.Show(owner, result.Text, form.Text);
		}
		return null;
	}
}

/// <summary>Marker and photos of one station.</summary>
internal class NoteForm : Form
{
	private readonly ComboBox kind = new ComboBox();

	private readonly TextBox text = new TextBox();

	private readonly ListBox photos = new ListBox();

	internal NoteForm(Station station, Note note, string title = null)
	{
		Text = title ?? (Dialogs.L("Znacznik punktu ", "Marker of station ") + station.num);
		FormBorderStyle = FormBorderStyle.FixedDialog;
		MaximizeBox = false;
		MinimizeBox = false;
		ShowInTaskbar = false;
		StartPosition = FormStartPosition.CenterParent;
		Font = SystemFonts.MessageBoxFont;
		ClientSize = new Size(420, 330);
		kind.DropDownStyle = ComboBoxStyle.DropDownList;
		foreach (int k in Note.Order)
		{
			kind.Items.Add(Note.Name(k));
		}
		kind.SelectedIndex = Math.Max(0, Array.IndexOf(Note.Order, note?.kind ?? Note.Info));
		kind.SetBounds(12, 12, 200, 24);
		text.Multiline = true;
		text.ScrollBars = ScrollBars.Vertical;
		text.Text = note?.text ?? "";
		text.SetBounds(12, 44, 396, 70);
		Label label = new Label();
		label.Text = Dialogs.L("Zdjęcia (w folderze Pictures obok pliku):", "Photos (in the Pictures folder next to the file):");
		label.SetBounds(12, 122, 396, 20);
		photos.SetBounds(12, 144, 300, 130);
		if (note != null)
		{
			foreach (string photo in note.photos)
			{
				photos.Items.Add(photo);
			}
		}
		photos.DoubleClick += delegate
		{
			Open();
		};
		Controls.AddRange(new Control[4] { kind, text, label, photos });
		AddButton(Dialogs.L("Dodaj...", "Add..."), 144, Add);
		AddButton(Dialogs.L("Pokaż", "Show"), 176, Open);
		AddButton(Dialogs.L("Usuń z listy", "Remove"), 208, delegate
		{
			if (photos.SelectedIndex >= 0)
			{
				photos.Items.RemoveAt(photos.SelectedIndex);
			}
		});
		Button ok = new Button();
		ok.Text = "OK";
		ok.DialogResult = DialogResult.OK;
		ok.SetBounds(250, 290, 75, 26);
		Button cancel = new Button();
		cancel.Text = Dialogs.L("Anuluj", "Cancel");
		cancel.DialogResult = DialogResult.Cancel;
		cancel.SetBounds(333, 290, 75, 26);
		Controls.Add(ok);
		Controls.Add(cancel);
		CancelButton = cancel;
		this.station = station;
	}

	private readonly Station station;

	private void AddButton(string caption, int y, Action click)
	{
		Button button = new Button();
		button.Text = caption;
		button.SetBounds(320, y, 88, 26);
		button.Click += delegate
		{
			click();
		};
		Controls.Add(button);
	}

	private void Add()
	{
		string dir = Notes.PhotoFolder();
		if (dir == null)
		{
			MessageBox.Show(this, Dialogs.L("Najpierw zapisz plik - zdjęcia trafiają do folderu Pictures obok niego.", "Save the file first - photos go to the Pictures folder next to it."), Text);
			return;
		}
		using OpenFileDialog dialog = new OpenFileDialog();
		dialog.Filter = Dialogs.L("Zdjęcia", "Pictures") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif|*.*|*.*";
		dialog.Multiselect = true;
		if (dialog.ShowDialog(this) != DialogResult.OK)
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(dir);
			foreach (string file in dialog.FileNames)
			{
				string name = Notes.NewPhotoName(station, Path.GetExtension(file).ToLowerInvariant());
				File.Copy(file, Path.Combine(dir, name));
				photos.Items.Add(name);
			}
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, ex.Message, Text);
		}
	}

	private void Open()
	{
		string dir = Notes.PhotoFolder();
		if (photos.SelectedItem is string name && dir != null)
		{
			try
			{
				Process.Start(Path.Combine(dir, name));
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, ex.Message, Text);
			}
		}
	}

	internal Note Result()
	{
		Note note = new Note();
		note.kind = Note.Order[Math.Max(0, kind.SelectedIndex)];
		note.text = text.Text.Trim();
		foreach (object item in photos.Items)
		{
			note.photos.Add((string)item);
		}
		return note;
	}
}

/// <summary>List of markers of the current file; a double click goes to the station.</summary>
internal class NotesListForm : Form
{
	internal Station chosen;

	internal NotesListForm(Survey survey)
	{
		Text = Dialogs.L("Znaczniki i zdjęcia", "Markers and photos");
		ShowInTaskbar = false;
		StartPosition = FormStartPosition.CenterParent;
		Font = SystemFonts.MessageBoxFont;
		ClientSize = new Size(460, 320);
		ListView view = new ListView();
		view.View = View.Details;
		view.FullRowSelect = true;
		view.Dock = DockStyle.Fill;
		view.Columns.Add(Dialogs.L("Punkt", "Station"), 70);
		view.Columns.Add(Dialogs.L("Rodzaj", "Kind"), 110);
		view.Columns.Add(Dialogs.L("Opis", "Description"), 260);
		foreach (Note note in survey.notes.list)
		{
			Station s = survey.notes.Locate(note);
			ListViewItem item = new ListViewItem(new string[3] { note.Where, Note.Name(note.kind), note.Describe() });
			item.Tag = s;
			view.Items.Add(item);
		}
		view.ItemActivate += delegate
		{
			if (view.SelectedItems.Count > 0)
			{
				chosen = view.SelectedItems[0].Tag as Station;
				DialogResult = DialogResult.OK;
			}
		};
		Label hint = new Label();
		hint.Text = (survey.notes.list.Count == 0) ? Dialogs.L("Brak znaczników. Dodaje się je w menu punktu (prawy przycisk na mapie lub w tabeli) albo w menu planu i przekroju („Znacznik i zdjęcia tutaj”).", "No markers. Add them from the station menu (right click on the map or in the table) or from the plan and side view menu (\"Marker and photos here\").") : Dialogs.L("Dwuklik: przejdź do punktu w tabeli.", "Double click: go to the station in the table.");
		hint.Dock = DockStyle.Bottom;
		hint.Height = 36;
		Controls.Add(view);
		Controls.Add(hint);
	}
}
